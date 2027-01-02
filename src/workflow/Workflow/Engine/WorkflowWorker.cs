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
public sealed partial class WorkflowWorker : IDisposable, IAsyncDisposable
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
	private readonly IWorkflowStore? _store;
	private WorkflowLimitBackstopHostedService? _limitBackstop;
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
		_store = store;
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

	/// <summary>Gets the limits and fairness configuration stored when the worker starts.</summary>
	/// <value>What the builder was told; empty unless something was declared.</value>
	internal WorkflowLimitDeclarations LimitDeclarations { get; init; } = new();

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

	/// <summary>Gets what is published about a definition besides its input schema, keyed as <see cref="InputSchemas"/> is.</summary>
	internal IReadOnlyDictionary<(WorkflowDefinitionKind Kind, string Name, string Version), WorkflowDefinitionDescriptor> DefinitionDetails { get; init; }
		= new Dictionary<(WorkflowDefinitionKind Kind, string Name, string Version), WorkflowDefinitionDescriptor>();

	/// <summary>Gets the catalogue entries of the steps to publish.</summary>
	internal IReadOnlyList<WorkflowStepDescriptor> StepDescriptors { get; init; } = [];

	/// <summary>Gets the reads of the sources of further steps to publish, made before the registration and at each heartbeat.</summary>
	internal IReadOnlyList<Func<CancellationToken, Task<IReadOnlyList<WorkflowStepDescriptor>>>> StepCatalogSources { get; init; } = [];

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

	/// <summary>Tells whether a workflow of a name and version is registered, for a test environment that explains a stall.</summary>
	/// <param name="name">The registered name.</param>
	/// <param name="version">The registered version, or <see langword="null"/> for the unversioned registration.</param>
	/// <returns><see langword="true"/> when a turn of that workflow can run here.</returns>
	internal bool RunsWorkflow(string name, string? version) => _workflows.TryGet(name, version, out _);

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
}
