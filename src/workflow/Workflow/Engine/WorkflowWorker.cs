// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Collects workflow, step and entity registrations plus user middleware, then owns the lifetime of the
/// dispatchers that run them.
/// </summary>
/// <remarks>
/// <para>
/// The worker holds no dispatch logic of its own; it exists because registrations must be complete before a
/// dispatcher is constructed. <see cref="RegisteredInstanceCatalog{T}"/> is a plain dictionary read concurrently
/// by every running dispatch loop, so a registration added after the loops are running would be a data race.
/// Registrations therefore close at the first <see cref="StartAsync"/> and stay closed — including across a
/// stop/start cycle, because the dispatchers keep the same catalog instance for the worker's whole lifetime.
/// </para>
/// <para>
/// The dispatchers are supplied as factories rather than built here. Everything a dispatcher needs from storage
/// arrives as delegates (fetch, checkpoint, respond, renew, abandon), and choosing those is the caller's job; the
/// worker's job is to close the catalogs first and hand each factory the catalog its dispatcher will resolve
/// against. The public constructor takes a single <c>IWorkflowStore</c>, and the
/// shape of what the worker asks that SPI for is exactly the delegate set enumerated here.
/// </para>
/// <para>
/// Deliberately <strong>no</strong> error-propagation mode: a switch between serialized exception strings and
/// structured failure details is not offered. This engine only ever produces
/// <see cref="FailureDetails"/>, so the switch would have exactly one legal position.
/// </para>
/// <para>
/// Dispose asynchronously wherever possible. <see cref="DisposeAsync"/> drains in-flight work first;
/// <see cref="Dispose"/> cannot — it has nowhere to await a graceful stop — so it tears the dispatchers down
/// immediately, abandoning whatever was mid-flight to be redelivered.
/// </para>
/// </remarks>
public sealed class WorkflowWorker : IDisposable, IAsyncDisposable
{
	private static readonly TimeSpan _logFlushTimeout = TimeSpan.FromSeconds(5);

	private readonly Func<RegisteredInstanceCatalog<WorkflowDefinition>, WorkflowDispatcher> _createWorkflowDispatcher;
	private readonly Func<RegisteredInstanceCatalog<StepDefinition>, StepDispatcher> _createStepDispatcher;
	private readonly Func<RegisteredInstanceCatalog<EntityDefinition>, EntityDispatcher>? _createEntityDispatcher;
	private readonly RegisteredInstanceCatalog<WorkflowDefinition> _workflows = new();
	private readonly RegisteredInstanceCatalog<StepDefinition> _steps = new();
	private readonly RegisteredInstanceCatalog<EntityDefinition> _entities = new();
	private readonly List<Func<DispatchContext, Func<Task>, Task>> _workflowMiddleware = [];
	private readonly List<Func<DispatchContext, Func<Task>, Task>> _stepMiddleware = [];
	private readonly List<Func<DispatchContext, Func<Task>, Task>> _entityMiddleware = [];
	private readonly Lock _lifecycle = new();
	private readonly IWorkflowStateStore? _stateStoreForMetrics;
	private readonly IWorkflowLogStore? _logStore;
	private WorkerRegistryPublisher? _registryPublisher;
	private WorkflowLogWriter? _logWriter;
	private CancellationTokenSource? _instanceCountRefreshCancellation;
	private Task? _instanceCountRefreshLoop;
	private int _entityRegistrationCount;
	private bool _registrationsClosed;
	private bool _started;
	private bool _disposed;

	/// <summary>Initializes a new instance of the <see cref="WorkflowWorker"/> class over a store.</summary>
	/// <param name="store">The store both dispatchers claim work from and commit to.</param>
	/// <exception cref="ArgumentNullException"><paramref name="store"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The dispatchers are built on the first <see cref="StartAsync"/>, not here — both because registrations
	/// must close first, and because every tuning property on this worker is <c>init</c>-only and therefore set
	/// <em>after</em> this constructor runs. Building eagerly would capture defaults and silently ignore whatever
	/// the caller configured.
	/// </remarks>
	public WorkflowWorker(IWorkflowStore store)
	{
		ArgumentNullException.ThrowIfNull(store);

		// Closures rather than an eagerly-built binding, for the init-property reason above: these run at start,
		// by which time TimeProvider, PayloadSerializer and the concurrency settings are final.
		_createWorkflowDispatcher = catalog => BuildStoreWorkflowDispatcher(store, catalog);
		_createStepDispatcher = catalog => BuildStoreStepDispatcher(store, catalog);
		_createEntityDispatcher = catalog => BuildStoreEntityDispatcher(store, catalog);

		// Held directly, unlike the store itself: CollectInstanceCountMetrics's refresh loop calls CountAsync on
		// its own schedule, independent of any dispatched batch, so it needs a reference that outlives the
		// per-dispatcher closures above.
		_stateStoreForMetrics = store;
		_logStore = store as IWorkflowLogStore;
		WorkerRegistry = store as IWorkflowWorkerRegistry;
	}

	/// <summary>Initializes a new instance of the <see cref="WorkflowWorker"/> class over explicit dispatcher factories.</summary>
	/// <param name="createWorkflowDispatcher">Creates the workflow dispatcher, given the catalog of registered workflows it resolves against.</param>
	/// <param name="createStepDispatcher">Creates the step dispatcher, given the catalog of registered steps it resolves against.</param>
	/// <param name="createEntityDispatcher">Creates the entity dispatcher, given the catalog of registered entities it resolves against, or <see langword="null"/> if this worker should never run one.</param>
	/// <exception cref="ArgumentNullException"><paramref name="createWorkflowDispatcher"/> or <paramref name="createStepDispatcher"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Internal: the supported way to build a worker is over an <see cref="IWorkflowStore"/>. This seam exists so
	/// registration, middleware forwarding and lifecycle can be tested without standing up a store, which would
	/// otherwise force every lifecycle test through a fake implementation of a 20-member interface.
	/// </remarks>
	internal WorkflowWorker(
		Func<RegisteredInstanceCatalog<WorkflowDefinition>, WorkflowDispatcher> createWorkflowDispatcher,
		Func<RegisteredInstanceCatalog<StepDefinition>, StepDispatcher> createStepDispatcher,
		Func<RegisteredInstanceCatalog<EntityDefinition>, EntityDispatcher>? createEntityDispatcher = null)
	{
		ArgumentNullException.ThrowIfNull(createWorkflowDispatcher);
		ArgumentNullException.ThrowIfNull(createStepDispatcher);

		this._createWorkflowDispatcher = createWorkflowDispatcher;
		this._createStepDispatcher = createStepDispatcher;
		this._createEntityDispatcher = createEntityDispatcher;
	}

