// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Fetches durable-entity work items, applies the claimed batch's operations to the entity's state one at a
/// time, and commits the result as a new execution.
/// </summary>
/// <remarks>
/// The third dispatcher, alongside
/// <see cref="WorkflowDispatcher"/> and <see cref="StepDispatcher"/>, and structurally the simplest of the three:
/// an entity has no replay, no history to reconcile against and no awaited tasks, so a batch is a straight
/// sequential fold over the messages the claim delivered.
/// <para>
/// <strong>Entities claim from their own pool, and that is a precondition rather than a tuning choice</strong>
/// An entity batch holds its work item far longer than a typical workflow turn, so sharing a pool
/// would let one hot entity starve workflow dispatch; the store expresses the split as
/// <see cref="WorkflowWorkItemKind"/>, which in PostgreSQL selects one of two partial indexes.
/// </para>
/// <para>
/// <strong>An entity is an ordinary workflow instance, and its state is the current execution's input.</strong>
/// Every batch therefore commits a <em>new</em> execution carrying the state forward — the perpetual
/// continue-as-new rotation — which is also what makes the state readable by
/// <c>FN_GET_ENTITY</c> without the store knowing anything about entities beyond the shape of the instance id.
/// </para>
/// <para>
/// <strong>What a batch does not do is queue.</strong> An earlier design carried undrained operations forward
/// inside the execution's input; bounding the claim itself removed the need. Messages beyond the bound simply
/// stay in the inbox, and because a checkpoint recomputes an instance's visibility from a fresh scan of that
/// inbox, the remainder re-reveals the entity the moment this batch commits. No continuation marker, no reserved
/// operation names, and no backlog rewritten on every rotation.
/// </para>
/// </remarks>
public sealed class EntityDispatcher : IDisposable
{
	private const int DEFAULT_MAX_CONCURRENT_WORK_ITEMS = 20;
	private const int DEFAULT_MAX_DELIVERY_ATTEMPTS = 10;

	/// <summary>The <see cref="DispatchContext"/> key under which the batch's entity name is stashed.</summary>
	/// <remarks>
	/// Named rather than type-keyed: <see cref="DispatchContext.SetProperty{T}(T)"/>'s type-keyed overload would
	/// collide entity name with <see cref="ENTITY_KEY_PROPERTY"/>, since both are plain <see cref="string"/>
	/// values. Read with <c>context.GetProperty&lt;string&gt;(EntityDispatcher.ENTITY_NAME_PROPERTY)</c>.
	/// </remarks>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "UPPER_SNAKE_CASE is this codebase's convention for every const field, per docs/dev/code-standards.md.")]
	public const string ENTITY_NAME_PROPERTY = "EntityName";

	/// <summary>The <see cref="DispatchContext"/> key under which the batch's entity key is stashed.</summary>
	/// <remarks>See <see cref="ENTITY_NAME_PROPERTY"/> for why this is named rather than type-keyed.</remarks>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "UPPER_SNAKE_CASE is this codebase's convention for every const field, per docs/dev/code-standards.md.")]
	public const string ENTITY_KEY_PROPERTY = "EntityKey";

	private readonly string _name;
	private readonly Func<TimeSpan, CancellationToken, Task<WorkflowWorkItem?>> _fetch;
	private readonly Func<WorkflowCheckpointRequest, Task> _checkpoint;
	private readonly RegisteredInstanceCatalog<EntityDefinition> _catalog;
	private readonly DispatchPipeline _pipeline = new();
	private WorkItemPump<WorkflowWorkItem>? _pump;
	private bool _disposed;

	/// <summary>Initializes a new instance of the <see cref="EntityDispatcher"/> class.</summary>
	/// <param name="name">A name identifying this dispatcher for logging and diagnostics.</param>
	/// <param name="fetch">Fetches the next entity work item, waiting up to the given timeout; returns <see langword="null"/> if none is available.</param>
	/// <param name="checkpoint">Atomically persists one dispatched batch's result.</param>
	/// <param name="catalog">Resolves an <see cref="EntityDefinition"/> by the registered entity name parsed from the instance id.</param>
	/// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="fetch"/>, <paramref name="checkpoint"/>, or <paramref name="catalog"/> is <see langword="null"/>.</exception>
	public EntityDispatcher(
		string name,
		Func<TimeSpan, CancellationToken, Task<WorkflowWorkItem?>> fetch,
		Func<WorkflowCheckpointRequest, Task> checkpoint,
		RegisteredInstanceCatalog<EntityDefinition> catalog)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(fetch);
		ArgumentNullException.ThrowIfNull(checkpoint);
		ArgumentNullException.ThrowIfNull(catalog);