	/// <summary>Gets the logger this worker writes lifecycle messages to.</summary>
	public ILogger Logger { get; init; } = NullLogger.Instance;

	/// <summary>Gets the maximum number of workflow instances dispatched concurrently.</summary>
	public int MaxConcurrentWorkflows { get; init; } = 20;

	/// <summary>Gets the maximum number of steps run concurrently.</summary>
	public int MaxConcurrentSteps { get; init; } = 20;

	/// <summary>Gets the maximum number of durable entities dispatched concurrently. Defaults to <see cref="MaxConcurrentWorkflows"/>'s default.</summary>
	/// <remarks>
	/// Defaulted to the workflow concurrency rather than to a separately-chosen constant: entity
	/// concurrency is bounded by connection-pool capacity, not by CPU, so an independent hard-coded value would
	/// simply be a second dial an operator has to discover before the first one works.
	/// </remarks>
	public int MaxConcurrentEntities { get; init; } = 20;

	/// <summary>Gets the number of independent fetch loops claiming workflow work.</summary>
	public int WorkflowDispatcherCount { get; init; } = 1;

	/// <summary>Gets the number of independent fetch loops claiming step work.</summary>
	public int StepDispatcherCount { get; init; } = 1;

	/// <summary>Gets the number of independent fetch loops claiming entity work.</summary>
	public int EntityDispatcherCount { get; init; } = 1;