		this._name = name;
		this._fetch = fetch;
		this._checkpoint = checkpoint;
		this._catalog = catalog;
	}

	/// <summary>Adds a middleware component every batch dispatch runs through.</summary>
	/// <param name="middleware">The middleware; its second parameter continues to the next component, ending in the engine's own batch fold.</param>
	/// <remarks>
	/// The first component added is the <em>outermost</em>: it runs first on the way in and last on the way out,
	/// with each later component nested inside it. Registration order is therefore also execution order.
	/// <para>
	/// Unlike <see cref="WorkflowDispatcher"/> (once per generation) or <see cref="StepDispatcher"/> (once per
	/// work item), an entity has no generations or individual invocations to run the pipeline around — one run
	/// wraps the whole claimed batch, from entity/definition resolution through every operation the batch folds
	/// over. A component that never calls its continuation leaves the batch unchanged: it still commits (or
	/// rotates, if nothing was ever there), just with no operation applied — the same "silent middleware must not
	/// look like success" accounting <see cref="StepDispatcher.Use"/> applies to a step's own short-circuit.
	/// </para>
	/// </remarks>
	public void Use(Func<DispatchContext, Func<Task>, Task> middleware)
	{
		ArgumentNullException.ThrowIfNull(middleware);
		_pipeline.Use(middleware);
	}

	/// <summary>Gets the maximum number of entity work items processed concurrently.</summary>
	/// <remarks>Different entities are unordered with respect to each other, so they dispatch concurrently; two operations on the <em>same</em> entity never do, because one exclusive claim covers the whole batch.</remarks>
	public int MaxConcurrentWorkItems { get; init; } = DEFAULT_MAX_CONCURRENT_WORK_ITEMS;

	/// <summary>Gets the number of independent fetch/dispatch loops this dispatcher runs.</summary>
	public int DispatcherCount { get; init; } = 1;

	/// <summary>Gets the hook invoked to hand a fetched work item back without processing it.</summary>
	public Func<WorkflowWorkItem, Task>? ReleaseWorkItem { get; init; }

	/// <summary>Gets the hook invoked when a work item's processing fails, before <see cref="ReleaseWorkItem"/>.</summary>
	public Func<WorkflowWorkItem, Task>? AbandonWorkItem { get; init; }

	/// <summary>Gets the maximum number of times an unregistered entity's batch may be claimed before it is parked instead of retried again. Defaults to ten; zero disables the cutoff (parks on first sight).</summary>
	/// <remarks>
	/// Read from <see cref="WorkflowWorkItem.DequeueCount"/> — see <see cref="WorkflowDispatcher.MaxDeliveryAttempts"/>
	/// for why this is a consecutive-failure streak, not a lifetime total. Below this ceiling, an unregistered
	/// name is retried (thrown as <see cref="WorkAbortedException"/>, letting the pump abandon it with a growing
	/// delay) rather than parked outright — safe now that abandon holds a claim back by that delay instead of
	/// resetting its visibility to the oldest pending message, which is what made parking on first sight the only
	/// safe choice before backoff-on-abandon existed (see the call site's own remarks).
	/// </remarks>
	public int MaxDeliveryAttempts { get; init; } = DEFAULT_MAX_DELIVERY_ATTEMPTS;

	/// <summary>Gets the hook invoked periodically to extend a work item's lease while its batch runs, or <see langword="null"/> if this dispatcher's provider has no lease to renew.</summary>
	/// <remarks>Matters more here than for a workflow turn: an entity batch applies many operations under one lease, so it is the dispatcher most likely to outlive its lock without renewal.</remarks>
	public Func<WorkflowWorkItem, CancellationToken, Task>? RenewWorkItem { get; init; }

	/// <summary>Gets the minimum delay between successive lock-renewal attempts.</summary>
	public TimeSpan MinRenewalInterval { get; init; } = TimeSpan.FromSeconds(5);

	/// <summary>Gets the maximum delay between successive lock-renewal attempts.</summary>
	public TimeSpan MaxRenewalInterval { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets how far ahead of a work item's lock expiry a renewal is attempted.</summary>
	public TimeSpan RenewalSafetyMargin { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets the function computing how many seconds to back off after a fetch failure.</summary>
	public Func<Exception, int> GetFetchBackoffSeconds { get; init; } = static _ => 0;

	/// <summary>Gets the function computing how many seconds to back off after a processing failure.</summary>
	public Func<Exception, int> GetProcessBackoffSeconds { get; init; } = static _ => 0;

	/// <summary>Gets the longest a single dispatch loop's own backoff delay is allowed to grow to. Defaults to one minute.</summary>
	public TimeSpan MaxBackoff { get; init; } = TimeSpan.FromMinutes(1);

	/// <summary>Gets how long a message deferred by a held critical section waits before it is redelivered. Defaults to five seconds.</summary>
	/// <remarks>
	/// An entity inside somebody else's critical section cannot act on anything but that holder's calls, so
	/// everything else is re-sent to itself with this delay. It is a poll rather than a wakeup, deliberately:
	/// the alternative is a durable waiter list on every entity, which costs a write on every lock operation to
	/// remove a latency nobody inside a critical section is waiting on.
	/// </remarks>
	public TimeSpan DeferredMessageRetryInterval { get; init; } = TimeSpan.FromSeconds(5);

	/// <summary>Gets the timeout passed to the fetch delegate on every call.</summary>
	public TimeSpan FetchTimeout { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets the maximum time a graceful <see cref="StopAsync"/> waits for in-flight work to finish.</summary>
	public TimeSpan GracefulStopTimeout { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets the factory used to create a DI scope for each dispatched batch, or <see langword="null"/> to resolve without a scope.</summary>
	/// <remarks>One scope spans the whole batch, not one per operation: a batch is one unit of work and commits as one transaction, so a scoped dependency that differed between two operations in it would be observing a boundary the storage layer does not have.</remarks>
	public IServiceScopeFactory? ServiceScopeFactory { get; init; }

	/// <summary>Gets the serializer used for operation replies and requested-effect payloads.</summary>
	public IPayloadSerializer PayloadSerializer { get; init; } = JsonPayloadSerializer.Default;

	/// <summary>Gets the time provider driving every marker timestamp and backoff delay.</summary>
	public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

	/// <summary>Gets the logger this dispatcher reports failures to.</summary>
	public ILogger Logger { get; init; } = NullLogger.Instance;

	/// <summary>Gets the meter this dispatcher's pump publishes metrics to.</summary>
	public Meter Meter { get; init; } = WorkflowEngineMeter.Instance;

	/// <summary>Gets the source this dispatcher's per-batch spans are started from. Defaults to the engine's shared source.</summary>
	public ActivitySource ActivitySource { get; init; } = EngineTracing.Source;

	/// <summary>Gets the instrument set for <see cref="Meter"/>, materialized on first use.</summary>
	/// <remarks><see cref="Meter"/> is <see langword="init"/>-only and therefore set after the constructor runs, so this must never be built eagerly.</remarks>
	private EngineMetrics Metrics => field ??= EngineMetrics.For(Meter);

	/// <summary>Gets a value indicating whether this dispatcher's fetch/dispatch loops are currently running.</summary>
	internal bool IsRunning => _pump?.IsRunning ?? false;

	/// <summary>Starts <see cref="DispatcherCount"/> independent fetch/dispatch loops.</summary>
	/// <param name="cancellationToken">A token to observe while acquiring the internal start lock.</param>
	/// <returns>A task that completes once every loop has been launched.</returns>
	public async Task StartAsync(CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		_pump ??= BuildPump();
		await _pump.StartAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Stops every running fetch/dispatch loop.</summary>
	/// <param name="forced"><see langword="true"/> to return without waiting for in-flight batches; <see langword="false"/> to wait up to <see cref="GracefulStopTimeout"/>.</param>
	/// <param name="cancellationToken">A token to observe while stopping.</param>
	/// <returns>A task that completes once every loop has stopped.</returns>
	public async Task StopAsync(bool forced, CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		if (_pump is not null)
		{
			await _pump.StopAsync(forced, cancellationToken).ConfigureAwait(false);
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;
		_pump?.Dispose();
		GC.SuppressFinalize(this);
	}

	/// <summary>Builds the custom status an entity publishes, from the tokens the store's queries match on.</summary>
	/// <param name="state">The entity's state after the batch, or <see langword="null"/> if it has none.</param>
	/// <param name="lockedBy">The instance holding the entity's critical section, or <see langword="null"/> if unlocked.</param>
	/// <param name="backlog">The number of operations still waiting, or zero if none are.</param>
	/// <returns>The serialized custom status.</returns>
	/// <remarks>
	/// Written by hand rather than through a serializer, deliberately: the field names are a contract with the store
	/// routines that read them, and a naming policy applied by a serializer would make every entity in the deployment
	/// invisible to every query at once. The holder's id is escaped, so any instance id leaves the status readable.
	/// Each field is emitted only when it is meaningful, which is what lets "empty entity" be the absence of all three.
	/// See <see cref="EntityStatusTokens"/>.
	/// </remarks>
	internal static string BuildCustomStatus(string? state, string? lockedBy, int backlog)
	{
		StringBuilder builder = new("{");

		if (state is not null)
		{
			builder.Append(EntityStatusTokens.EXISTS);
		}

		if (lockedBy is not null)
		{
			AppendSeparator(builder);
			builder.Append(EntityStatusTokens.LOCKED_BY).Append(JsonEncodedText.Encode(lockedBy, JavaScriptEncoder.UnsafeRelaxedJsonEscaping).Value).Append('"');
		}

		if (backlog > 0)
		{
			AppendSeparator(builder);
			builder.Append(EntityStatusTokens.BACKLOG).Append(backlog.ToString(CultureInfo.InvariantCulture));
		}

		return builder.Append('}').ToString();

		static void AppendSeparator(StringBuilder builder)
		{
			if (builder.Length > 1)
			{
				builder.Append(',');
			}
		}
	}

	private WorkItemPump<WorkflowWorkItem> BuildPump() => new(_name, static workItem => workItem.InstanceId, _fetch, ProcessAsync)
	{
		MaxConcurrentWorkItems = MaxConcurrentWorkItems,
		DispatcherCount = DispatcherCount,
		ReleaseWorkItem = ReleaseWorkItem,
		AbandonWorkItem = AbandonWorkItem,
		GetFetchBackoffSeconds = GetFetchBackoffSeconds,
		GetProcessBackoffSeconds = GetProcessBackoffSeconds,
		MaxBackoff = MaxBackoff,
		FetchTimeout = FetchTimeout,
		GracefulStopTimeout = GracefulStopTimeout,
		TimeProvider = TimeProvider,
		Logger = Logger,
		Meter = Meter,
	};

	/// <summary>Renews, processes and checkpoints one claimed batch, cancelling it early on a lost lease or a pump abort.</summary>
	/// <param name="workItem">The claimed batch to process.</param>
	/// <param name="abortToken">Cancelled on a forced <see cref="StopAsync"/> or a graceful one that outran <see cref="GracefulStopTimeout"/> — see <see cref="WorkItemPump{T}"/>'s abort-aware constructor.</param>
	private async Task ProcessAsync(WorkflowWorkItem workItem, CancellationToken abortToken)
	{
		using IDisposable? dispatchScope = Logger.DispatchScope(workItem.InstanceId, workItem.ExecutionId);
		using IServiceScope? scope = ServiceScopeFactory?.CreateScope();
		using CancellationTokenSource renewCancellation = new();

		// Kept separate from abortToken, not merely linked into the combined token below, so the catch after
		// ProcessBatchAsync can tell the two apart: an abort must propagate as a plain OperationCanceledException
		// (the pump's own abort handling releases it, no backoff), while a lease loss must not — it is a failure
		// the pump should back off from immediately retrying only because ComputeBackoffSeconds special-cases
		// LeaseLostException, not because it looks like a cancellation. Shares that binding with WorkflowDispatcher
		// (WorkItemKind.Entity selects the same code path), so the same rethrow keeps this dispatcher's backoff
		// consistent with that one.
		using CancellationTokenSource leaseLostSource = new();
		using CancellationTokenSource combined = CancellationTokenSource.CreateLinkedTokenSource(abortToken, leaseLostSource.Token);

		LockRenewalLoop renewalLoop = new(_name, TimeProvider, Logger)
		{
			MinInterval = MinRenewalInterval,
			MaxInterval = MaxRenewalInterval,
			SafetyMargin = RenewalSafetyMargin,

			// Wired for the same reason the other two dispatchers wire it: without it the loop records its
			// renewals against a default instrument set rather than this dispatcher's meter, so entity lease
			// renewals silently stop appearing wherever the rest of the engine's telemetry lands.
			Metrics = Metrics,
		};

		Task? renewTask = renewalLoop.StartIfNeeded(
			() => workItem.LockedUntilUtc,
			workItem.InstanceId,
			RenewWorkItem is null ? null : ct => RenewWorkItem(workItem, ct),
			renewCancellation.Token,
			onLeaseLost: leaseLostSource.Cancel);

		try
		{
			await ProcessBatchAsync(workItem, scope?.ServiceProvider, combined.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException exception) when (leaseLostSource.IsCancellationRequested)
		{
			throw new LeaseLostException($"The lease for entity instance '{workItem.InstanceId}' was lost while its batch was being processed.", exception);
		}
		finally
		{
			if (renewTask is not null)
			{
				await renewCancellation.CancelAsync().ConfigureAwait(false);
				try
				{
					await renewTask.ConfigureAwait(false);
				}
				catch (Exception exception) when (!exception.IsFatal())
				{
					EngineLog.EntityRenewalStopFailed(Logger, _name, workItem.InstanceId, exception);
				}
			}
		}
	}

	private async Task ProcessBatchAsync(WorkflowWorkItem workItem, IServiceProvider? serviceProvider, CancellationToken cancellationToken)
	{
		long batchStartedAt = TimeProvider.GetTimestamp();

		// Parsed from the instance id, never from the replay state. An entity auto-started by a signal has an
		// INSTANCES row but no history at all, so its replay state has no ExecutionStarted event — and
		// WorkflowReplayState.Name throws rather than returning null in exactly that case. Stays outside the
		// pipeline entirely, before any Activity exists — analogous to StepDispatcher's own DequeueCount poison
		// gate living before DispatchAsync — since there is no entity name yet for middleware to key off.
		if (!EntityInstanceId.TryParse(workItem.InstanceId, out string? entityName, out string? entityKey)
			|| string.IsNullOrWhiteSpace(entityName))
		{
			EngineLog.EntityIdMalformed(Logger, _name, workItem.InstanceId);
			Metrics.RecordEntityBatch(EngineMetrics.UNRESOLVED_NAME, EngineMetrics.ENTITY_BATCH_PARKED, TimeProvider.GetElapsedTime(batchStartedAt));
			cancellationToken.ThrowIfCancellationRequested();
			await ParkAsync(workItem, entityName: null, $"'{workItem.InstanceId}' is not a valid entity instance id.").ConfigureAwait(false);
			return;
		}

		// Server: the worker side of signals raised elsewhere. Every signal that carried a context becomes a
		// LINK rather than a parent, because signalling is fire-and-forget — the sender did not wait for this
		// batch, so the two are causally related but not nested. Rooted explicitly so a batch never attaches to
		// whatever ambient activity the host happened to be in.
		using Activity? activity = EngineTracing.StartRooted(
			ActivitySource,
			EngineTracing.SpanName(EngineTracing.ENTITY_SPAN, entityName),
			ActivityKind.Server,
			default,
			CollectSignalLinks(workItem.NewMessages));

		activity?.SetTag(EngineMetrics.ENTITY_NAME_TAG, entityName);
		activity?.SetTag(EngineTracing.INSTANCE_ID_ATTRIBUTE, workItem.InstanceId);
		activity?.SetTag(EngineTracing.EXECUTION_ID_ATTRIBUTE, workItem.ExecutionId);

		DispatchContext context = new();
		context.SetProperty(workItem);

		// Named, not type-keyed: DispatchContext keys a plain SetProperty<string> call by typeof(string).FullName,
		// so entityName and entityKey would collide under the same key if both used it. See DispatchContext's own
		// remarks for the named-key overload this is the first consumer of.
		context.SetProperty(ENTITY_NAME_PROPERTY, entityName);
		context.SetProperty(ENTITY_KEY_PROPERTY, entityKey);
		if (serviceProvider is not null)
		{
			// The explicit type argument matters here too — see StepDispatcher.DispatchAsync's identical remark.
			context.SetProperty<IServiceProvider>(serviceProvider);
		}

		// Seeded from the batch's pre-fold state, before any middleware or the terminal stage below has run: a
		// middleware component that never calls its continuation leaves this exactly as it is, which is what
		// makes "commit with no operation applied" the correct default for a short-circuited batch, mirroring how
		// StepDispatcher.DispatchAsync defaults an unclaimed response to an empty StepCompletedRecord.
		EntityBatchOutcome outcome = new()
		{
			State = workItem.ReplayState.ExecutionStartedEvent?.Input,

			HeldLock = HeldLockOf(workItem),
		};

		await _pipeline.RunAsync(
			context,
			_ => RunBatchAsync(workItem, entityName, entityKey, serviceProvider, activity, outcome, cancellationToken)).ConfigureAwait(false);

		// A lease lost (or abort requested) during the pipeline run, after its own per-operation check already
		// passed, must still stop this checkpoint from racing whoever now owns it.
		cancellationToken.ThrowIfCancellationRequested();

		if (outcome.ParkReason is { } parkReason)
		{
			activity?.SetTag(EngineMetrics.OUTCOME_TAG, EngineMetrics.ENTITY_BATCH_PARKED);
			if (outcome.IsPoisoned)
			{
				Metrics.WorkItemPoisoned(_name);
			}

			Metrics.RecordEntityBatch(entityName, EngineMetrics.ENTITY_BATCH_PARKED, TimeProvider.GetElapsedTime(batchStartedAt));
			await ParkAsync(workItem, entityName, parkReason).ConfigureAwait(false);
			return;
		}

		activity?.SetTag(EngineMetrics.OUTCOME_TAG, EngineMetrics.ENTITY_BATCH_COMMITTED);
		Metrics.RecordEntityBatch(entityName, EngineMetrics.ENTITY_BATCH_COMMITTED, TimeProvider.GetElapsedTime(batchStartedAt));
		await CommitAsync(workItem, entityName, outcome.State, outcome.Messages, outcome.HeldLock).ConfigureAwait(false);
	}

	/// <summary>
	/// The pipeline's terminal stage: resolves the entity and its definition, then folds the batch's messages
	/// over its state. Everything up to but not including <see cref="ParkAsync"/>/<see cref="CommitAsync"/>,
	/// which the caller applies once after the whole pipeline — including every registered middleware — returns,
	/// mirroring <see cref="StepDispatcher.DispatchAsync"/>'s own terminal-stage split.
	/// </summary>
	private async Task RunBatchAsync(
		WorkflowWorkItem workItem,
		string entityName,
		string entityKey,
		IServiceProvider? serviceProvider,
		Activity? activity,
		EntityBatchOutcome outcome,
		CancellationToken cancellationToken)
	{
		if (!_catalog.TryGet(entityName, version: null, out InstanceFactory<EntityDefinition>? factory))
		{
			if (MaxDeliveryAttempts <= 0 || workItem.DequeueCount <= MaxDeliveryAttempts)
			{
				// Retried, NOT parked, while there is still budget left: a rolling deploy where this worker just
				// has not picked up the registration yet should resolve on its own well within MaxDeliveryAttempts.
				// Parks at DequeueCount > MaxDeliveryAttempts (attempt Max+1), matching StepDispatcher's and
				// WorkflowDispatcher's own crash-loop gates exactly, so the same configured value means the same
				// number of attempts across every dispatcher.
				// Thrown so the pump abandons it — safe now that abandon backs off by a growing delay instead of
				// resetting visibility to the oldest pending message, which is what the old park-on-first-sight
				// design existed solely to avoid (a typo'd name would otherwise sort first on every subsequent
				// claim and throttle the whole entity pool forever). Propagates through every registered
				// middleware and out of the pipeline run, exactly as an unrelated middleware exception does.
				EngineLog.EntityNotRegisteredRetrying(Logger, _name, entityName, workItem.InstanceId, workItem.DequeueCount, MaxDeliveryAttempts);
				throw new WorkAbortedException($"No entity named '{entityName}' is registered on the worker that claimed this batch.");
			}

			// Parked: MaxDeliveryAttempts worth of chances already passed without the entity ever becoming
			// registered, so this is very unlikely to still be a rolling-deploy race.
			EngineLog.EntityNotRegistered(Logger, _name, entityName, workItem.InstanceId, workItem.NewMessages.Count);
			outcome.IsPoisoned = true;
			outcome.ParkReason = $"No entity named '{entityName}' is registered on the worker that claimed this batch.";
			return;
		}

		EntityDefinition definition;
		try
		{
			definition = factory.Create(serviceProvider);
		}
		catch (Exception exception) when (!exception.IsFatal())
		{
			// A registration factory runs user code and resolves dependencies, so it can fail for reasons that
			// have nothing to do with this batch. Letting that escape would abandon the work item and re-create
			// the same starvation the unresolved-name branch above exists to avoid.
			EngineLog.EntityDefinitionFactoryFailed(Logger, _name, entityName, workItem.InstanceId, exception);
			activity?.AddException(exception);
			activity?.SetTag(EngineTracing.FAILURE_CATEGORY_ATTRIBUTE, FailureDetails.FromException(exception).Category.ToString());
			outcome.ParkReason = $"Entity '{entityName}' could not be constructed: {exception.Message}";
			return;
		}

		string? state = outcome.State;
		EntityLockRequestedRecord? heldLock = outcome.HeldLock;
		List<WorkflowMessage> effects = [];

		// Replies are kept apart from effects and never rolled back with them. An operation's effects are what
		// it CHOSE to cause and are discarded when it fails; a reply is what its caller is parked on, and is
		// owed whether the operation succeeded, failed, or was never recognized at all.
		List<WorkflowMessage> replies = [];

		foreach (WorkflowMessage message in workItem.NewMessages)
		{
			// Checked before every operation, including the first: a lease already lost (or an abort already
			// requested) must stop the fold here rather than run further operations whose eventual checkpoint
			// could race whoever now legitimately owns the claim.
			cancellationToken.ThrowIfCancellationRequested();

			switch (message.Event)
			{
				case EventRaisedRecord signal:
					// A signal carries no sender, so it cannot be attributed to the lock holder and always waits.
					// That is why a workflow inside a critical section must CALL the entities it locked.
					if (heldLock is not null)
					{
						Defer(replies, workItem, DeferredCopy(signal));
						break;
					}

					state = await ApplyAsync(
						definition, workItem, entityName, entityKey, signal.Name ?? string.Empty, signal.Input, call: null, state, effects, replies, activity).ConfigureAwait(false);
					break;

				case EntityCallScheduledRecord call:
					if (heldLock is not null && !string.Equals(heldLock.ReplyToInstanceId, call.ReplyToInstanceId, StringComparison.Ordinal))
					{
						Defer(replies, workItem, DeferredCopy(call));
						break;
					}

					state = await ApplyAsync(
						definition, workItem, entityName, entityKey, call.Name, call.Input, call, state, effects, replies, activity).ConfigureAwait(false);
					break;

				case EntityLockRequestedRecord request:
					heldLock = AcquireOrDefer(workItem, heldLock, request, replies);
					break;

				case EntityLockReleasedRecord release:
					heldLock = Release(heldLock, release.LockedBy);
					break;

				case EntityLockForceReleasedRecord forceRelease:
					heldLock = ForceRelease(workItem, heldLock, forceRelease);
					break;

				case ExecutionTerminatedRecord:
					// Terminating an entity deletes it, which is the same thing an operation setting its state to
					// null does — "has no state" and "does not exist" are one condition. Handled explicitly
					// because the alternative is the worst option available: consuming an operator's terminate,
					// reporting success, and changing nothing.
					//
					// The fold CONTINUES rather than stopping here. Messages are delivered in send order, so
					// anything after the terminate was sent after it, and a signal to a deleted entity creates it
					// again — exactly as a signal to one that never existed does. Stopping instead would consume
					// those messages (they are all in this claim's ConsumedMessageIds) without applying them,
					// which is silent operation loss rather than a decision anyone made.
					state = null;
					break;

				case ExecutionStartedRecord started:
					// Two different messages arrive as this type. The auto-start bootstrap's own genesis message
					// carries no input and needs nothing done — the instance row it asked for already exists. A
					// client that started the instance explicitly, however, carries the initial state in Input,
					// and dropping that would create the entity empty and say nothing about it.
					state = started.Input ?? state;
					break;

				default:
					EngineLog.EntityMessageUnsupported(Logger, _name, message.Event.EventType.ToString(), workItem.InstanceId);
					break;
			}
		}

		outcome.State = state;
		outcome.HeldLock = heldLock;
		outcome.Messages = [.. effects, .. replies];
	}

	/// <summary>
	/// The pipeline run's result, applied by <see cref="ProcessBatchAsync"/> once every middleware component (and
	/// the terminal stage, <see cref="RunBatchAsync"/>) has run.
	/// </summary>
	/// <remarks>
	/// Seeded with the batch's pre-fold state before the pipeline ever runs, so a middleware component that never
	/// calls its continuation leaves it unchanged — <see cref="ParkReason"/> stays <see langword="null"/>, and the
	/// batch commits exactly as it started, with no operation applied. See <see cref="EntityDispatcher.Use"/>.
	/// </remarks>
	private sealed class EntityBatchOutcome
	{
		/// <summary>Gets or sets the entity's state to commit, or <see langword="null"/> if it has none (deleted, or never existed).</summary>
		public string? State { get; set; }

		/// <summary>Gets or sets the critical section this entity is inside after the batch, or <see langword="null"/> if unlocked.</summary>
		public EntityLockRequestedRecord? HeldLock { get; set; }

		/// <summary>Gets or sets the effect and reply messages this batch produced, committed alongside the new execution.</summary>
		public List<WorkflowMessage> Messages { get; set; } = [];

		/// <summary>Gets or sets the reason this batch should be parked instead of committed, or <see langword="null"/> to commit.</summary>
		public string? ParkReason { get; set; }

		/// <summary>Gets or sets a value indicating whether parking this batch should also record a poisoned-work-item metric.</summary>
		public bool IsPoisoned { get; set; }
	}

	/// <summary>Collects a link for every message in this batch that carried a trace context.</summary>
	/// <remarks>
	/// Links rather than parents, even for a call. A batch mixes work from many senders — a caller that is
	/// genuinely waiting alongside signals that are not — so there is no single parent that would be true of the
	/// batch, and nesting under any one of them would misreport the rest. One long-lived entity would also
	/// accumulate every sender it ever heard from into a single unbounded trace.
	/// </remarks>
	private static List<ActivityLink>? CollectSignalLinks(IList<WorkflowMessage> newMessages)
	{
		List<ActivityLink>? links = null;
		foreach (WorkflowMessage message in newMessages)
		{
			(string? traceParent, string? traceState) = message.Event switch
			{
				EventRaisedRecord signal => (signal.TraceParent, signal.TraceState),
				EntityCallScheduledRecord call => (call.TraceParent, call.TraceState),
				_ => (null, null),
			};

			if (traceParent is null)
			{
				continue;
			}

			ActivityContext context = EngineTracing.ParseContext(traceParent, traceState);
			if (context != default)
			{
				links ??= [];
				links.Add(new ActivityLink(context));
			}
		}

		return links;
	}

	/// <summary>Applies one operation, folding its result into the running state.</summary>
	/// <remarks>
	/// A failing operation is not a failing batch. It leaves the state exactly as it found it and the fold
	/// continues with the next message — the same isolation a step gets from its own retry boundary, and the
	/// reason an entity author may throw instead of unwinding by hand. Aborting the batch instead would make one
	/// bad operation block every well-formed one queued behind it, permanently.
	/// </remarks>
	private async Task<string?> ApplyAsync(
		EntityDefinition definition,
		WorkflowWorkItem workItem,
		string entityName,
		string entityKey,
		string operationName,
		string? input,
		EntityCallScheduledRecord? call,
		string? state,
		List<WorkflowMessage> effects,
		List<WorkflowMessage> replies,
		Activity? activity)
	{
		// Effects are staged per operation and only merged once it succeeds: an operation that rolled its state
		// back must not leave behind the signals it sent on the way to failing. A REPLY is not staged this way —
		// see the failure paths below.
		List<WorkflowMessage> staged = [];
		BatchEntityOperationContext context = new(
			new WorkflowInstanceId { InstanceId = workItem.InstanceId, ExecutionId = workItem.ExecutionId },
			entityName,
			entityKey,
			operationName,
			input,
			state,
			PayloadSerializer,
			staged);

		EntityOperationResult result;
		try
		{
			result = await definition.RunOperation(context).ConfigureAwait(false);
		}
		catch (Exception exception) when (!exception.IsFatal())
		{
			// EntityBase<TState> converts a throw into a reported failure, so reaching here means a definition
			// that does not — a hand-rolled one, or a failure raised outside the operation body itself.
			EngineLog.EntityOperationThrew(Logger, workItem.InstanceId, operationName, exception);
			Metrics.RecordEntityOperation(entityName, EngineMetrics.ENTITY_OPERATION_THREW);
			activity?.AddException(exception);
			FailureDetails operationFailure = FailureDetails.FromException(exception);
			activity?.SetTag(EngineTracing.FAILURE_CATEGORY_ATTRIBUTE, operationFailure.Category.ToString());
			AddFailureReply(replies, call, exception.Message, operationFailure);
			return state;
		}

		if (result.FailureDetails is { } failure)
		{
			EngineLog.EntityOperationFailed(
				Logger,
				workItem.InstanceId,
				operationName,
				new InvalidOperationException($"{failure.ErrorType}: {failure.ErrorMessage}"));
			Metrics.RecordEntityOperation(entityName, EngineMetrics.ENTITY_OPERATION_FAILED);
			AddFailureReply(replies, call, failure.ErrorMessage ?? "The entity operation failed.", failure);
			return state;
		}

		Metrics.RecordEntityOperation(entityName, EngineMetrics.ENTITY_OPERATION_COMPLETED);
		effects.AddRange(staged);

		if (call is not null)
		{
			replies.Add(ReplyTo(call, new EntityCallCompletedRecord { EventId = -1, TaskScheduledId = call.EventId, Result = result.Result }));
		}

		return result.State;
	}

	/// <summary>Takes the critical section for a request, or defers it until the current holder leaves.</summary>
	/// <returns>The lock this entity holds after the request — the new one if it was taken, otherwise the existing one.</returns>
	/// <remarks>
	/// <strong>Re-entrant for the same holder</strong>, so a request that is redelivered — after a lease lapsed
	/// mid-chain, say — is idempotent rather than a self-deadlock.
	/// <para>
	/// The chain is what acquires the whole set: each entity locks itself and forwards to the next id in
	/// <see cref="EntityLockRequestedRecord.LockSet"/>, and the <em>last</em> one grants, because only it knows
	/// every member is held. The set is sorted by the caller and forwarded in that order, which is the entire
	/// deadlock-freedom argument: two callers with overlapping sets acquire in the same order, so neither can be
	/// holding what the other needs next.
	/// </para>
	/// </remarks>
	private EntityLockRequestedRecord? AcquireOrDefer(
		WorkflowWorkItem workItem,
		EntityLockRequestedRecord? heldLock,
		EntityLockRequestedRecord request,
		List<WorkflowMessage> outbound)
	{
		if (heldLock is not null && !string.Equals(heldLock.ReplyToInstanceId, request.ReplyToInstanceId, StringComparison.Ordinal))
		{
			Defer(outbound, workItem, DeferredCopy(request));
			return heldLock;
		}

		string? next = NextInChain(request.LockSet, workItem.InstanceId);
		if (next is null)
		{
			outbound.Add(new WorkflowMessage
			{
				Event = new EntityLockGrantedRecord { EventId = -1, TaskScheduledId = request.TaskScheduledId },
				Instance = new WorkflowInstanceId
				{
					InstanceId = request.ReplyToInstanceId,
					ExecutionId = request.ReplyToExecutionId ?? string.Empty,
				},
			});
		}
		else
		{
			outbound.Add(new WorkflowMessage
			{
				Event = ForwardedCopy(request, SetToForward(heldLock, request, workItem.InstanceId)),
				Instance = new WorkflowInstanceId { InstanceId = next },
			});
		}

		// Stored WITHOUT a delivery time: this record is about to become the entity's own durable record of the
		// section it is inside, and a leftover deferral instant there would be meaningless.
		return ForwardedCopy(request, request.LockSet);
	}

	/// <summary>Chooses the set a request travels on with: without this entity, if it already holds it for an earlier request of the same execution.</summary>
	/// <remarks>
	/// What is ahead of a later entity in the set is then only what the request itself took, which is what a rejection
	/// there releases. A lock held since another execution of the caller has nobody left to leave it, so it stays in.
	/// </remarks>
	private static IReadOnlyList<string> SetToForward(EntityLockRequestedRecord? heldLock, EntityLockRequestedRecord request, string instanceId)
		=> heldLock is not null
			&& heldLock.TaskScheduledId != request.TaskScheduledId
			&& string.Equals(heldLock.ReplyToExecutionId, request.ReplyToExecutionId, StringComparison.Ordinal)
				? [.. request.LockSet.Where(id => !string.Equals(id, instanceId, StringComparison.Ordinal))]
				: request.LockSet;

	/// <summary>Releases what a lock request had taken before this entity rejected it: every entity ahead of this one in the set it arrived with.</summary>
	/// <remarks>
	/// Each of them took the section before sending the request on, and the caller is only told that the request failed,
	/// so it gets no scope to dispose. As with any release, an entity held by somebody else ignores it.
	/// </remarks>
	private static void ReleaseTakenAhead(List<WorkflowMessage> outbound, string instanceId, EntityLockRequestedRecord request)
	{
		foreach (string ahead in request.LockSet.TakeWhile(id => !string.Equals(id, instanceId, StringComparison.Ordinal)))
		{
			outbound.Add(new WorkflowMessage
			{
				Event = new EntityLockReleasedRecord { EventId = -1, LockedBy = request.ReplyToInstanceId },
				Instance = new WorkflowInstanceId { InstanceId = ahead },
			});
		}
	}

	/// <summary>Reads the critical section a claimed entity is inside, or <see langword="null"/> if it is unlocked.</summary>
	/// <remarks>Carried in the entity's own history because there is nowhere else: the execution's input is the user's state verbatim, and custom status is written but never read back.</remarks>
	private static EntityLockRequestedRecord? HeldLockOf(WorkflowWorkItem workItem)
		=> workItem.ReplayState.Events.OfType<EntityLockRequestedRecord>().LastOrDefault();

	/// <summary>Ends the critical section if the release names its holder.</summary>
	/// <returns>The lock this entity holds after the release.</returns>
	/// <remarks>A release from anyone but the current holder is ignored rather than obeyed: a stale one, from a caller whose lock already lapsed and was reclaimed, must not free a section its successor is relying on.</remarks>
	private static EntityLockRequestedRecord? Release(EntityLockRequestedRecord? heldLock, string lockedBy)
		=> heldLock is not null && string.Equals(heldLock.ReplyToInstanceId, lockedBy, StringComparison.Ordinal) ? null : heldLock;

	/// <summary>Applies an operator's release, and records whether it ended anything.</summary>
	/// <returns>The lock this entity holds after the release.</returns>
	/// <remarks>Same identity check as an ordinary release — "force" describes where this message came from (an operator, outside the acquiring workflow's own call stack), not a bypass of the one check that stops a stale release from stealing a section its legitimate successor now holds.</remarks>
	private EntityLockRequestedRecord? ForceRelease(WorkflowWorkItem workItem, EntityLockRequestedRecord? heldLock, EntityLockForceReleasedRecord forceRelease)
	{
		EntityLockRequestedRecord? remaining = Release(heldLock, forceRelease.LockedBy);

		// Logged unconditionally: an operator whose force-release landed as a no-op (the real holder had already
		// changed) needs that visible somewhere, and this is the one place it can be recorded.
		EngineLog.EntityLockForceReleased(Logger, _name, workItem.InstanceId, forceRelease.LockedBy, heldLock is not null && remaining is null, forceRelease.Reason);
		return remaining;
	}

	/// <summary>Finds the entity that must be locked after this one, or <see langword="null"/> if this is the last.</summary>
	/// <remarks>Treats an instance absent from the set as the last link rather than throwing: the alternative is a request that can never be answered, which strands its caller.</remarks>
	private static string? NextInChain(IReadOnlyList<string> lockSet, string instanceId)
	{
		for (int index = 0; index < lockSet.Count - 1; index++)
		{
			if (string.Equals(lockSet[index], instanceId, StringComparison.Ordinal))
			{
				return lockSet[index + 1];
			}
		}

		return null;
	}

	/// <summary>Copies a signal, stamped to come back after the deferral interval.</summary>
	/// <remarks>Hand-listed rather than a <c>with</c> expression: these history records are sealed classes, not records, so a property added to one and not added here is dropped silently with no compiler warning.</remarks>
	private EventRaisedRecord DeferredCopy(EventRaisedRecord signal) => new()
	{
		EventId = signal.EventId,
		Name = signal.Name,
		Input = signal.Input,
		DeliverAt = DeferUntil(),
		TraceParent = signal.TraceParent,
		TraceState = signal.TraceState,
	};

	/// <summary>Copies a call, stamped to come back after the deferral interval.</summary>
	/// <remarks>See <see cref="DeferredCopy(EventRaisedRecord)"/> for why this is hand-listed.</remarks>
	private EntityCallScheduledRecord DeferredCopy(EntityCallScheduledRecord call) => new()
	{
		EventId = call.EventId,
		InstanceId = call.InstanceId,
		Name = call.Name,
		Input = call.Input,
		ReplyToInstanceId = call.ReplyToInstanceId,
		ReplyToExecutionId = call.ReplyToExecutionId,
		DeliverAt = DeferUntil(),
		TraceParent = call.TraceParent,
		TraceState = call.TraceState,
	};

	/// <summary>Copies a lock request, stamped to come back after the deferral interval.</summary>
	/// <remarks>See <see cref="DeferredCopy(EventRaisedRecord)"/> for why this is hand-listed.</remarks>
	private EntityLockRequestedRecord DeferredCopy(EntityLockRequestedRecord request) => new()
	{
		EventId = request.EventId,
		LockSet = request.LockSet,
		ReplyToInstanceId = request.ReplyToInstanceId,
		ReplyToExecutionId = request.ReplyToExecutionId,
		TaskScheduledId = request.TaskScheduledId,
		DeliverAt = DeferUntil(),
		TraceParent = request.TraceParent,
		TraceState = request.TraceState,
	};

	/// <summary>Copies a lock request for the next link in the chain, and for this entity's own record of the section.</summary>
	/// <remarks>
	/// The deferral instant is dropped: it described when <em>this</em> entity should look again, and means
	/// nothing to the next entity or to the durable record of a section already entered. See
	/// <see cref="DeferredCopy(EventRaisedRecord)"/> for why this is hand-listed.
	/// </remarks>
	private static EntityLockRequestedRecord ForwardedCopy(EntityLockRequestedRecord request, IReadOnlyList<string> lockSet) => new()
	{
		EventId = -1,
		LockSet = lockSet,
		ReplyToInstanceId = request.ReplyToInstanceId,
		ReplyToExecutionId = request.ReplyToExecutionId,
		TaskScheduledId = request.TaskScheduledId,
		TraceParent = request.TraceParent,
		TraceState = request.TraceState,
	};

	/// <summary>Re-sends a message this entity cannot act on yet back to itself.</summary>
	/// <remarks>
	/// The inbox is the waiting room. Deferring this way needs no durable waiter list and cannot lose the
	/// message: it is consumed and re-enqueued inside the one checkpoint transaction, so a crash between the two
	/// is not a state either can be observed in.
	/// </remarks>
	private static void Defer(List<WorkflowMessage> outbound, WorkflowWorkItem workItem, WorkflowEvent deferred)
		=> outbound.Add(new WorkflowMessage
		{
			Event = deferred,
			Instance = new WorkflowInstanceId { InstanceId = workItem.InstanceId },
		});

	/// <summary>Computes when a deferred message should come back.</summary>
	private DateTime DeferUntil() => TimeProvider.GetUtcNow().UtcDateTime + DeferredMessageRetryInterval;

	/// <summary>Queues the failure answer a caller is owed, if this operation was a call at all.</summary>
	/// <remarks>
	/// A no-op for a signal, which nobody is waiting on. For a call it is the difference between a workflow that
	/// catches an exception and one that stays <c>Running</c> forever: the caller is parked on an awaiter only a
	/// reply can resolve, and this batch's messages are consumed whether or not one is sent.
	/// </remarks>
	private static void AddFailureReply(List<WorkflowMessage> replies, EntityCallScheduledRecord? call, string reason, FailureDetails? failureDetails)
	{
		if (call is null)
		{
			return;
		}

		replies.Add(ReplyTo(call, new EntityCallFailedRecord
		{
			EventId = -1,
			TaskScheduledId = call.EventId,
			Reason = reason,
			FailureDetails = failureDetails,
		}));
	}

	/// <summary>Addresses a reply back to the execution that made the call.</summary>
	/// <remarks>
	/// <strong>The execution, not merely the instance.</strong> Task ids restart at zero in each new execution,
	/// so a reply that arrives after the caller continued as new would otherwise resolve whatever the next
	/// generation scheduled under the same id. Naming the execution lets the workflow dispatcher's stale-message
	/// rule drop it instead.
	/// </remarks>
	private static WorkflowMessage ReplyTo(EntityCallScheduledRecord call, WorkflowEvent reply) => new()
	{
		Event = reply,
		Instance = new WorkflowInstanceId
		{
			InstanceId = call.ReplyToInstanceId ?? string.Empty,
			ExecutionId = call.ReplyToExecutionId ?? string.Empty,
		},
	};

	/// <summary>Consumes a batch that cannot be applied, answering any calls in it and applying its lock releases; the entity is otherwise left as it was.</summary>
	/// <remarks>
	/// Consuming rather than abandoning is the whole point: an abandoned batch comes straight back, and comes
	/// back <em>first</em>. The signals are dropped, so the failure is bounded to the messages that caused it
	/// rather than becoming a permanent claim/abandon loop against a shared pool. The log line is the durable
	/// evidence for those; there is nowhere else to record one, since an entity with no registration has no
	/// definition to write a status on its behalf.
	/// <para>
	/// <strong>Calls are not dropped — they are failed.</strong> A caller parked on a reply needs an answer
	/// regardless of why this worker could not produce one.
	/// </para>
	/// <para>
	/// <strong>A lock request is failed too, and what it had already taken is released</strong> in the same checkpoint,
	/// by sending the entities ahead of this one the caller's release. Nothing is added to the caller's history, so
	/// an execution already under way replays as before.
	/// </para>
	/// <para>
	/// <strong>Lock releases are not dropped — they are applied.</strong> Nothing sends a release a second time, so
	/// one consumed without effect would leave the entity locked for good, deferring every other caller once it can
	/// run again. Releasing needs nothing from the definition: the holder is in the claimed history, and the state is
	/// carried over as the opaque string it is. A batch that ends the section therefore commits as any other does, as
	/// a new execution with the same state and no lock.
	/// </para>
	/// <para>
	/// Any other parked batch publishes no state, because the checkpoint is handed an empty replay state. A state built
	/// from the claimed history would carry no custom status, and writing it would erase what says that the entity
	/// exists and who holds its lock, leaving an entity that has state open to empty-entity cleanup.
	/// </para>
	/// </remarks>
	private async Task ParkAsync(WorkflowWorkItem workItem, string? entityName, string reason)
	{
		// Every CALL in the parked batch is still answered. The caller is parked on an awaiter nothing else can
		// resolve, and parking consumes the batch's messages either way — so staying silent here would not fail
		// the call, it would leave the calling workflow Running for the rest of the deployment's life.
		List<WorkflowMessage> replies = [];
		EntityLockRequestedRecord? heldBefore = HeldLockOf(workItem);
		EntityLockRequestedRecord? heldLock = heldBefore;
		foreach (WorkflowMessage message in workItem.NewMessages)
		{
			FailureDetails details = new("System.InvalidOperationException", reason);
			switch (message.Event)
			{
				case EntityCallScheduledRecord call:
					AddFailureReply(replies, call, reason, details);
					break;

				// A lock request parks its caller exactly as a call does, so it is owed an answer for exactly the
				// same reason. The failure travels as a call failure because that is the shape the caller's
				// awaiter already resolves against — a dedicated "lock denied" record would add a wire type whose
				// only job is to reach the same handler.
				case EntityLockRequestedRecord request:
					ReleaseTakenAhead(replies, workItem.InstanceId, request);
					replies.Add(new WorkflowMessage
					{
						Event = new EntityCallFailedRecord
						{
							EventId = -1,
							TaskScheduledId = request.TaskScheduledId,
							Reason = reason,
							FailureDetails = details,
						},
						Instance = new WorkflowInstanceId
						{
							InstanceId = request.ReplyToInstanceId,
							ExecutionId = request.ReplyToExecutionId ?? string.Empty,
						},
					});
					break;

				case EntityLockReleasedRecord release:
					heldLock = Release(heldLock, release.LockedBy);
					break;

				case EntityLockForceReleasedRecord forceRelease:
					heldLock = ForceRelease(workItem, heldLock, forceRelease);
					break;

				default:
					break;
			}
		}

		// A lock is only ever taken by a batch whose entity name parsed, so one parked without a name holds none.
		if (entityName is not null && heldBefore is not null && heldLock is null)
		{
			await CommitAsync(workItem, entityName, workItem.ReplayState.ExecutionStartedEvent?.Input, replies, heldLock: null).ConfigureAwait(false);
			return;
		}

		await _checkpoint(new WorkflowCheckpointRequest
		{
			WorkItem = workItem,

			// Not the claimed history: see the remarks.
			ReplayState = new WorkflowReplayState(),
			StepMessages = [],
			TimerMessages = [],
			WorkflowMessages = replies,
			NewExecution = null,
		}).ConfigureAwait(false);
	}

	/// <summary>Commits the batch as a new execution carrying the entity's state forward.</summary>
	/// <remarks>
	/// The rotation is not an optimization — it is how an entity's state persists at all. An execution's input is
	/// immutable once it is set (the checkpoint upsert fills <c>INPUT</c> only while it is still <c>NULL</c> and
	/// never overwrites it, because what an execution started with cannot change), so the only way to write a new
	/// state is to start a new execution with it.
	/// </remarks>
	private async Task CommitAsync(WorkflowWorkItem workItem, string entityName, string? state, List<WorkflowMessage> effects, EntityLockRequestedRecord? heldLock)
	{
		string newExecutionId = Guid.NewGuid().ToString("N");
		WorkflowReplayState seedState = new();
		seedState.AddEvent(new ExecutionStartedRecord
		{
			EventId = -1,
			Input = state,
			Name = entityName,
			Version = workItem.ReplayState.ExecutionStartedEvent?.Version ?? string.Empty,
			Instance = new WorkflowInstanceId { InstanceId = workItem.InstanceId, ExecutionId = newExecutionId },
		});

		// The lock rides into the next generation's seed, which is what makes it survive the rotation every
		// batch performs. Omitted when the section was released, so "unlocked" is the absence of the record
		// rather than a record saying so — the same rule the status tokens follow.
		if (heldLock is not null)
		{
			seedState.AddEvent(heldLock);
		}

		await _checkpoint(new WorkflowCheckpointRequest
		{
			WorkItem = workItem,
			ReplayState = workItem.ReplayState,
			StepMessages = [],
			TimerMessages = [],
			WorkflowMessages = effects,
			NewExecution = new WorkflowNewExecution
			{
				NewExecutionId = newExecutionId,
				SeedState = seedState,
				Reason = WorkflowNewExecutionReason.ContinueAsNew,
			},

			// Backlog is not tracked here: with the claim bounded, whatever is still queued lives in the store's
			// own inbox rather than in anything this dispatcher holds, and reporting a number it would have to
			// guess at is worse than reporting none.
			//
			// The lock holder IS published, and is the half of this contract the store already reads: the
			// orphaned-lock predicate in FN_LIST_ENTITIES_FOR_CLEANUP is how an operator finds sections whose
			// holder died without releasing.
			CustomStatus = BuildCustomStatus(state, heldLock?.ReplyToInstanceId, backlog: 0),
		}).ConfigureAwait(false);
	}
}