	/// <summary>Gets the maximum time a graceful <see cref="StopAsync"/> waits for in-flight work to finish, on each of the three dispatchers, before aborting it. Defaults to thirty seconds.</summary>
	public TimeSpan GracefulStopTimeout { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets the shortest delay between successive lock-renewal attempts on any dispatcher. Defaults to five seconds.</summary>
	public TimeSpan MinRenewalInterval { get; init; } = TimeSpan.FromSeconds(5);

	/// <summary>Gets the longest delay between successive lock-renewal attempts on any dispatcher. Defaults to thirty seconds.</summary>
	public TimeSpan MaxRenewalInterval { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets how far ahead of a lock's expiry a renewal is attempted, on any dispatcher. Defaults to thirty seconds.</summary>
	public TimeSpan RenewalSafetyMargin { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets the maximum number of times a work item may be claimed before it is failed outright instead of run again. Defaults to ten; zero disables the cutoff.</summary>
	/// <remarks>Applied uniformly to all three dispatchers and to the store bindings that back them — see <see cref="WorkflowDispatcher.MaxDeliveryAttempts"/> for the consecutive-failure-streak semantics this reads.</remarks>
	public int MaxDeliveryAttempts { get; init; } = 10;

	/// <summary>Gets the longest a single dispatch loop's own backoff delay is allowed to grow to, on any dispatcher. Defaults to one minute.</summary>
	/// <remarks>Scoped per loop, not per item — see <see cref="LoopBackoff"/>. Distinct from <see cref="RetryDelayBase"/>/<see cref="RetryDelayMax"/>, which throttle one specific failing item instead.</remarks>
	public TimeSpan MaxBackoff { get; init; } = TimeSpan.FromMinutes(1);

	/// <summary>Gets the starting delay before a failing item's first retry. Defaults to one second.</summary>
	/// <remarks>See <see cref="WorkflowStoreBinding.RetryDelayBase"/> for how this doubles per consecutive failure up to <see cref="RetryDelayMax"/>.</remarks>
	public TimeSpan RetryDelayBase { get; init; } = TimeSpan.FromSeconds(1);

	/// <summary>Gets the longest a failing item's retry delay is allowed to grow to. Defaults to five minutes.</summary>
	public TimeSpan RetryDelayMax { get; init; } = TimeSpan.FromMinutes(5);

	/// <summary>Gets the serializer used for user payloads: workflow, step and entity inputs and outputs, custom status, event data, entity state and replies.</summary>
	/// <remarks>
	/// Defaults to <see cref="JsonPayloadSerializer.Default"/>; the builder replaces it with the container's
	/// <see cref="IPayloadSerializer"/> when one is registered. It is handed to the workflow, step and entity
	/// dispatchers and reaches authored code through the run contexts. It deliberately does <em>not</em> reach the
	/// storage path: history events and message envelopes are the engine's fixed JSON wire format (see
	/// <see cref="WorkflowStoreBinding"/>), so a provider is never asked to store a format the host chose for its
	/// payloads.
	/// </remarks>
	public IPayloadSerializer PayloadSerializer { get; init; } = JsonPayloadSerializer.Default;

	/// <summary>Gets the scope factory used to resolve dependency-injection-scoped workflow and step instances, if any.</summary>
	public IServiceScopeFactory? ServiceScopeFactory { get; init; }

	/// <summary>Gets the time provider driving renewal, backoff and the timestamps written to storage.</summary>
	public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

	/// <summary>Gets the meter both dispatchers publish metrics to. Defaults to the shared core meter.</summary>
	/// <remarks>
	/// Forwarded only to dispatchers this worker builds over its store. A caller that supplies its own dispatcher
	/// factories keeps whatever meter those dispatchers were built with — the same hole
	/// <see cref="TimeProvider"/> and <see cref="Logger"/> already have, and for the same reason: the factory owns
	/// its dispatcher's configuration outright.
	/// </remarks>
	public Meter Meter { get; init; } = WorkflowEngineMeter.Instance;

	/// <summary>Gets the source both dispatchers start spans from. Defaults to the engine's shared source.</summary>
	/// <remarks>Forwarded on the same terms as <see cref="Meter"/> — see its remarks for the caller-supplied-factory hole.</remarks>
	public ActivitySource ActivitySource { get; init; } = EngineTracing.Source;

	/// <summary>The name of the <see cref="System.Diagnostics.ActivitySource"/> every engine span is published under.</summary>
	/// <remarks>
	/// A plain constant, not a live instance, specifically so a host can wire an OpenTelemetry
	/// <c>TracerProviderBuilder.AddSource(...)</c> call at startup — before any <see cref="WorkflowWorker"/> is
	/// constructed, since <c>AddOpenTelemetry()</c> registration and worker construction run on independent
	/// schedules. <see cref="EngineTracing"/> itself stays <see langword="internal"/>; this is the one value out of
	/// it a host genuinely needs.
	/// </remarks>
	public const string ActivitySourceName = EngineTracing.SOURCE_NAME;

	/// <summary>Gets whether this worker periodically publishes an instance-count-by-status gauge.</summary>
	/// <remarks>
	/// Opt-in, unlike the dispatch instruments (which cost nothing extra to emit): collecting this one means
	/// running a <see cref="Store.IWorkflowStateStore.CountAsync"/> query on <see cref="InstanceCountRefreshInterval"/>
	/// against the configured store, which is a real, avoidable query cost a deployment should choose rather than
	/// receive by default. Constructed via the store-taking public constructor only — a worker built over explicit
	/// dispatcher factories has no store reference to query and never starts this loop regardless of this setting.
	/// The gauge counts hidden instances too.
	/// </remarks>
	public bool CollectInstanceCountMetrics { get; init; }

	/// <summary>Gets how often <see cref="CollectInstanceCountMetrics"/>'s gauge is refreshed.</summary>
	public TimeSpan InstanceCountRefreshInterval { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets whether what workflows and steps log is kept in the workflow log store. Defaults to <see langword="true"/>.</summary>
	/// <remarks>
	/// Needs a store with <see cref="IWorkflowLogStore"/>, and <see cref="WorkflowLogCaptureProvider"/> among the logging
	/// providers of the factory the workflows and steps log through; without either, nothing is kept and nothing fails,
	/// and over a store without the facet nothing is captured at all.
	/// A workflow's lines are kept once, when the turn that ran them is checkpointed, and not while it replays; a step's as
	/// it writes them, those of every attempt. Entries are appended in the background on a best-effort basis, so logging
	/// never fails or delays a turn or a step. Everything logged meanwhile is kept, whichever component wrote it, subject
	/// to the logging filters of the host. Constructed via the store-taking public constructor only.
	/// </remarks>
	public bool CaptureLogs { get; init; } = true;

	/// <summary>Gets the most UTF-8 bytes one kept entry's message and exception text hold together. Defaults to 32 KB.</summary>
	public int MaxLogEntryBytes { get; init; } = WorkflowLogLimits.DEFAULT_MAX_ENTRY_BYTES;

	/// <summary>Gets the most entries one execution keeps, after which a marker says the rest were dropped. Defaults to ten thousand.</summary>
	public int MaxLogEntriesPerExecution { get; init; } = WorkflowLogLimits.DEFAULT_MAX_ENTRIES_PER_EXECUTION;

	/// <summary>Gets whether this worker lists itself in the worker registry while it runs. Defaults to <see langword="true"/>.</summary>
	/// <remarks>
	/// Needs a store with <see cref="IWorkflowWorkerRegistry"/>; without it nothing is published and nothing fails. What is
	/// listed — <see cref="WorkerId"/>, which holds the host name by default, and the names, versions and input schemas of
	/// the registered workflows and entities — is readable by whoever may read workers and definitions. Best-effort: a
	/// registry that cannot be reached never delays or stops dispatch. Constructed via the store-taking public constructor
	/// only.
	/// </remarks>
	public bool PublishRegistry { get; init; } = true;

	/// <summary>Gets how often this worker tells the worker registry it is still there. Defaults to thirty seconds.</summary>
	/// <remarks>A worker silent for three intervals is listed as stale.</remarks>
	public TimeSpan HeartbeatInterval { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets the id this worker is listed under in the worker registry. Defaults to one made of the host name and process id.</summary>
	/// <remarks>Two workers of one hub need different ids, or each replaces the other. It is not the id recorded on a claim.</remarks>
	public string WorkerId { get; init; } = NewWorkerId();

	/// <summary>Gets the registry to publish to, if the store keeps one.</summary>
	internal IWorkflowWorkerRegistry? WorkerRegistry { get; init; }

	/// <summary>Gets the input schemas to publish, keyed by what they describe, the version empty for an unversioned one.</summary>
	internal IReadOnlyDictionary<(WorkflowDefinitionKind Kind, string Name, string Version), string?> InputSchemas { get; init; }
		= new Dictionary<(WorkflowDefinitionKind Kind, string Name, string Version), string?>();

	/// <summary>Gets the workflow dispatcher, or <see langword="null"/> before the first <see cref="StartAsync"/>.</summary>
	internal WorkflowDispatcher? CurrentWorkflowDispatcher { get; private set; }

	/// <summary>Gets the step dispatcher, or <see langword="null"/> before the first <see cref="StartAsync"/>.</summary>
	internal StepDispatcher? CurrentStepDispatcher { get; private set; }

	/// <summary>Gets the entity dispatcher, or <see langword="null"/> if no entity is registered or before the first <see cref="StartAsync"/>.</summary>
	internal EntityDispatcher? CurrentEntityDispatcher { get; private set; }

	/// <summary>Gets whether this worker is currently started — <see cref="StartAsync"/> has completed and neither <see cref="StopAsync"/> nor <see cref="Dispose"/> has ended that state since.</summary>
	/// <remarks>
	/// The one liveness signal a metrics pipeline cannot substitute for: every dispatch instrument reaching zero
	/// is indistinguishable from "never started" without this, and a readiness probe needs a synchronous
	/// in-process answer rather than a round trip to wherever metrics are exported.
	/// </remarks>
	public bool IsRunning
	{
		get
		{
			lock (_lifecycle)
			{
				return _started;
			}
		}
	}

	/// <summary>Gets the distinct names of every workflow registered on this worker, independent of whether any has ever been dispatched.</summary>
	/// <remarks>
	/// A workflow only gets a <c>workflow.name</c> tag on the engine's own metrics once the catalog has resolved a
	/// dispatched instance — a workflow that is registered but idle produces no telemetry at all, which is what
	/// this property (and <see cref="RegisteredStepNames"/>/<see cref="RegisteredEntityNames"/>) exists to answer
	/// instead.
	/// </remarks>
	public IReadOnlyCollection<string> RegisteredWorkflowNames => _workflows.Names;

	/// <summary>Gets the distinct names of every step registered on this worker, independent of whether any has ever been dispatched.</summary>
	/// <remarks>See <see cref="RegisteredWorkflowNames"/> for why this is not otherwise observable via metrics.</remarks>
	public IReadOnlyCollection<string> RegisteredStepNames => _steps.Names;

	/// <summary>Gets the distinct names of every entity registered on this worker, independent of whether any has ever been dispatched.</summary>
	/// <remarks>
	/// An empty result also answers whether this worker will ever build an entity dispatcher at all — see
	/// <see cref="BuildEntityDispatcher"/>'s own "no registrations means no dispatcher" rule — which
	/// <see cref="CurrentEntityDispatcher"/> being <see langword="null"/> is otherwise only observable internally.
	/// </remarks>
	public IReadOnlyCollection<string> RegisteredEntityNames => _entities.Names;

	/// <summary>Registers a workflow this worker can run.</summary>
	/// <param name="workflow">The registration, binding a name and optional version to a factory.</param>
	/// <returns>This worker, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="workflow"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">This worker has been started, or a workflow with the same name and version is already registered.</exception>
	public WorkflowWorker AddWorkflow(InstanceFactory<WorkflowDefinition> workflow)
	{
		ArgumentNullException.ThrowIfNull(workflow);

		lock (_lifecycle)
		{
			ThrowIfRegistrationsClosed();
			_workflows.Add(workflow);
		}

		return this;
	}

	/// <summary>Registers several workflows at once.</summary>
	/// <param name="registrations">The registrations to add.</param>
	/// <returns>This worker, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="registrations"/>, or any element of it, is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">This worker has been started, or one of the registrations duplicates a name and version already registered.</exception>
	/// <remarks>
	/// Registration closure is checked once for the whole batch rather than per element, so a concurrent
	/// <see cref="StartAsync"/> cannot land mid-batch. Not atomic in the other direction: a duplicate part-way
	/// through leaves the registrations before it in place.
	/// </remarks>
	public WorkflowWorker AddWorkflows(params IEnumerable<InstanceFactory<WorkflowDefinition>> registrations)
	{
		ArgumentNullException.ThrowIfNull(registrations);

		lock (_lifecycle)
		{
			ThrowIfRegistrationsClosed();
			foreach (InstanceFactory<WorkflowDefinition> registration in registrations)
			{
				ArgumentNullException.ThrowIfNull(registration, nameof(registrations));
				_workflows.Add(registration);
			}
		}

		return this;
	}

	/// <summary>Refuses a step registered under a name of the global steps, which the engine answers itself.</summary>
	private static void ThrowIfReserved(InstanceFactory<StepDefinition> step, string parameterName)
	{
		if (WorkflowGlobalSteps.IsReserved(step.Name))
		{
			throw new ArgumentException(
				$"The step '{step.Name}' cannot be registered: names that start with '{WorkflowGlobalSteps.PREFIX}' are reserved for the engine's global steps.",
				parameterName);
		}
	}

	private static void ThrowIfUnaddressable(InstanceFactory<EntityDefinition> entity, string parameterName)
	{
		if (!InstanceIdRule.TryValidateEntityName(entity.Name, parameterName, out string? reason))
		{
			throw new ArgumentException(reason, parameterName);
		}
	}

	/// <summary>Registers a step this worker can run.</summary>
	/// <param name="step">The registration, binding a name and optional version to a factory.</param>
	/// <returns>This worker, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="step"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">This worker has been started, or a step with the same name and version is already registered.</exception>
	public WorkflowWorker AddStep(InstanceFactory<StepDefinition> step)
	{
		ArgumentNullException.ThrowIfNull(step);
		ThrowIfReserved(step, nameof(step));

		lock (_lifecycle)
		{
			ThrowIfRegistrationsClosed();
			_steps.Add(step);
		}

		return this;
	}

	/// <summary>Registers several steps at once.</summary>
	/// <param name="registrations">The registrations to add.</param>
	/// <returns>This worker, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="registrations"/>, or any element of it, is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">This worker has been started, or one of the registrations duplicates a name and version already registered.</exception>
	/// <remarks>
	/// Registration closure is checked once for the whole batch rather than per element, so a concurrent
	/// <see cref="StartAsync"/> cannot land mid-batch. Not atomic in the other direction: a duplicate part-way
	/// through leaves the registrations before it in place.
	/// </remarks>
	public WorkflowWorker AddSteps(params IEnumerable<InstanceFactory<StepDefinition>> registrations)
	{
		ArgumentNullException.ThrowIfNull(registrations);

		lock (_lifecycle)
		{
			ThrowIfRegistrationsClosed();
			foreach (InstanceFactory<StepDefinition> registration in registrations)
			{
				ArgumentNullException.ThrowIfNull(registration, nameof(registrations));
				ThrowIfReserved(registration, nameof(registrations));
				_steps.Add(registration);
			}
		}

		return this;
	}

	/// <summary>Registers a durable entity this worker can run.</summary>
	/// <param name="entity">The registration, binding a name to a factory.</param>
	/// <returns>This worker, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="entity"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The name of <paramref name="entity"/> breaks <see cref="InstanceIdRule"/> for an entity name, so that no entity id could hold it.</exception>
	/// <exception cref="InvalidOperationException">This worker has been started, or an entity with the same name is already registered.</exception>
	/// <remarks>
	/// <strong>An entity registration has a name and no version</strong>, unlike a workflow or a step. An entity's
	/// name is half of its address (<c>@name@key</c>) and there is nowhere in that address to carry a version;
	/// the version slot is never used to hold the <em>key</em>. Registering with a non-empty version is
	/// therefore accepted by the catalog but can never be resolved, so the version is normalized away here.
	/// </remarks>
	public WorkflowWorker AddEntity(InstanceFactory<EntityDefinition> entity)
	{
		ArgumentNullException.ThrowIfNull(entity);
		ThrowIfUnaddressable(entity, nameof(entity));

		lock (_lifecycle)
		{
			ThrowIfRegistrationsClosed();
			_entities.Add(Unversioned(entity));
			_entityRegistrationCount++;
		}

		return this;
	}

	/// <summary>Registers several durable entities at once.</summary>
	/// <param name="registrations">The registrations to add.</param>
	/// <returns>This worker, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="registrations"/>, or any element of it, is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">A name of <paramref name="registrations"/> breaks <see cref="InstanceIdRule"/> for an entity name, so that no entity id could hold it.</exception>
	/// <exception cref="InvalidOperationException">This worker has been started, or one of the registrations duplicates a name already registered.</exception>
	/// <remarks>
	/// Registration closure is checked once for the whole batch rather than per element, so a concurrent
	/// <see cref="StartAsync"/> cannot land mid-batch. Not atomic in the other direction: a duplicate part-way
	/// through leaves the registrations before it in place.
	/// </remarks>
	public WorkflowWorker AddEntities(params IEnumerable<InstanceFactory<EntityDefinition>> registrations)
	{
		ArgumentNullException.ThrowIfNull(registrations);

		lock (_lifecycle)
		{
			ThrowIfRegistrationsClosed();
			foreach (InstanceFactory<EntityDefinition> registration in registrations)
			{
				ArgumentNullException.ThrowIfNull(registration, nameof(registrations));
				ThrowIfUnaddressable(registration, nameof(registrations));
				_entities.Add(Unversioned(registration));
				_entityRegistrationCount++;
			}
		}

		return this;
	}

	/// <summary>Adds a middleware component wrapping every workflow-body execution.</summary>
	/// <param name="middleware">The middleware; its second parameter continues to the next component, ending in the engine's own replay of the workflow body.</param>
	/// <returns>This worker, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="middleware"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">This worker has been started.</exception>
	/// <remarks>
	/// The first component registered is the outermost: it runs first on the way in and last on the way out. See
	/// <see cref="WorkflowDispatcher.Use"/> for what the shared context carries.
	/// </remarks>
	public WorkflowWorker UseWorkflowMiddleware(Func<DispatchContext, Func<Task>, Task> middleware)
	{
		ArgumentNullException.ThrowIfNull(middleware);

		lock (_lifecycle)
		{
			ThrowIfRegistrationsClosed();
			_workflowMiddleware.Add(middleware);
		}

		return this;
	}

	/// <summary>Adds a middleware component wrapping every step invocation.</summary>
	/// <param name="middleware">The middleware; its second parameter continues to the next component, ending in the engine's own step invocation.</param>
	/// <returns>This worker, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="middleware"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">This worker has been started.</exception>
	/// <remarks>
	/// The first component registered is the outermost: it runs first on the way in and last on the way out. See
	/// <see cref="StepDispatcher.Use"/> for which failures reach middleware and which are caught beneath it.
	/// </remarks>
	public WorkflowWorker UseStepMiddleware(Func<DispatchContext, Func<Task>, Task> middleware)
	{
		ArgumentNullException.ThrowIfNull(middleware);

		lock (_lifecycle)
		{
			ThrowIfRegistrationsClosed();
			_stepMiddleware.Add(middleware);
		}

		return this;
	}

	/// <summary>Adds a middleware component wrapping every entity batch's dispatch.</summary>
	/// <param name="middleware">The middleware; its second parameter continues to the next component, ending in the engine's own batch fold.</param>
	/// <returns>This worker, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="middleware"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">This worker has been started.</exception>
	/// <remarks>
	/// The first component registered is the outermost: it runs first on the way in and last on the way out. See
	/// <see cref="EntityDispatcher.Use"/> for what the shared context carries and what a short-circuit defaults to.
	/// Registered even when this worker ends up building no entity dispatcher at all (no entities were added) —
	/// <see cref="BuildEntityDispatcher"/> simply has nothing to apply the registrations to in that case.
	/// </remarks>
	public WorkflowWorker UseEntityMiddleware(Func<DispatchContext, Func<Task>, Task> middleware)
	{
		ArgumentNullException.ThrowIfNull(middleware);

		lock (_lifecycle)
		{
			ThrowIfRegistrationsClosed();
			_entityMiddleware.Add(middleware);
		}

		return this;
	}

	/// <summary>Closes registration and starts both dispatchers.</summary>
	/// <param name="cancellationToken">A token observed while each dispatcher starts.</param>
	/// <returns>A task that completes once both dispatchers are running.</returns>
	/// <exception cref="ObjectDisposedException">This worker has been disposed.</exception>
	/// <exception cref="InvalidOperationException">This worker is already started, or a dispatcher factory returned <see langword="null"/>.</exception>
	/// <remarks>
	/// Steps come up first and, in <see cref="StopAsync"/>, go down last. A workflow turn cannot make progress
	/// until the steps it is waiting on complete, whereas a step never needs the workflow dispatcher running to
	/// finish its own work — so the step dispatcher is the one that should already be draining when workflows
	/// start, and the one still draining when they stop.
	/// <para>
	/// If the workflow dispatcher fails to start, the step dispatcher is stopped again and this worker rolls back
	/// to not-started rather than latching half-up: a worker that kept claiming step work while no workflow
	/// dispatcher was running would consume leases and produce responses nothing would ever act on.
	/// </para>
	/// <para>
	/// The same holds for a failure after every dispatcher is up, while the instance-count loop or the registry
	/// publisher is set up: all of them are stopped, and the failure is rethrown.
	/// </para>
	/// </remarks>
	public async Task StartAsync(CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);

		lock (_lifecycle)
		{
			if (_started)
			{
				throw new InvalidOperationException("This workflow worker has already been started.");
			}

			_started = true;
			_registrationsClosed = true;
		}

		try
		{
			CurrentStepDispatcher ??= BuildStepDispatcher();
			CurrentEntityDispatcher ??= BuildEntityDispatcher();
			CurrentWorkflowDispatcher ??= BuildWorkflowDispatcher();

			await CurrentStepDispatcher.StartAsync(cancellationToken).ConfigureAwait(false);
			try
			{
				if (CurrentEntityDispatcher is not null)
				{
					await CurrentEntityDispatcher.StartAsync(cancellationToken).ConfigureAwait(false);
				}

				await CurrentWorkflowDispatcher.StartAsync(cancellationToken).ConfigureAwait(false);
			}
			catch
			{
				await StopQuietlyAsync(CurrentEntityDispatcher).ConfigureAwait(false);
				await StopQuietlyAsync(CurrentStepDispatcher).ConfigureAwait(false);
				throw;
			}

			try
			{
				if (CollectInstanceCountMetrics && _stateStoreForMetrics is not null)
				{
					_instanceCountRefreshCancellation = new CancellationTokenSource();
					_instanceCountRefreshLoop = Task.Run(
						() => RunInstanceCountRefreshLoopAsync(_stateStoreForMetrics, _instanceCountRefreshCancellation.Token),
						CancellationToken.None);
				}

				// Last, so that a start that fails never lists a worker that is not dispatching.
				if (PublishRegistry && WorkerRegistry is { } registry)
				{
					_registryPublisher = new WorkerRegistryPublisher(registry, DescribeRegistration(), TimeProvider, Logger);
					_registryPublisher.Start();
				}
			}
			catch
			{
				_registryPublisher?.Dispose();
				_registryPublisher = null;
				await StopInstanceCountRefreshLoopQuietlyAsync().ConfigureAwait(false);
				await StopQuietlyAsync(CurrentWorkflowDispatcher).ConfigureAwait(false);
				await StopQuietlyAsync(CurrentEntityDispatcher).ConfigureAwait(false);
				await StopQuietlyAsync(CurrentStepDispatcher).ConfigureAwait(false);
				throw;
			}
		}
		catch
		{
			lock (_lifecycle)
			{
				_started = false;
			}

			throw;
		}
	}

	/// <summary>Stops both dispatchers.</summary>
	/// <param name="forced"><see langword="true"/> to stop without waiting for in-flight work to drain; otherwise <see langword="false"/>.</param>
	/// <param name="cancellationToken">A token observed while each dispatcher stops.</param>
	/// <returns>A task that completes once both dispatchers have stopped.</returns>
	/// <exception cref="ObjectDisposedException">This worker has been disposed.</exception>
	/// <remarks>
	/// A no-op if this worker was never started or has already been stopped — in particular it does not construct
	/// dispatchers it never started. Workflows stop before steps, the reverse of <see cref="StartAsync"/>; the
	/// step dispatcher is stopped even if stopping the workflow dispatcher throws.
	/// <para>
	/// If stopping throws — a cancelled <paramref name="cancellationToken"/> being the realistic path — this
	/// worker reverts to <em>started</em> rather than reporting a stop that did not happen. Retrying the stop is
	/// then the correct next move, and is safe: stopping an already-stopped dispatcher is a no-op. Without the
	/// revert the two states silently desynchronize, because a dispatcher that is still running accepts a later
	/// <see cref="StartAsync"/> as a no-op rather than rejecting it — so the worker would report a successful
	/// restart of something that never stopped.
	/// </para>
	/// </remarks>
	public async Task StopAsync(bool forced, CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);

		lock (_lifecycle)
		{
			if (!_started)
			{
				return;
			}

			_started = false;
		}

		try
		{
			try
			{
				if (CurrentWorkflowDispatcher is not null)
				{
					await CurrentWorkflowDispatcher.StopAsync(forced, cancellationToken).ConfigureAwait(false);
				}
			}
			finally
			{
				try
				{
					if (CurrentEntityDispatcher is not null)
					{
						await CurrentEntityDispatcher.StopAsync(forced, cancellationToken).ConfigureAwait(false);
					}
				}
				finally
				{
					if (CurrentStepDispatcher is not null)
					{
						await CurrentStepDispatcher.StopAsync(forced, cancellationToken).ConfigureAwait(false);
					}
				}
			}
		}
		catch
		{
			lock (_lifecycle)
			{
				_started = true;
			}

			throw;
		}

		// Deliberately outside the try/catch above: this loop is a metrics side-channel, not part of dispatch
		// correctness, so it must never trigger the "still started" rollback that a real dispatcher-stop failure
		// does. A failure here is logged and swallowed instead.
		await StopInstanceCountRefreshLoopQuietlyAsync().ConfigureAwait(false);

		// A side channel too: stopping the publisher never throws.
		if (_registryPublisher is { } publisher)
		{
			_registryPublisher = null;
			await publisher.StopAsync(cancellationToken).ConfigureAwait(false);
			publisher.Dispose();
		}

		if (!forced)
		{
			await FlushLogsQuietlyAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Builds what this worker publishes: its workflows and entities, cut to what a registry accepts.</summary>
	private WorkflowWorkerRegistration DescribeRegistration()
	{
		List<WorkflowDefinitionDescriptor> definitions =
		[
			.. _workflows.Keys.Select(key => Describe(WorkflowDefinitionKind.Workflow, key.Name, key.Version)),
			.. _entities.Keys.Select(key => Describe(WorkflowDefinitionKind.Entity, key.Name, key.Version)),
		];

		WorkflowWorkerRegistration fitted = WorkflowWorkerRegistryLimits.Fit(new WorkflowWorkerRegistration
		{
			WorkerId = WorkerId,
			HeartbeatInterval = HeartbeatInterval,
			Definitions = definitions,
		});

		int schemas = definitions.Count(static definition => definition.InputSchema is not null);
		int keptSchemas = fitted.Definitions.Count(static definition => definition.InputSchema is not null);
		if (fitted.Definitions.Count < definitions.Count || keptSchemas < schemas)
		{
			EngineLog.WorkerRegistryDefinitionsDropped(Logger, fitted.Definitions.Count, definitions.Count, keptSchemas, schemas);
		}

		return fitted;
	}

	private WorkflowDefinitionDescriptor Describe(WorkflowDefinitionKind kind, string name, string version) => new()
	{
		Kind = kind,
		Name = name,
		Version = version.Length == 0 ? null : version,
		InputSchema = InputSchemas.GetValueOrDefault((kind, name, version)),
	};

	/// <summary>Builds an id for one worker: the host name and process id, and enough of a random id to tell two workers of one process apart.</summary>
	internal static string NewWorkerId()
	{
		string host = Environment.MachineName;
		string suffix = Guid.NewGuid().ToString("N")[..8];
		return string.Create(CultureInfo.InvariantCulture, $"{(host.Length > 200 ? host[..200] : host)}:{Environment.ProcessId}:{suffix}");
	}

	/// <summary>Gives the log entries still queued a short while to reach the store.</summary>
	/// <remarks>A side channel like the instance-count loop: what does not make it in time is left behind, never reported as a failed stop.</remarks>
	private async Task FlushLogsQuietlyAsync(CancellationToken cancellationToken)
	{
		if (_logWriter is not { } writer)
		{
			return;
		}

		using CancellationTokenSource bounded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		bounded.CancelAfter(_logFlushTimeout);
		try
		{
			await writer.FlushAsync(bounded.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException)
		{
		}
	}

	/// <summary>Gets the writer both dispatchers share, or <see langword="null"/> when logs are not kept.</summary>
	private WorkflowLogWriter? GetLogWriter()
		=> CaptureLogs && _logStore is { } store
			? _logWriter ??= new WorkflowLogWriter(store, MaxLogEntryBytes, MaxLogEntriesPerExecution, Logger)
			: null;

	/// <summary>Stops both dispatchers gracefully, then disposes them.</summary>
	/// <returns>A task that completes once in-flight work has drained and both dispatchers are disposed.</returns>
	/// <remarks>
	/// The disposal path to prefer. A failure while stopping does not prevent disposal — the dispatchers are
	/// released either way, since leaking them to preserve an exception nobody can act on trades a recoverable
	/// problem for an unrecoverable one.
	/// </remarks>
	public async ValueTask DisposeAsync()
	{
		if (_disposed)
		{
			return;
		}

		try
		{
			await StopAsync(forced: false).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
		{
			EngineLog.WorkerStopFailedDuringDispose(Logger, exception);
		}

		Dispose();
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Does <strong>not</strong> drain: in-flight work is abandoned and later redelivered. Prefer
	/// <see cref="DisposeAsync"/>, or call <see cref="StopAsync"/> first — a synchronous dispose has nowhere to
	/// await a graceful stop, and blocking on one here would risk deadlocking the caller's context.
	/// </remarks>
	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;
		// Cancel-only, not awaited, for the same reason the dispatchers below aren't drained: this synchronous
		// path has nowhere to await, and StopAsync (which does await the loop) is the documented alternative.
		_instanceCountRefreshCancellation?.Cancel();
		_registryPublisher?.Dispose();
		CurrentWorkflowDispatcher?.Dispose();
		CurrentEntityDispatcher?.Dispose();
		CurrentStepDispatcher?.Dispose();
		_logWriter?.Complete();
		GC.SuppressFinalize(this);
	}

	private void ThrowIfRegistrationsClosed()
	{
		if (_registrationsClosed)
		{
			throw new InvalidOperationException(
				"This workflow worker has already been started; workflows, steps and middleware must all be registered before the first StartAsync call.");
		}
	}

	/// <summary>Builds the workflow dispatcher over a store, wiring every delegate the binding supplies.</summary>
	/// <remarks>
	/// The backoff hooks are wired deliberately, not incidentally: the pump defaults them to no delay, so a
	/// dispatcher built without them turns a store outage into a hot loop against the failing store.
	/// </remarks>
	private WorkflowDispatcher BuildStoreWorkflowDispatcher(IWorkflowStore store, RegisteredInstanceCatalog<WorkflowDefinition> catalog)
	{
		WorkflowStoreBinding binding = NewBinding(store);

		return new WorkflowDispatcher("workflows", binding.FetchWorkflowAsync, request => binding.CheckpointAsync(request), catalog)
		{
			MaxConcurrentWorkItems = MaxConcurrentWorkflows,
			SupportsApprovals = store is IWorkflowApprovalStore,
			LogWriter = GetLogWriter(),
			DispatcherCount = WorkflowDispatcherCount,
			RenewWorkItem = binding.RenewWorkflowAsync,
			AbandonWorkItem = binding.AbandonWorkflowAsync,
			ReleaseWorkItem = binding.ReleaseWorkflowAsync,
			GetFetchBackoffSeconds = WorkflowStoreBinding.GetFetchBackoffSeconds,
			GetProcessBackoffSeconds = WorkflowStoreBinding.GetProcessBackoffSeconds,
			ServiceScopeFactory = ServiceScopeFactory,
			PayloadSerializer = PayloadSerializer,
			TimeProvider = TimeProvider,
			Logger = Logger,
			Meter = Meter,
			ActivitySource = ActivitySource,
			GracefulStopTimeout = GracefulStopTimeout,
			MinRenewalInterval = MinRenewalInterval,
			MaxRenewalInterval = MaxRenewalInterval,
			RenewalSafetyMargin = RenewalSafetyMargin,
			MaxDeliveryAttempts = MaxDeliveryAttempts,
			MaxBackoff = MaxBackoff,
		};
	}

	/// <summary>Builds the step dispatcher over a store, wiring every delegate the binding supplies.</summary>
	private StepDispatcher BuildStoreStepDispatcher(IWorkflowStore store, RegisteredInstanceCatalog<StepDefinition> catalog)
	{
		WorkflowStoreBinding binding = NewBinding(store);

		return new StepDispatcher("steps", binding.FetchStepAsync, (item, response) => binding.RespondToStepAsync(item, response), catalog)
		{
			MaxConcurrentWorkItems = MaxConcurrentSteps,
			LogWriter = GetLogWriter(),
			DispatcherCount = StepDispatcherCount,
			RenewWorkItem = binding.RenewStepAsync,
			AbandonWorkItem = binding.AbandonStepAsync,
			GetFetchBackoffSeconds = WorkflowStoreBinding.GetFetchBackoffSeconds,
			GetProcessBackoffSeconds = WorkflowStoreBinding.GetProcessBackoffSeconds,
			ServiceScopeFactory = ServiceScopeFactory,
			PayloadSerializer = PayloadSerializer,
			TimeProvider = TimeProvider,
			Logger = Logger,
			Meter = Meter,
			ActivitySource = ActivitySource,
			GracefulStopTimeout = GracefulStopTimeout,
			MinRenewalInterval = MinRenewalInterval,
			MaxRenewalInterval = MaxRenewalInterval,
			RenewalSafetyMargin = RenewalSafetyMargin,
			MaxDeliveryAttempts = MaxDeliveryAttempts,
			MaxBackoff = MaxBackoff,
		};
	}

	/// <summary>Builds the entity dispatcher over a store, claiming from the entity pool rather than the workflow one.</summary>
	/// <remarks>
	/// <see cref="WorkflowStoreBinding.WorkItemKind"/> is the whole difference from the workflow dispatcher's
	/// binding, and it is load-bearing: the two pools are disjoint, so a binding left at the default would claim
	/// ordinary workflow instances and hand them to entity code that cannot run them.
	/// </remarks>
	private EntityDispatcher BuildStoreEntityDispatcher(IWorkflowStore store, RegisteredInstanceCatalog<EntityDefinition> catalog)
	{
		WorkflowStoreBinding binding = NewBinding(store, WorkflowWorkItemKind.Entity);

		return new EntityDispatcher("entities", binding.FetchWorkflowAsync, request => binding.CheckpointAsync(request), catalog)
		{
			MaxConcurrentWorkItems = MaxConcurrentEntities,
			DispatcherCount = EntityDispatcherCount,
			RenewWorkItem = binding.RenewWorkflowAsync,
			AbandonWorkItem = binding.AbandonWorkflowAsync,
			ReleaseWorkItem = binding.ReleaseWorkflowAsync,
			GetFetchBackoffSeconds = WorkflowStoreBinding.GetFetchBackoffSeconds,
			GetProcessBackoffSeconds = WorkflowStoreBinding.GetProcessBackoffSeconds,
			ServiceScopeFactory = ServiceScopeFactory,
			PayloadSerializer = PayloadSerializer,
			TimeProvider = TimeProvider,
			Logger = Logger,
			Meter = Meter,
			ActivitySource = ActivitySource,
			GracefulStopTimeout = GracefulStopTimeout,
			MinRenewalInterval = MinRenewalInterval,
			MaxRenewalInterval = MaxRenewalInterval,
			RenewalSafetyMargin = RenewalSafetyMargin,
			MaxDeliveryAttempts = MaxDeliveryAttempts,
			MaxBackoff = MaxBackoff,
		};
	}

	private WorkflowStoreBinding NewBinding(IWorkflowStore store, WorkflowWorkItemKind workItemKind = WorkflowWorkItemKind.Workflow) => new(store)
	{
		TimeProvider = TimeProvider,
		WorkItemKind = workItemKind,
		MaxDeliveryAttempts = MaxDeliveryAttempts,
		RetryDelayBase = RetryDelayBase,
		RetryDelayMax = RetryDelayMax,
	};

	/// <summary>Strips the version from an entity registration, so a caller cannot register one that can never resolve.</summary>
	/// <remarks>
	/// An entity is addressed as <c>@name@key</c>, which carries no version, so the dispatcher always resolves
	/// with a <see langword="null"/> version. A registration made under a non-empty version would sit in the
	/// catalog looking correct and never match anything — a silent misconfiguration rather than a rejected call,
	/// which is why it is normalized rather than validated.
	/// </remarks>
	private static InstanceFactory<EntityDefinition> Unversioned(InstanceFactory<EntityDefinition> registration)
		=> string.IsNullOrEmpty(registration.Version)
			? registration
			: new InstanceFactory<EntityDefinition>(registration.Name, version: null, registration.Create);

	private WorkflowDispatcher BuildWorkflowDispatcher()
	{
		WorkflowDispatcher dispatcher = _createWorkflowDispatcher(_workflows)
			?? throw new InvalidOperationException("The workflow dispatcher factory returned null.");

		foreach (Func<DispatchContext, Func<Task>, Task> middleware in _workflowMiddleware)
		{
			dispatcher.Use(middleware);
		}

		return dispatcher;
	}

	private StepDispatcher BuildStepDispatcher()
	{
		StepDispatcher dispatcher = _createStepDispatcher(_steps)
			?? throw new InvalidOperationException("The step dispatcher factory returned null.");

		foreach (Func<DispatchContext, Func<Task>, Task> middleware in _stepMiddleware)
		{
			dispatcher.Use(middleware);
		}

		return dispatcher;
	}

	/// <summary>Builds the entity dispatcher, or returns <see langword="null"/> when this worker should not run one.</summary>
	/// <remarks>
	/// <strong>No registrations means no dispatcher.</strong> A running entity dispatcher with an empty catalog
	/// could only ever claim entity work it cannot resolve, and every such claim is consumed and parked — so a
	/// worker that merely forgot to register its entities would silently discard their signals instead of
	/// leaving them queued for a worker that does have them.
	/// </remarks>
	private EntityDispatcher? BuildEntityDispatcher()
	{
		if (_createEntityDispatcher is null || _entityRegistrationCount == 0)
		{
			return null;
		}

		EntityDispatcher dispatcher = _createEntityDispatcher(_entities)
			?? throw new InvalidOperationException("The entity dispatcher factory returned null.");

		foreach (Func<DispatchContext, Func<Task>, Task> middleware in _entityMiddleware)
		{
			dispatcher.Use(middleware);
		}

		return dispatcher;
	}

	/// <summary>Stops a dispatcher while unwinding a failed start, without letting a secondary failure mask the original one.</summary>
	private async Task StopQuietlyAsync(StepDispatcher dispatcher)
	{
		try
		{
			await dispatcher.StopAsync(forced: true, CancellationToken.None).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
		{
			EngineLog.WorkerDispatcherStopFailedDuringUnwind(Logger, "step", exception);
		}
	}

	/// <summary>Stops the workflow dispatcher while unwinding a failed start.</summary>
	private async Task StopQuietlyAsync(WorkflowDispatcher dispatcher)
	{
		try
		{
			await dispatcher.StopAsync(forced: true, CancellationToken.None).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
		{
			EngineLog.WorkerDispatcherStopFailedDuringUnwind(Logger, "workflow", exception);
		}
	}

	/// <summary>Stops the entity dispatcher while unwinding a failed start; a no-op when this worker runs none.</summary>
	private async Task StopQuietlyAsync(EntityDispatcher? dispatcher)
	{
		if (dispatcher is null)
		{
			return;
		}

		try
		{
			await dispatcher.StopAsync(forced: true, CancellationToken.None).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
		{
			EngineLog.WorkerDispatcherStopFailedDuringUnwind(Logger, "entity", exception);
		}
	}

	/// <summary>Refreshes <see cref="EngineMetrics.UpdateInstanceCounts"/> on <see cref="InstanceCountRefreshInterval"/> until cancelled.</summary>
	private async Task RunInstanceCountRefreshLoopAsync(IWorkflowStateStore store, CancellationToken cancellationToken)
	{
		EngineMetrics metrics = EngineMetrics.For(Meter);

		while (!cancellationToken.IsCancellationRequested)
		{
			try
			{
				await Task.Delay(InstanceCountRefreshInterval, TimeProvider, cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException)
			{
				return;
			}

			if (cancellationToken.IsCancellationRequested)
			{
				return;
			}

			try
			{
				// Hidden instances are counted too: a hidden sub-workflow is live work a worker carries.
				WorkflowCountResult result = await store.CountAsync(new WorkflowQuery { IncludeHidden = true }, cancellationToken).ConfigureAwait(false);
				metrics.UpdateInstanceCounts(result.CountsByStatus);
			}
			catch (OperationCanceledException)
			{
				return;
			}
			catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
			{
				EngineLog.InstanceCountRefreshFailed(Logger, exception);
			}
		}
	}

	/// <summary>Cancels and awaits the instance-count refresh loop, if one is running; failures are logged, never thrown.</summary>
	private async Task StopInstanceCountRefreshLoopQuietlyAsync()
	{
		if (_instanceCountRefreshCancellation is null || _instanceCountRefreshLoop is null)
		{
			return;
		}

		try
		{
			await _instanceCountRefreshCancellation.CancelAsync().ConfigureAwait(false);
			await _instanceCountRefreshLoop.ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException)
		{
			EngineLog.InstanceCountRefreshFailed(Logger, exception);
		}
		finally
		{
			_instanceCountRefreshCancellation.Dispose();
			_instanceCountRefreshCancellation = null;
			_instanceCountRefreshLoop = null;
		}
	}
}
