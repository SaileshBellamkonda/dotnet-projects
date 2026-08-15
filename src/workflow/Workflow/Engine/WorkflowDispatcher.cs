// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Fetches workflow work items, replays them against their <see cref="WorkflowDefinition"/>, translates the
/// resulting actions into outbound messages and history, and checkpoints the result.
/// </summary>
/// <remarks>
/// A thin façade over <see cref="WorkItemPump{T}"/>. It
/// covers the single-batch dispatch path: reconciliation, action→message translation, rewind, and a
/// bounded continue-as-new loop. Extended sessions are deliberately not implemented —
/// every work item here gets exactly one dispatch pass through one lock hold, which is also exactly how this
/// dispatcher would behave with extended sessions if a provider never opted into a multi-batch session
/// (today's Postgres provider never sets one), so this is a real, useful subset rather than a stub.
/// </remarks>
public sealed class WorkflowDispatcher : IDisposable
{
	private const int DEFAULT_MAX_CONCURRENT_WORK_ITEMS = 20;
	private const int DEFAULT_MAX_CONTINUE_AS_NEW_CHAIN_LENGTH = 100;
	private const int DEFAULT_MAX_DELIVERY_ATTEMPTS = 10;

	private readonly string _name;
	private readonly Func<TimeSpan, CancellationToken, Task<WorkflowWorkItem?>> _fetch;
	private readonly Func<WorkflowCheckpointRequest, Task> _checkpoint;
	private readonly RegisteredInstanceCatalog<WorkflowDefinition> _catalog;
	private readonly DispatchPipeline _pipeline = new();
	private WorkItemPump<WorkflowWorkItem>? _pump;
	private bool _disposed;

	/// <summary>Initializes a new instance of the <see cref="WorkflowDispatcher"/> class.</summary>
	/// <param name="name">A name identifying this dispatcher for logging and diagnostics.</param>
	/// <param name="fetch">Fetches the next workflow work item, waiting up to the given timeout; returns <see langword="null"/> if none is available.</param>
	/// <param name="checkpoint">Atomically persists one dispatched batch's result — see <see cref="WorkflowCheckpointRequest"/>.</param>
	/// <param name="catalog">Resolves a <see cref="WorkflowDefinition"/> by the registered name/version an instance was started with.</param>
	/// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/>, empty, or white space.</exception>
	/// <exception cref="ArgumentNullException"><paramref name="fetch"/>, <paramref name="checkpoint"/>, or <paramref name="catalog"/> is <see langword="null"/>.</exception>
	public WorkflowDispatcher(
		string name,
		Func<TimeSpan, CancellationToken, Task<WorkflowWorkItem?>> fetch,
		Func<WorkflowCheckpointRequest, Task> checkpoint,
		RegisteredInstanceCatalog<WorkflowDefinition> catalog)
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

	/// <summary>Adds a middleware component wrapping every workflow-body execution.</summary>
	/// <param name="middleware">The middleware; its second parameter continues to the next component, ending in the engine's own replay of the workflow body.</param>
	/// <remarks>
	/// The first component added is the <em>outermost</em>: it runs first on the way in and last on the way out,
	/// with each later component nested inside it. Registration order is therefore also execution order.
	/// <para>
	/// Runs once per generation, so a chained continue-as-new invokes it once per generation rather than once for
	/// the whole batch. The shared context carries the work item, the generation's replay state and its
	/// definition instance; after the terminal stage it also carries the actions the body produced.
	/// </para>
	/// <para>
	/// A rewind that has to tell which failures the workflow handled runs it too, once for each replay of the history
	/// it needs. Nothing the body asks for in such a replay is acted on, and a component that does not call through
	/// keeps the rewind from telling.
	/// </para>
	/// </remarks>
	public void Use(Func<DispatchContext, Func<Task>, Task> middleware)
	{
		ArgumentNullException.ThrowIfNull(middleware);
		_pipeline.Use(middleware);
	}

	/// <summary>Gets the maximum number of workflow work items processed concurrently.</summary>
	public int MaxConcurrentWorkItems { get; init; } = DEFAULT_MAX_CONCURRENT_WORK_ITEMS;

	/// <summary>Gets the number of independent fetch/dispatch loops this dispatcher runs.</summary>
	public int DispatcherCount { get; init; } = 1;

	/// <summary>
	/// Gets the maximum number of continue-as-new transitions this dispatcher will execute for one dispatched
	/// batch before failing the workflow instead of continuing to loop.
	/// </summary>
	/// <remarks>
	/// Without a cap, a pure continue-as-new-with-no-await workflow would spin
	/// its loop indefinitely within one call, holding its work item's lease alive the whole time and
	/// never returning to the pump. Once this many transitions have already succeeded, the generation that
	/// requests one more is checkpointed as <see cref="WorkflowStatus.Failed"/> instead of transitioning again —
	/// that generation still exists as a real, newly-started execution (its seed history simply ends in the
	/// failure rather than a further continuation), never silently discarded, so a checkpoint's
	/// <see cref="WorkflowCheckpointRequest.NewExecution"/> can still be non-<see langword="null"/> even when this
	/// bound is what ended the chain.
	/// </remarks>
	public int MaxContinueAsNewChainLength { get; init; } = DEFAULT_MAX_CONTINUE_AS_NEW_CHAIN_LENGTH;

	/// <summary>Gets the maximum number of times a work item may be claimed before it is failed outright instead of being retried again. Defaults to ten; zero disables poisoning entirely.</summary>
	/// <remarks>
	/// Read from <see cref="WorkflowWorkItem.DequeueCount"/> — a consecutive-failure streak, not a lifetime total —
	/// so a batch that eventually checkpoints successfully resets it, and only a genuine, uninterrupted run of
	/// failures ever reaches this ceiling. See <see cref="PoisonAsync"/>.
	/// </remarks>
	public int MaxDeliveryAttempts { get; init; } = DEFAULT_MAX_DELIVERY_ATTEMPTS;

	/// <summary>Gets the hook invoked to hand a fetched work item back without processing it — a graceful-shutdown race, or an abandoned work item after processing.</summary>
	public Func<WorkflowWorkItem, Task>? ReleaseWorkItem { get; init; }

	/// <summary>Gets the hook invoked when a work item's processing fails, before <see cref="ReleaseWorkItem"/>.</summary>
	public Func<WorkflowWorkItem, Task>? AbandonWorkItem { get; init; }

	/// <summary>
	/// Gets the hook invoked periodically to extend a work item's lease while it is being processed, or
	/// <see langword="null"/> if this dispatcher's provider has no lease to renew.
	/// </summary>
	/// <remarks>
	/// Started once per dispatched batch (spanning every generation of a chained continue-as-new, not restarted
	/// per generation) and only when <see cref="WorkflowWorkItem.LockedUntilUtc"/> is finite — a provider without
	/// lease semantics signals that by leaving it at <see cref="DateTime.MaxValue"/>.
	/// The hook itself is optional, since not every provider this repo ships models a lease at all.
	/// </remarks>
	public Func<WorkflowWorkItem, CancellationToken, Task>? RenewWorkItem { get; init; }

	/// <summary>Gets the minimum delay between successive lock-renewal attempts. Defaults to 5 seconds.</summary>
	public TimeSpan MinRenewalInterval { get; init; } = TimeSpan.FromSeconds(5);

	/// <summary>Gets the maximum delay between successive lock-renewal attempts. Defaults to 30 seconds.</summary>
	public TimeSpan MaxRenewalInterval { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets how far ahead of a work item's lock expiry a renewal is attempted. Defaults to 30 seconds.</summary>
	public TimeSpan RenewalSafetyMargin { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets the function computing how many seconds to back off after a fetch failure. Defaults to always returning zero.</summary>
	public Func<Exception, int> GetFetchBackoffSeconds { get; init; } = static _ => 0;

	/// <summary>Gets the function computing how many seconds to back off after a processing failure. Defaults to always returning zero.</summary>
	public Func<Exception, int> GetProcessBackoffSeconds { get; init; } = static _ => 0;

	/// <summary>Gets the longest a single dispatch loop's own backoff delay is allowed to grow to. Defaults to one minute.</summary>
	public TimeSpan MaxBackoff { get; init; } = TimeSpan.FromMinutes(1);

	/// <summary>Gets the timeout passed to the fetch delegate on every call.</summary>
	public TimeSpan FetchTimeout { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets the maximum time a graceful <see cref="StopAsync"/> waits for in-flight work to finish.</summary>
	public TimeSpan GracefulStopTimeout { get; init; } = TimeSpan.FromSeconds(30);

	/// <summary>
	/// Gets the factory used to create a DI scope for each dispatched batch's <see cref="WorkflowDefinition"/>
	/// resolution and execution, or <see langword="null"/> to resolve without a scope.
	/// </summary>
	/// <remarks>
	/// One scope spans a whole dispatched batch, including every generation of a chained continue-as-new — not
	/// one scope per generation — since a chained batch is conceptually one unit of work (native
	/// DI scoping).
	/// </remarks>
	public IServiceScopeFactory? ServiceScopeFactory { get; init; }

	/// <summary>Gets the serializer used for step/sub-workflow/event payloads. Defaults to <see cref="JsonPayloadSerializer.Default"/>.</summary>
	public IPayloadSerializer PayloadSerializer { get; init; } = JsonPayloadSerializer.Default;

	/// <summary>Gets whether external events raised while a continue-as-new is pending should be carried over into the next execution generation. Defaults to <see langword="true"/>.</summary>
	public bool CarryOverExternalEvents { get; init; } = true;

	/// <summary>Gets whether the checkpoint delegate can keep the approvals a turn opens. Defaults to <see langword="true"/>.</summary>
	/// <remarks>
	/// A worker sets it from its store: <see langword="false"/> when the store does not implement
	/// <see cref="IWorkflowApprovalStore"/>. A turn that would then open an approval fails the workflow instead, and sends
	/// nothing else that turn decided: otherwise the workflow would wait for a decision nobody could make, its timeout
	/// included. The failure is not retriable, and a rewind asks again.
	/// </remarks>
	public bool SupportsApprovals { get; init; } = true;

	/// <summary>Gets the time provider driving every marker timestamp and backoff delay. Defaults to <see cref="System.TimeProvider.System"/>.</summary>
	public TimeProvider TimeProvider { get; init; } = TimeProvider.System;

	/// <summary>Gets the logger this dispatcher reports failures to. Defaults to a no-op logger.</summary>
	public ILogger Logger { get; init; } = NullLogger.Instance;

	/// <summary>Gets what keeps the entries a workflow logs, or <see langword="null"/> to keep none.</summary>
	internal WorkflowLogWriter? LogWriter { get; init; }

	/// <summary>Gets the meter this dispatcher and its pump publish metrics to. Defaults to the shared core meter.</summary>
	public Meter Meter { get; init; } = WorkflowEngineMeter.Instance;

	/// <summary>Gets the source this dispatcher's per-generation spans are started from. Defaults to the engine's shared source.</summary>
	public ActivitySource ActivitySource { get; init; } = EngineTracing.Source;

	/// <summary>Gets the instrument set for <see cref="Meter"/>, materialized on first use.</summary>
	/// <remarks><see cref="Meter"/> is <see langword="init"/>-only and therefore set after the constructor runs, so this must never be built eagerly — the same constraint that makes <see cref="BuildPump"/> and <see cref="BuildRenewalLoop"/> lazy.</remarks>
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
	/// <param name="forced"><see langword="true"/> to return immediately without waiting for in-flight work items to finish processing; <see langword="false"/> to wait up to <see cref="GracefulStopTimeout"/>.</param>
	/// <param name="cancellationToken">A token to observe while acquiring the internal stop lock and while waiting for a graceful drain.</param>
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
		// LeaseLostException, not because it looks like a cancellation.
		using CancellationTokenSource leaseLostSource = new();
		using CancellationTokenSource combined = CancellationTokenSource.CreateLinkedTokenSource(abortToken, leaseLostSource.Token);

		LockRenewalLoop renewalLoop = BuildRenewalLoop();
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
			throw new LeaseLostException($"The lease for workflow instance '{workItem.InstanceId}' was lost while it was being processed.", exception);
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
					EngineLog.WorkflowRenewalStopFailed(Logger, _name, workItem.InstanceId, exception);
				}
			}
		}
	}

	private LockRenewalLoop BuildRenewalLoop() => new(_name, TimeProvider, Logger)
	{
		MinInterval = MinRenewalInterval,
		MaxInterval = MaxRenewalInterval,
		SafetyMargin = RenewalSafetyMargin,
		Metrics = Metrics,
	};

	/// <summary>Computes the delay before the next lock-renewal attempt, clamped to <c>[MinRenewalInterval, MaxRenewalInterval]</c>.</summary>
	/// <remarks>
	/// Thin forwarder onto the shared <see cref="LockRenewalLoop"/> (extracted so
	/// <c>StepDispatcher</c> can reuse the identical algorithm) — kept as a member here, rather than
	/// requiring callers to know about the shared helper, so it can still be proven as a pure function directly
	/// against this dispatcher's own configured properties, exactly as before the extraction.
	/// </remarks>
	internal TimeSpan ComputeRenewalDelay(DateTime lockedUntilUtc) => BuildRenewalLoop().ComputeDelay(lockedUntilUtc);

	private async Task ProcessBatchAsync(WorkflowWorkItem workItem, IServiceProvider? serviceProvider, CancellationToken cancellationToken)
	{
		long batchStartedAt = TimeProvider.GetTimestamp();
		WorkflowReplayState originalReplayState = workItem.ReplayState;

		// Computed against the PRE-batch status, before this batch's messages are folded in by Reconcile.
		// A rewind runs no turn of the workflow, so this must be decided before the normal replay path below ever
		// runs. It does replay the body, acting on nothing it asks for, where that is what tells a handled failure
		// apart.
		ExecutionRewoundRecord? rewindMessage = workItem.NewMessages.Select(m => m.Event).OfType<ExecutionRewoundRecord>().LastOrDefault();

		// A run again from a task is decided here too. It needs a finished execution; on a failed one, a rewind claimed
		// with it is applied instead.
		ExecutionRerunRecord? rerunMessage = workItem.NewMessages.Select(m => m.Event).OfType<ExecutionRerunRecord>().LastOrDefault();
		bool isRerunning = rerunMessage is not null && CanRunAgain(originalReplayState, rewindMessage is not null);

		bool isRewinding = !isRerunning
			&& rewindMessage is not null
			&& originalReplayState.ExecutionStartedEvent is not null
			&& originalReplayState.Status != WorkflowStatus.Running;

		// Read before reconciliation too. Failed is the only status a rewind revives.
		bool revivesFailed = isRewinding && originalReplayState.Status == WorkflowStatus.Failed;

		originalReplayState.AddEvent(new TurnStartedRecord { EventId = -1, Timestamp = TimeProvider.GetUtcNow().UtcDateTime });

		if (!Reconcile(originalReplayState, workItem.NewMessages, revivesFailed, isRerunning))
		{
			Metrics.RecordTurn(MetricName(originalReplayState), EngineMetrics.TURN_DISCARDED, TimeProvider.GetElapsedTime(batchStartedAt));
			EngineLog.WorkflowBatchDiscarded(Logger, _name);
			cancellationToken.ThrowIfCancellationRequested();
			await CheckpointAsync(BuildCheckpointRequest(workItem, originalReplayState, [], [], [], newExecution: null)).ConfigureAwait(false);
			return;
		}

		if (isRerunning)
		{
			await RerunAsync(workItem, originalReplayState, rerunMessage!, serviceProvider, batchStartedAt, cancellationToken).ConfigureAwait(false);
			return;
		}

		if (rerunMessage is not null)
		{
			EngineLog.WorkflowRerunRefused(Logger, _name, MetricName(originalReplayState), workItem.InstanceId, rerunMessage.FromSequenceNumber, WorkflowRerunRefusal.NotFinished, "The execution was not finished when the request arrived, or a rewind claimed with it was applied instead.");
		}

		// A terminate claimed with the rewind of a suspended instance wins, and the batch runs as an ordinary turn: a
		// rewound execution stays suspended, where the terminate would wait for a resume. One aimed at a failed
		// instance never gets this far (DR-7).
		if (isRewinding && !originalReplayState.NewEvents.Any(static recorded => recorded is ExecutionTerminatedRecord))
		{
			// The rewind's own context becomes the new execution's root, and the span covering this batch hangs off
			// it too: an operator who asked for a rewind should see everything it caused under the request they made.
			using Activity? rewindActivity = EngineTracing.StartRooted(
				ActivitySource,
				EngineTracing.SpanName(EngineTracing.WORKFLOW_SPAN, MetricName(originalReplayState)),
				ActivityKind.Server,
				EngineTracing.ParseContext(rewindMessage!.TraceParent, rewindMessage.TraceState));

			rewindActivity?.SetTag(EngineMetrics.WORKFLOW_NAME_TAG, MetricName(originalReplayState));
			rewindActivity?.SetTag(EngineTracing.INSTANCE_ID_ATTRIBUTE, workItem.InstanceId);
			rewindActivity?.SetTag(EngineMetrics.OUTCOME_TAG, EngineMetrics.TURN_REWOUND);

			List<WorkflowMessage> rewindTimerMessages = [];
			List<WorkflowMessage> rewindMessages = [];
			ApprovalChanges rewindApprovals = new();
			HashSet<int> runAgain = await FindFailuresToRunAgainAsync(workItem, originalReplayState, serviceProvider, cancellationToken).ConfigureAwait(false);
			WorkflowNewExecution rewindExecution = TranslateRewind(originalReplayState, rewindMessage, runAgain, revivesFailed, rewindTimerMessages, rewindMessages, rewindApprovals);
			string rewoundMetricName = MetricName(originalReplayState);
			Metrics.RecordTurn(rewoundMetricName, EngineMetrics.TURN_REWOUND, TimeProvider.GetElapsedTime(batchStartedAt));
			EngineLog.WorkflowRewound(Logger, _name, rewoundMetricName);
			cancellationToken.ThrowIfCancellationRequested();
			await CheckpointAsync(BuildCheckpointRequest(workItem, originalReplayState, [], rewindTimerMessages, rewindMessages, rewindExecution, approvals: rewindApprovals)).ConfigureAwait(false);
			return;
		}

		// A high DequeueCount here (every previous claim of this batch failed before ever reaching a checkpoint) is
		// deliberately NOT poisoned before the body ever runs: there is no exception object at this point to
		// classify by, so a crash loop caused by a genuinely transient store outage could not be told apart from
		// one caused by a real code/data problem — poisoning unconditionally would permanently fail a workflow a
		// recovered store would have let succeed. Instead this attempt runs for real; if it fails, the catch below
		// classifies the actual exception via ShouldPoisonAfterFailure, which already excludes exactly that class
		// of failure. The cost is one avoidable-but-harmless extra attempt in a genuine, structural crash loop.

		List<WorkflowMessage> stepMessages = [];
		List<WorkflowMessage> timerMessages = [];
		List<WorkflowMessage> workflowMessages = [];
		ApprovalChanges approvals = new();
		WorkflowNewExecution? newExecution = null;

		// Captured per generation and overwritten, so a chained continue-as-new publishes what the FINAL
		// generation reported — the earlier ones describe progress that has already been superseded.
		string? customStatus = null;
		IReadOnlyList<string>? pendingEvents = null;
		WorkflowReplayState currentReplayState = originalReplayState;
		int chainLength = 0;
		bool continuedAsNew;

		// What the turns log is held back until the batch is checkpointed, so a turn that runs again logs nothing twice.
		WorkflowTurnLogBuffer? turnLogs = BuildTurnLogs();

		try
		{
			do
			{
				continuedAsNew = false;

				// Checked once per generation, including the first: a lease already lost (or an abort already
				// requested) before this generation's body ever runs must stop the chain here rather than run a
				// turn whose checkpoint could race whoever now legitimately owns the claim.
				cancellationToken.ThrowIfCancellationRequested();

				// Reset per generation. Hoisting a single value out of this loop and never resetting it would let a
				// generation that produced no completion action inherit the previous generation's `continued_as_new`
				// and report it for a turn that is actually still running.
				long generationStartedAt = TimeProvider.GetTimestamp();
				string turnOutcome = EngineMetrics.TURN_RUNNING;
				FailureDetails? turnFailureDetails = null;

				WorkflowDefinition definition = ResolveDefinition(currentReplayState, serviceProvider);

				// Read from THIS generation's state, and only after resolution: a new instance carries its
				// ExecutionStarted event in the batch's messages rather than in its replay state, so reading before
				// Reconcile has folded them in would report every first turn as unresolved. Later generations have
				// their own seed state, and a continue-as-new may have changed the version.
				string metricName = MetricName(currentReplayState);
				EngineLog.WorkflowTurnStarted(Logger, _name, metricName);

				// Server: the worker side of a start request made elsewhere. Parented from what was persisted at start,
				// with a link for every external event this batch delivered — the raising turn does not wait for this
				// one, so those are links, not parents. Scoped to the loop body, so a chained continue-as-new closes
				// each generation's span before opening the next.
				ExecutionStartedRecord? startedEvent = currentReplayState.ExecutionStartedEvent;
				using Activity? activity = EngineTracing.StartRooted(
				ActivitySource,
				EngineTracing.SpanName(EngineTracing.WORKFLOW_SPAN, metricName),
				ActivityKind.Server,
				EngineTracing.ParseContext(startedEvent?.TraceParent, startedEvent?.TraceState),
				CollectEventLinks(currentReplayState, workItem.NewMessages));

				activity?.SetTag(EngineMetrics.WORKFLOW_NAME_TAG, metricName);
				activity?.SetTag(EngineTracing.INSTANCE_ID_ATTRIBUTE, currentReplayState.Instance?.InstanceId);
				activity?.SetTag(EngineTracing.EXECUTION_ID_ATTRIBUTE, currentReplayState.Instance?.ExecutionId);

				// Every record this generation emits is stamped with THIS span's context, threaded down explicitly.
				// The translate methods are static and this dispatcher runs up to MaxConcurrentWorkItems batches at
				// once, so a "current turn context" field would be a data race — and reading Activity.Current inside a
				// translate method would work only for as long as translation stays synchronous.
				(string? turnTraceParent, string? turnTraceState) = EngineTracing.Capture(activity);

				WorkflowReplayState generationState = currentReplayState;
				(IReadOnlyList<WorkflowAction> actions, pendingEvents, IReadOnlyList<GlobalStepResult> globalResults) = await RunBodyAsync(workItem, generationState, definition, serviceProvider, logSink: turnLogs?.SinkFor(isNewExecution: chainLength > 0)).ConfigureAwait(false);

				// Decided before anything is translated, so the turn fails as a whole.
				if (!SupportsApprovals && FindApprovalToOpen(actions) is { } unsupported)
				{
					EngineLog.WorkflowApprovalUnsupported(Logger, _name, metricName, workItem.InstanceId);
					actions = [FailForUnsupportedApproval(metricName, unsupported)];
				}

				customStatus = ReadCustomStatus(definition, metricName);

				foreach (WorkflowAction action in actions)
				{
					switch (action)
					{
						case CompleteWorkflowAction { Status: WorkflowStatus.ContinuedAsNew } complete:
							chainLength++;
							if (chainLength > MaxContinueAsNewChainLength)
							{
								// The action says ContinuedAsNew but the checkpoint says Failed — deriving the outcome
								// from complete.Status here would report a real runaway-chain failure as a routine
								// continue-as-new, which is precisely the case an operator needs to see.
								turnOutcome = EngineMetrics.TURN_FAILED;
								turnFailureDetails = TranslateRunawayChainFailure(currentReplayState, complete, workflowMessages);
							}
							else
							{
								turnOutcome = EngineMetrics.TURN_CONTINUED_AS_NEW;
								currentReplayState = TranslateContinueAsNew(currentReplayState, complete, turnTraceParent, turnTraceState, out string newExecutionId);
								newExecution = new WorkflowNewExecution { NewExecutionId = newExecutionId, SeedState = currentReplayState, Reason = WorkflowNewExecutionReason.ContinueAsNew };
								continuedAsNew = true;
							}

							break;

						case CompleteWorkflowAction complete:
							turnOutcome = EngineMetrics.TurnOutcomeFor(complete.Status);
							turnFailureDetails = TranslateFinalCompletion(currentReplayState, complete, workflowMessages);
							break;

						default:
							TranslatePendingWork(currentReplayState, action, stepMessages, timerMessages, workflowMessages, approvals, turnTraceParent, turnTraceState);
							break;
					}
				}

				// After every action rather than inside the completion's case: a termination or a deadline can be
				// followed by an approval asked for later in the same batch, which must not outlive the execution either.
				// generationState, since a continue-as-new has already moved currentReplayState on to the next one.
				if (actions.Any(static action => action is CompleteWorkflowAction))
				{
					CloseApprovals(generationState, approvals);
				}

				// After the translation, so that a turn that is poisoned instead records none.
				RecordGlobalResults(generationState, globalResults, metricName);

				activity?.SetTag(EngineMetrics.OUTCOME_TAG, turnOutcome);
				if (string.Equals(turnOutcome, EngineMetrics.TURN_FAILED, StringComparison.Ordinal))
				{
					activity?.SetStatus(ActivityStatusCode.Error, turnOutcome);
					EngineLog.WorkflowTurnFailed(Logger, _name, metricName);

					// Only a FailureDetails DTO is ever available here, never a live Exception — hand-built to match
					// the exact shape Activity.AddException itself produces (event name and exception.* tag names),
					// since that method only accepts a live Exception and none is ever reconstructed from history.
					if (turnFailureDetails is not null)
					{
						activity?.AddEvent(new ActivityEvent(
							"exception",
							tags: new ActivityTagsCollection
							{
								["exception.type"] = turnFailureDetails.ErrorType,
								["exception.message"] = turnFailureDetails.ErrorMessage,
								["exception.stacktrace"] = turnFailureDetails.StackTrace,
							}));
						activity?.SetTag(EngineTracing.FAILURE_CATEGORY_ATTRIBUTE, turnFailureDetails.Category.ToString());
					}
				}

				// Once per generation, matching user middleware: a chained continue-as-new runs genuinely new
				// generations, and a metric that saw only the first would under-report the rest.
				Metrics.RecordTurn(metricName, turnOutcome, TimeProvider.GetElapsedTime(generationStartedAt));
				EngineLog.WorkflowTurnCompleted(Logger, _name, metricName, turnOutcome);
			}
			while (continuedAsNew);
		}
		catch (Exception exception) when (!exception.IsFatal() && exception is not OperationCanceledException && ShouldPoisonAfterFailure(exception, workItem.DequeueCount))
		{
			await PoisonAsync(workItem, originalReplayState, exception).ConfigureAwait(false);
			return;
		}

		// A lease lost (or abort requested) during the final generation's own execution, after the loop's own
		// per-generation check already passed, must still stop this checkpoint from racing whoever now owns it.
		cancellationToken.ThrowIfCancellationRequested();
		await CheckpointAsync(BuildCheckpointRequest(workItem, originalReplayState, stepMessages, timerMessages, workflowMessages, newExecution, customStatus, approvals, pendingEvents)).ConfigureAwait(false);
		turnLogs?.Flush(LogWriter!, workItem.InstanceId, originalReplayState.Instance?.ExecutionId ?? workItem.ExecutionId, newExecution?.NewExecutionId);
	}

	/// <summary>Builds the buffer one batch's workflow logs wait in, or <see langword="null"/> when none is kept.</summary>
	private WorkflowTurnLogBuffer? BuildTurnLogs()
		=> LogWriter is { } writer ? new WorkflowTurnLogBuffer(writer.MaxEntriesPerExecution) : null;

	/// <summary>Runs the workflow body over a replay state, inside the middleware pipeline, and returns what it decided.</summary>
	/// <returns>The actions the body asked for, and the events it is left waiting for, or <see langword="null"/> if it never ran.</returns>
	/// <remarks>
	/// User middleware wraps the workflow body itself, and runs once per generation rather than once per dispatched
	/// batch: a chained continue-as-new executes a genuinely new generation, with its own definition instance and replay
	/// state, and middleware that logged or timed only the first would silently under-report the rest. The engine's own
	/// work stays in the terminal stage.
	/// <para>
	/// Nothing is published from here: the caller decides what of the result a checkpoint carries, so that a replay made
	/// only to analyze a history publishes none of it. The same holds for what the body logs: it is captured only when
	/// <paramref name="logSink"/> is given, which a replay for analysis never is, and never while the body replays what it
	/// already did.
	/// </para>
	/// </remarks>
	private async Task<(IReadOnlyList<WorkflowAction> Actions, IReadOnlyList<string>? PendingEvents, IReadOnlyList<GlobalStepResult> GlobalResults)> RunBodyAsync(WorkflowWorkItem workItem, WorkflowReplayState state, WorkflowDefinition definition, IServiceProvider? serviceProvider, ReplayTrace? trace = null, Action<WorkflowLogEntry>? logSink = null)
	{
		DispatchContext dispatchContext = new();
		dispatchContext.SetProperty(workItem);
		dispatchContext.SetProperty(state);
		dispatchContext.SetProperty(definition);
		if (serviceProvider is not null)
		{
			// The explicit type argument matters: DispatchContext keys properties by typeof(T).FullName, so letting it
			// infer the concrete DI container type would store this under the wrong key -- middleware reads it back as
			// IServiceProvider (see IWorkflowWorkerBuilder's remarks on DispatchContext).
			dispatchContext.SetProperty<IServiceProvider>(serviceProvider);
		}

		IReadOnlyList<string>? pendingEvents = null;
		IReadOnlyList<GlobalStepResult> globalResults = [];
		await _pipeline.RunAsync(dispatchContext, ctx =>
		{
			WorkflowReplayExecutor executor = new(state, definition, PayloadSerializer, CarryOverExternalEvents) { Trace = trace };

			// Around the body alone: middleware also runs on every replay, and could not tell a new line from an old one.
			using (OpenCapture(logSink, executor))
			{
				ctx.SetProperty<IReadOnlyList<WorkflowAction>>(executor.Execute());
			}

			pendingEvents = executor.PendingEventNames;
			globalResults = executor.NewGlobalResults;
			return Task.CompletedTask;
		}).ConfigureAwait(false);

		// Null only when a middleware component short-circuited without calling through, which means the workflow body
		// never ran: emit no actions rather than inventing a completion for a turn that did not happen. What the body
		// waits for is then unknown too.
		return (dispatchContext.GetProperty<IReadOnlyList<WorkflowAction>>() ?? [], pendingEvents, globalResults);
	}

	/// <summary>Keeps the global step results a turn computed on its own turn record, and counts them.</summary>
	/// <remarks>
	/// The record is the one this turn added, also for a result computed while replaying an earlier turn: that turn's
	/// record is stored already. A replay run only to examine a history stores nothing.
	/// </remarks>
	private void RecordGlobalResults(WorkflowReplayState state, IReadOnlyList<GlobalStepResult> results, string metricName)
	{
		if (results.Count == 0)
		{
			return;
		}

		state.NewEvents.OfType<TurnStartedRecord>().Last().GlobalResults = [.. results];
		foreach (GlobalStepResult result in results)
		{
			Metrics.RecordGlobalStep(metricName, result.Step);
		}
	}

	/// <summary>Keeps what the body logs while it runs something for the first time.</summary>
	/// <returns>The open capture, or <see langword="null"/> when nothing is kept.</returns>
	private WorkflowLogScope? OpenCapture(Action<WorkflowLogEntry>? sink, WorkflowReplayExecutor executor)
		=> sink is not null && LogWriter is { } writer
			? WorkflowLogScope.Open(sink, writer.MaxEntryBytes, TimeProvider, isReplaying: () => executor.IsReplaying)
			: null;

	/// <summary>Reads the status the workflow publishes, after its body has run, so that it reflects this turn's progress.</summary>
	/// <remarks>
	/// A throwing override is a workflow-author bug in an optional, non-deterministic hook -- not in history and never
	/// replayed -- so it must not fail the whole turn: publish no status and keep checkpointing.
	/// </remarks>
	private string? ReadCustomStatus(WorkflowDefinition definition, string metricName)
	{
		try
		{
			return definition.GetStatus();
		}
		catch (Exception exception) when (!exception.IsFatal())
		{
			EngineLog.WorkflowCustomStatusHookThrew(Logger, _name, metricName, exception);
			return null;
		}
	}

	/// <summary>Records one action that does not end the execution, and queues what it sends.</summary>
	private static void TranslatePendingWork(
		WorkflowReplayState state,
		WorkflowAction action,
		List<WorkflowMessage> stepMessages,
		List<WorkflowMessage> timerMessages,
		List<WorkflowMessage> workflowMessages,
		ApprovalChanges approvals,
		string? traceParent,
		string? traceState)
	{
		switch (action)
		{
			case ScheduleStepAction schedule:
				TranslateSchedule(state, schedule, stepMessages, traceParent, traceState);
				break;

			case CreateTimerAction timer:
				TranslateTimer(state, timer, timerMessages, traceParent, traceState);
				break;

			case CreateSubWorkflowAction subWorkflow:
				TranslateSubWorkflow(state, subWorkflow, workflowMessages, traceParent, traceState);
				break;

			case SendEventAction sendEvent:
				TranslateSendEvent(state, sendEvent, workflowMessages, traceParent, traceState);
				break;

			case RecordVersionAction recordVersion:
				TranslateRecordVersion(state, recordVersion);
				break;

			case CallEntityAction callEntity:
				TranslateCallEntity(state, callEntity, workflowMessages, traceParent, traceState);
				break;

			case LockEntitiesAction lockEntities:
				TranslateLockEntities(state, lockEntities, workflowMessages, traceParent, traceState);
				break;

			case ReleaseEntityLocksAction releaseLocks:
				TranslateReleaseEntityLocks(state, releaseLocks, workflowMessages);
				break;

			case RequestApprovalAction requestApproval:
				TranslateRequestApproval(state, requestApproval, approvals);
				break;

			case CancelApprovalAction cancelApproval:
				TranslateCancelApproval(state, cancelApproval, approvals);
				break;
		}
	}

	/// <summary>Determines whether an execution is one that can be run again from a task now.</summary>
	/// <remarks>A completed or terminated execution, or a failed one with no rewind claimed in the same batch.</remarks>
	private static bool CanRunAgain(WorkflowReplayState state, bool rewindClaimed)
		=> state.ExecutionStartedEvent is not null
			&& (state.Status is WorkflowStatus.Completed or WorkflowStatus.Terminated || (state.Status == WorkflowStatus.Failed && !rewindClaimed));

	/// <summary>Runs a finished execution again from one of its tasks in a new execution, or refuses and leaves it as it was.</summary>
	/// <remarks>
	/// The new execution's first turn runs here, so that nothing is committed unless the registered workflow replays the
	/// kept history. A refusal is only logged: the request was queued, so there is no caller to answer. A finished
	/// execution is never failed again, so a request that keeps failing to process is given up rather than poisoned.
	/// </remarks>
	private async Task RerunAsync(WorkflowWorkItem workItem, WorkflowReplayState state, ExecutionRerunRecord request, IServiceProvider? serviceProvider, long batchStartedAt, CancellationToken cancellationToken)
	{
		string metricName = MetricName(state);
		RerunTurn turn;
		try
		{
			turn = await PrepareRerunAsync(workItem, state, request, serviceProvider).ConfigureAwait(false);
		}
		catch (Exception exception) when (!exception.IsFatal() && exception is not OperationCanceledException && ShouldPoisonAfterFailure(exception, workItem.DequeueCount))
		{
			turn = RerunTurn.Refused(WorkflowRerunRefusal.ProcessingFailed, exception.Message);
		}

		cancellationToken.ThrowIfCancellationRequested();
		if (turn.Refusal is { } refusal)
		{
			Metrics.RecordTurn(metricName, EngineMetrics.TURN_DISCARDED, TimeProvider.GetElapsedTime(batchStartedAt));
			EngineLog.WorkflowRerunRefused(Logger, _name, metricName, workItem.InstanceId, request.FromSequenceNumber, refusal, turn.Detail);

			// The execution is left as it was. Its history and state are written only if the batch claimed something else
			// that has to be kept; the request alone is just consumed.
			WorkflowReplayState kept = state.NewEvents.Any(static recorded => recorded is not TurnStartedRecord) ? state : new WorkflowReplayState();
			await CheckpointAsync(BuildCheckpointRequest(workItem, kept, [], [], [], newExecution: null)).ConfigureAwait(false);
			return;
		}

		Metrics.RecordTurn(metricName, EngineMetrics.TURN_RERUN, TimeProvider.GetElapsedTime(batchStartedAt));
		EngineLog.WorkflowRerun(Logger, _name, metricName, request.FromSequenceNumber);
		await CheckpointAsync(BuildCheckpointRequest(workItem, state, turn.StepMessages, turn.TimerMessages, turn.WorkflowMessages, turn.NewExecution, turn.CustomStatus, turn.Approvals, turn.PendingEvents)).ConfigureAwait(false);
		turn.Logs?.Flush(LogWriter!, workItem.InstanceId, workItem.ExecutionId, turn.NewExecution?.NewExecutionId);
	}

	/// <summary>Builds the new execution a run again from a task starts with, and runs its first turn.</summary>
	/// <remarks>
	/// What to keep is <see cref="WorkflowRerunPlanner"/>'s decision. The new history is the kept part of the old one,
	/// then a turn made of the request's record and what the kept tasks and the workflow are still owed; replaying it
	/// asks for the removed tasks again at the points the body first asked for them, and they are recorded now. Pending
	/// timers are set again for the time they had left when the picked task was asked for, except the execution
	/// deadline, which keeps its instant. Unlike a rewind, the new execution names no earlier one as a source of task
	/// results: task ids are used again, and a late result must not answer the new task.
	/// </remarks>
	private async Task<RerunTurn> PrepareRerunAsync(WorkflowWorkItem workItem, WorkflowReplayState state, ExecutionRerunRecord request, IServiceProvider? serviceProvider)
	{
		if (!string.Equals(request.ExpectedExecutionId, state.Instance!.ExecutionId, StringComparison.Ordinal))
		{
			return RerunTurn.Refused(WorkflowRerunRefusal.StaleExecution, $"The request was made for execution '{request.ExpectedExecutionId}', which is no longer the current one.");
		}

		DateTime now = TurnTime(state);
		WorkflowRerunPlan plan = WorkflowRerunPlanner.Plan(state.PastEvents, [.. state.NewEvents.Where(static arrived => arrived is not TurnStartedRecord)], request.FromSequenceNumber, now);
		if (plan.Refusal is { } refusal)
		{
			return RerunTurn.Refused(refusal, plan.RefusalReason!);
		}

		string newExecutionId = Guid.NewGuid().ToString("N");
		WorkflowReplayState next = new(plan.KeptHistory.Select(recorded => recorded is ExecutionStartedRecord started ? CloneStartedForRerun(started, newExecutionId, request) : recorded));
		next.AddEvent(new TurnStartedRecord { EventId = -1, Timestamp = now });
		next.AddEvent(request);
		foreach (WorkflowEvent input in plan.Inputs)
		{
			next.AddEvent(input);
		}

		string metricName = MetricName(next);
		WorkflowDefinition definition = ResolveDefinition(next, serviceProvider);

		using Activity? activity = EngineTracing.StartRooted(
			ActivitySource,
			EngineTracing.SpanName(EngineTracing.WORKFLOW_SPAN, metricName),
			ActivityKind.Server,
			EngineTracing.ParseContext(request.TraceParent, request.TraceState));

		activity?.SetTag(EngineMetrics.WORKFLOW_NAME_TAG, metricName);
		activity?.SetTag(EngineTracing.INSTANCE_ID_ATTRIBUTE, workItem.InstanceId);
		activity?.SetTag(EngineTracing.EXECUTION_ID_ATTRIBUTE, newExecutionId);
		activity?.SetTag(EngineMetrics.OUTCOME_TAG, EngineMetrics.TURN_RERUN);
		(string? traceParent, string? traceState) = EngineTracing.Capture(activity);

		// Kept only if the run again is accepted: a refused one never happened.
		WorkflowTurnLogBuffer? turnLogs = BuildTurnLogs();
		(IReadOnlyList<WorkflowAction> actions, IReadOnlyList<string>? pendingEvents, IReadOnlyList<GlobalStepResult> globalResults) = await RunBodyAsync(workItem, next, definition, serviceProvider, logSink: turnLogs?.SinkFor(isNewExecution: true)).ConfigureAwait(false);

		if (actions.OfType<CompleteWorkflowAction>().FirstOrDefault() is { } completion)
		{
			return RerunTurn.Refused(WorkflowRerunRefusal.NotReplayable, completion.FailureDetails?.ErrorMessage ?? "Replaying the kept history ended the workflow.");
		}

		WorkflowEvent picked = plan.Picked!;
		if (!actions.Any(action => action.Id == picked.EventId && IsSameTask(action, picked)))
		{
			return RerunTurn.Refused(WorkflowRerunRefusal.NotReplayable, "Replaying the kept history did not ask for the picked task again.");
		}

		if (!SupportsApprovals && FindApprovalToOpen(actions) is not null)
		{
			return RerunTurn.Refused(WorkflowRerunRefusal.ApprovalsUnsupported, $"The workflow store keeps no approvals: it does not implement {nameof(IWorkflowApprovalStore)}.");
		}

		RecordGlobalResults(next, globalResults, metricName);

		RerunTurn turn = new() { CustomStatus = ReadCustomStatus(definition, metricName), PendingEvents = pendingEvents, Logs = turnLogs };
		foreach (WorkflowAction action in actions)
		{
			TranslatePendingWork(next, action, turn.StepMessages, turn.TimerMessages, turn.WorkflowMessages, turn.Approvals, traceParent, traceState);
		}

		WorkflowInstanceId instance = next.Instance!;
		turn.TimerMessages.AddRange(plan.PendingTimers.Select(timer => new WorkflowMessage
		{
			Event = new TimerFiredRecord
			{
				EventId = -1,
				TimerId = timer.EventId,
				FireAt = timer.IsExecutionDeadline ? timer.FireAt : ExpiryOf(now, timer.FireAt > plan.PickedTurnTime ? timer.FireAt - plan.PickedTurnTime : TimeSpan.Zero),
			},
			Instance = instance,
		}));

		// A lock taken only after the kept history is held by this instance and nothing would release it. One asked for
		// again by this very turn is left alone: the entity takes it again for the same holder.
		HashSet<string> lockedAgain = actions.OfType<LockEntitiesAction>().SelectMany(static action => action.InstanceIds).ToHashSet(StringComparer.Ordinal);
		turn.WorkflowMessages.AddRange(plan.LocksToRelease.Where(entity => !lockedAgain.Contains(entity)).Select(entity => new WorkflowMessage
		{
			Event = new EntityLockReleasedRecord { EventId = -1, LockedBy = instance.InstanceId },
			Instance = new WorkflowInstanceId { InstanceId = entity },
		}));

		WorkflowReplayState seedState = new();
		foreach (WorkflowEvent recorded in next.Events)
		{
			seedState.AddEvent(recorded);
		}

		turn.NewExecution = new WorkflowNewExecution { NewExecutionId = newExecutionId, SeedState = seedState, Reason = WorkflowNewExecutionReason.Rerun };
		return turn;
	}

	/// <summary>Determines whether an action asks for the same thing a task record did.</summary>
	private static bool IsSameTask(WorkflowAction action, WorkflowEvent recorded)
		=> (action, recorded) switch
		{
			(ScheduleStepAction step, StepScheduledRecord scheduled) => string.Equals(step.Name, scheduled.Name, StringComparison.OrdinalIgnoreCase),
			(CreateSubWorkflowAction sub, SubWorkflowCreatedRecord created) => string.Equals(sub.Name, created.Name, StringComparison.OrdinalIgnoreCase),
			(CallEntityAction call, EntityCallScheduledRecord scheduled) => string.Equals(call.OperationName, scheduled.Name, StringComparison.OrdinalIgnoreCase),
			(RequestApprovalAction approval, ApprovalRequestedRecord requested) => string.Equals(approval.GroupName, requested.GroupName, StringComparison.Ordinal),
			_ => false,
		};

	/// <summary>Decides whether a failure that escaped the generation loop should fail the workflow outright rather than let the pump retry it again.</summary>
	/// <remarks>
	/// Only once <see cref="MaxDeliveryAttempts"/> is exhausted, and only for a failure that is not itself evidence
	/// of a struggling store — a lost lease means another worker already owns the work, and a configuration or
	/// transient store exception will not be fixed by failing the workflow, only by fixing the store. Everything
	/// else escaping here is an infrastructure failure (a middleware component, catalog resolution, or the
	/// checkpoint write itself), never the workflow body — see <see cref="WorkflowReplayExecutor.Execute"/>, which
	/// already turns a throwing body into a normal <see cref="WorkflowStatus.Failed"/> completion rather than an
	/// exception.
	/// </remarks>
	private bool ShouldPoisonAfterFailure(Exception exception, int dequeueCount)
		=> MaxDeliveryAttempts > 0
			&& dequeueCount >= MaxDeliveryAttempts
			&& exception is not LeaseLostException and not TransientWorkflowStoreException and not WorkflowStoreConfigurationException;

	/// <summary>Fails a workflow outright after it exceeded <see cref="MaxDeliveryAttempts"/>, instead of retrying it again.</summary>
	/// <param name="workItem">The work item being poisoned.</param>
	/// <param name="state">
	/// The original execution's replay state — always <c>originalReplayState</c> from <see cref="ProcessBatchAsync"/>,
	/// never a later continue-as-new generation's seed state, so the checkpoint this produces always addresses the
	/// same execution <paramref name="workItem"/> itself names. A crash on a later generation within the same
	/// dispatched batch is therefore recorded against the generation that received the batch, not the one that
	/// actually crashed — a known, accepted imprecision for a rare edge case, not a correctness gap in the common
	/// case (every claim without a mid-batch continue-as-new).
	/// </param>
	/// <param name="cause">The exception that kept recurring.</param>
	/// <remarks>
	/// Mirrors <see cref="TranslateRunawayChainFailure"/>'s shape: append an <see cref="ExecutionCompletedRecord"/>
	/// with <see cref="WorkflowStatus.Failed"/>, notify a waiting parent, and checkpoint through the same
	/// <see cref="BuildCheckpointRequest"/> path every other batch uses — which is also what makes every claimed
	/// message get consumed automatically, the same way any other checkpoint consumes them. The instance stays
	/// rewindable: this is an ordinary terminal completion, not a purge.
	/// </remarks>
	private async Task PoisonAsync(WorkflowWorkItem workItem, WorkflowReplayState state, Exception cause)
	{
		if (state.ExecutionStartedEvent is null)
		{
			// No ExecutionStarted was ever folded into this execution's history. The only way that can still be
			// true here is an instance whose every previous claim crashed before Reconcile ever ran — Name is
			// unresolvable without a real start event, so this is a placeholder, not a guess.
			state.AddEvent(new ExecutionStartedRecord
			{
				EventId = -1,
				Name = EngineMetrics.UNRESOLVED_NAME,
				Instance = new WorkflowInstanceId { InstanceId = workItem.InstanceId, ExecutionId = workItem.ExecutionId },
				Timestamp = TimeProvider.GetUtcNow().UtcDateTime,
			});
		}

		string metricName = MetricName(state);
		Dictionary<string, string> properties = new(StringComparer.Ordinal)
		{
			["attempts"] = workItem.DequeueCount.ToString(CultureInfo.InvariantCulture),
			["droppedMessages"] = workItem.ConsumedMessageIds.Count.ToString(CultureInfo.InvariantCulture),
		};

		PoisonedWorkItemException poisonException = new(
			$"Workflow '{metricName}' exceeded its maximum of {MaxDeliveryAttempts} delivery attempts and was failed outright rather than retried again.");

		FailureDetails failureDetails = new(
			errorType: poisonException.GetType().FullName!,
			errorMessage: poisonException.Message,
			innerFailure: FailureDetails.FromException(cause),
			isNonRetriable: true,
			properties: properties);

		List<WorkflowMessage> workflowMessages = [];
		state.AddEvent(new ExecutionCompletedRecord { EventId = -1, Result = null, Status = WorkflowStatus.Failed, FailureDetails = failureDetails });
		NotifyParentIfNeeded(state, WorkflowStatus.Failed, null, failureDetails, workflowMessages);

		Metrics.WorkItemPoisoned(_name);
		EngineLog.WorkflowPoisoned(Logger, _name, metricName, workItem.InstanceId, workItem.DequeueCount);

		ApprovalChanges approvals = new();
		CloseApprovals(state, approvals);

		await CheckpointAsync(BuildCheckpointRequest(workItem, state, [], [], workflowMessages, newExecution: null, approvals: approvals)).ConfigureAwait(false);
	}

	/// <summary>Collects a link for every new message this batch delivered that carries — or can be traced back to — its own trace context.</summary>
	/// <param name="state">The replay state whose history resolves a firing timer's own trace context.</param>
	/// <param name="newMessages">The batch's new messages.</param>
	/// <returns>The links, or <see langword="null"/> if no delivered event carried a context.</returns>
	/// <remarks>
	/// Links rather than parents, deliberately: a workflow that raises an event into another instance does not wait
	/// for it, so the two turns are causally related but not nested. This is also what makes
	/// <see cref="EventRaisedRecord.TraceParent"/> a field something actually reads — persisting a value nothing
	/// consumes would be wire weight on every history row for nothing.
	/// <para>
	/// A <see cref="TimerFiredRecord"/> carries no trace context of its own; it names the
	/// <see cref="TimerCreatedRecord"/> it corresponds to via <see cref="TimerFiredRecord.TimerId"/>, so its link is
	/// resolved by looking that record back up in <paramref name="state"/>'s history instead.
	/// </para>
	/// </remarks>
	private static List<ActivityLink>? CollectEventLinks(WorkflowReplayState state, IList<WorkflowMessage> newMessages)
	{
		List<ActivityLink>? links = null;
		foreach (WorkflowMessage message in newMessages)
		{
			ActivityContext context = message.Event switch
			{
				EventRaisedRecord { TraceParent: not null } raised => EngineTracing.ParseContext(raised.TraceParent, raised.TraceState),
				TimerFiredRecord fired => FindTimerTraceContext(state, fired.TimerId),
				_ => default,
			};

			if (context != default)
			{
				links ??= [];
				links.Add(new ActivityLink(context));
			}
		}

		return links;
	}

	private static ActivityContext FindTimerTraceContext(WorkflowReplayState state, int timerId)
	{
		TimerCreatedRecord? created = state.PastEvents.OfType<TimerCreatedRecord>().FirstOrDefault(t => t.EventId == timerId)
			?? state.NewEvents.OfType<TimerCreatedRecord>().FirstOrDefault(t => t.EventId == timerId);

		return created?.TraceParent is null ? default : EngineTracing.ParseContext(created.TraceParent, created.TraceState);
	}

	/// <summary>Reads the workflow name to tag a metric with, without ever throwing.</summary>
	/// <remarks>
	/// Deliberately not <see cref="WorkflowReplayState.Name"/>, which throws when there is no ExecutionStarted
	/// event — precisely the DR-1/DR-2 condition the discarded branch exists to handle. That exception would escape
	/// <see cref="ProcessBatchAsync"/> and the pump would abandon the work item, so reading the name the obvious way
	/// would make the metrics change engine behaviour.
	/// </remarks>
	private static string MetricName(WorkflowReplayState state) => state.ExecutionStartedEvent?.Name ?? EngineMetrics.UNRESOLVED_NAME;

	/// <summary>The single checkpoint choke point: counts what this batch is dispatching, then commits it.</summary>
	/// <remarks>
	/// Every one of the three checkpoint sites goes through here, so the rewind branch — whose messages live in
	/// their own list, not in the outer <c>workflowMessages</c> — is counted like any other. Counting at the call
	/// sites instead would have silently reported zero dispatched messages for every rewound batch.
	/// </remarks>
	private async Task CheckpointAsync(WorkflowCheckpointRequest request)
	{
		Metrics.RecordDispatchedMessages(request.StepMessages.Count, request.TimerMessages.Count, request.WorkflowMessages.Count);
		await _checkpoint(request).ConfigureAwait(false);
	}

	private static WorkflowCheckpointRequest BuildCheckpointRequest(
		WorkflowWorkItem workItem,
		WorkflowReplayState replayState,
		IReadOnlyList<WorkflowMessage> stepMessages,
		IReadOnlyList<WorkflowMessage> timerMessages,
		IReadOnlyList<WorkflowMessage> workflowMessages,
		WorkflowNewExecution? newExecution,
		string? customStatus = null,
		ApprovalChanges? approvals = null,
		IReadOnlyList<string>? pendingEvents = null)
		=> new()
		{
			WorkItem = workItem,
			ReplayState = replayState,
			StepMessages = stepMessages,
			TimerMessages = timerMessages,
			WorkflowMessages = workflowMessages,
			NewExecution = newExecution,
			CustomStatus = customStatus,
			PendingEvents = pendingEvents,
			OpenedApprovals = approvals?.Opened ?? [],
			ClosedApprovalIds = approvals?.Closed ?? [],
		};

	private WorkflowDefinition ResolveDefinition(WorkflowReplayState state, IServiceProvider? serviceProvider)
	{
		string name = state.Name
			?? throw new InvalidOperationException("Cannot resolve a WorkflowDefinition: the replay state has no recorded ExecutionStarted event.");

		return _catalog.CreateInstance(name, state.Version, serviceProvider);
	}

	/// <summary>
	/// Applies the reconciliation drop rules to a batch of new messages against an instance's replay state,
	/// appending every surviving message's event.
	/// </summary>
	/// <remarks>
	/// A store delivers a new instance's <c>ExecutionStarted</c> message first, and the dispatcher also copes when it
	/// does not: while the state holds only the just-added marker, a batch whose first <c>ExecutionStarted</c> message is
	/// not first is read with that message moved to the front and every other message in its claimed order (see
	/// <see cref="StartFirst"/>). A message queued for the id before its instance existed can be claimed ahead of the
	/// start; DR-2 would take it for a stale response, discard the whole batch and consume the start message with it,
	/// and the instance would never start. Done this way what was claimed ahead is applied after the start. Nothing
	/// moves when the state already holds more than the marker, nor when the batch holds no <c>ExecutionStarted</c>
	/// message: that is a stale response to an instance purged since, which DR-2 still discards. The move reaches only
	/// the batch the store claimed: a start behind more messages than one claim holds is not in it. The list the work
	/// item carries is not reordered, since the callers read it as claimed.
	/// <para>
	/// DR-1/DR-2/DR-3 abandon the whole batch (return <see langword="false"/>); DR-4/DR-5 drop just the one message and
	/// continue; DR-6 marks a message consumed without appending it to history. Everything else is appended
	/// unconditionally — messages already appended earlier in the same batch are <em>not</em> rolled back when a later
	/// message triggers a <see langword="false"/> return.
	/// </para>
	/// <para>
	/// Two departures from the rules above apply while a <see cref="WorkflowStatus.Failed"/> instance is rewound, since
	/// its claim also holds whatever reached it after it failed. DR-3 does not apply, because abandoning that batch
	/// would lose the rewind with it. DR-7, an addition, consumes without appending what the new execution must not
	/// replay: a terminate, suspend or resume aimed at the execution that failed, a fired timer, which the rewind
	/// queues again, and an approval decision, since the rewind asks again. A task result or external event is
	/// appended, so the rewind carries it into the new execution.
	/// </para>
	/// <para>
	/// DR-3 does not apply to a <see cref="WorkflowStatus.Suspended"/> instance either, which is not finished: what
	/// reaches it is still waiting to be applied, so everything claimed with its rewind is appended and carried into
	/// the new execution.
	/// </para>
	/// <para>
	/// DR-5 spares one kind of mismatch: a task result addressed to an execution this one was rewound from (see
	/// <see cref="ExecutionStartedRecord.RewoundFromExecutionIds"/>), whose task is still waiting for it here.
	/// </para>
	/// <para>
	/// DR-8, applied before DR-3, consumes a request to run again from a task without appending it, whether or not it is
	/// acted on: the dispatcher reads it from the batch. While one is acted on, a rewind claimed with it is consumed the
	/// same way, and so, by DR-7, are a terminate, suspend, resume and fired timer aimed at the finished execution. An
	/// approval decision is appended, since a kept approval takes it.
	/// </para>
	/// </remarks>
	/// <param name="state">The instance's replay state, mutated in place with every surviving message's event.</param>
	/// <param name="newMessages">The batch of new messages to reconcile, in the order they were claimed. It is read, never changed.</param>
	/// <param name="revivesFailed">Whether this batch rewinds a <see cref="WorkflowStatus.Failed"/> instance.</param>
	/// <param name="isRerunning">Whether this batch runs a finished execution again from a task.</param>
	/// <returns><see langword="true"/> if the work item should be processed further; <see langword="false"/> if it should be discarded (acked with no outbound messages, not abandoned).</returns>
	/// <exception cref="InvalidOperationException">A message does not carry an instance id.</exception>
	private static bool Reconcile(WorkflowReplayState state, IList<WorkflowMessage> newMessages, bool revivesFailed, bool isRerunning)
	{
		foreach (WorkflowMessage message in StartFirst(state, newMessages))
		{
			// DR-0: a message with no instance id is a hard failure, not a drop.
			if (string.IsNullOrWhiteSpace(message.Instance.InstanceId))
			{
				throw new InvalidOperationException("A dispatched workflow message does not carry an instance id.");
			}

			// DR-1: the replayed history is corrupt (more than the just-added marker, but no ExecutionStarted).
			if (!state.IsValid)
			{
				return false;
			}

			// DR-2: nothing but the just-added marker is present and this message isn't ExecutionStarted — the
			// instance was purged/deleted and this is a stale response arriving after the fact.
			if (state.Events.Count == 1 && message.Event.EventType != WorkflowEventType.ExecutionStarted)
			{
				return false;
			}

			// DR-8: a request to run again from a task is read from the batch, never replayed; see the remarks.
			if (message.Event is ExecutionRerunRecord || (isRerunning && message.Event is ExecutionRewoundRecord))
			{
				continue;
			}

			// DR-3: a rewind arriving alongside other messages at a terminal instance — abandon the whole batch.
			// A rewind arriving ALONE at a terminal instance does not trip this (that's the intended revival path),
			// neither does one reviving a Failed instance, and a suspended instance is not terminal.
			if (!revivesFailed
				&& message.Event.EventType == WorkflowEventType.ExecutionRewound
				&& state.ExecutionStartedEvent is not null
				&& state.Status is not (WorkflowStatus.Running or WorkflowStatus.Suspended)
				&& newMessages.Count > 1)
			{
				return false;
			}

			// DR-4: a duplicate genesis event for a generation that has already recorded its ExecutionStarted.
			if (message.Event.EventType == WorkflowEventType.ExecutionStarted && state.ExecutionStartedEvent is not null)
			{
				continue;
			}

			// DR-5: a message carrying a different, non-blank execution id than the current generation — stale, unless
			// it is a task result this rewound execution is still owed.
			if (message.Event.EventType != WorkflowEventType.ExecutionStarted
				&& !string.IsNullOrWhiteSpace(message.Instance.ExecutionId)
				&& !string.Equals(message.Instance.ExecutionId, state.Instance?.ExecutionId, StringComparison.Ordinal)
				&& !IsResultForRewoundExecution(state, message))
			{
				continue;
			}

			// DR-6: a rewind self-trigger while already running has already been applied — consume without re-appending.
			if (message.Event.EventType == WorkflowEventType.ExecutionRewound && state.Status == WorkflowStatus.Running)
			{
				continue;
			}

			// DR-7: left out of what a rewind, or a run again, carries into the new execution -- see the remarks.
			if ((revivesFailed || isRerunning)
				&& message.Event.EventType is WorkflowEventType.ExecutionTerminated
					or WorkflowEventType.ExecutionSuspended
					or WorkflowEventType.ExecutionResumed
					or WorkflowEventType.TimerFired)
			{
				continue;
			}

			if (revivesFailed && message.Event.EventType == WorkflowEventType.ApprovalResolved)
			{
				continue;
			}

			state.AddEvent(message.Event);
		}

		return true;
	}

	/// <summary>Returns the batch in the order to reconcile it: for a new instance, with its first <c>ExecutionStarted</c> message at the front.</summary>
	/// <remarks>
	/// The move is stable, so every other message keeps its claimed place, and it applies only while the state holds
	/// nothing but the just-added marker (the condition of DR-2). The claimed list itself is returned when nothing moves,
	/// and a copy when the start does: the work item's list is never changed. Only the first <c>ExecutionStarted</c>
	/// message moves; a later one is a duplicate genesis that DR-4 drops where it stands.
	/// </remarks>
	/// <param name="state">The instance's replay state, holding the just-added marker.</param>
	/// <param name="newMessages">The batch of new messages, in the order they were claimed.</param>
	/// <returns>The messages to reconcile, in the order to reconcile them.</returns>
	private static IEnumerable<WorkflowMessage> StartFirst(WorkflowReplayState state, IList<WorkflowMessage> newMessages)
	{
		if (state.Events.Count != 1)
		{
			return newMessages;
		}

		for (int index = 0; index < newMessages.Count; index++)
		{
			if (newMessages[index].Event.EventType != WorkflowEventType.ExecutionStarted)
			{
				continue;
			}

			// The first start of the batch: already in front, or the one to move there.
			if (index == 0)
			{
				return newMessages;
			}

			return [newMessages[index], .. newMessages.Take(index), .. newMessages.Skip(index + 1)];
		}

		return newMessages;
	}

	/// <summary>Determines whether a message answers a task of an execution the current one was rewound from.</summary>
	/// <remarks>
	/// Only task results qualify. A timer is queued again by the rewind itself, and everything else addressed to a
	/// superseded execution is meant for that execution alone. Taking a result is safe because a rewind keeps task
	/// ids and re-issues only tasks that already had their answer. An approval decision never qualifies: the rewind
	/// asks again under the same task id, and the decision was made about the request it replaced.
	/// </remarks>
	private static bool IsResultForRewoundExecution(WorkflowReplayState state, WorkflowMessage message)
		=> message.Event is StepCompletedRecord or StepFailedRecord
				or SubWorkflowCompletedRecord or SubWorkflowFailedRecord
				or EntityCallCompletedRecord or EntityCallFailedRecord
				or EntityLockGrantedRecord
			&& state.ExecutionStartedEvent?.RewoundFromExecutionIds is { } rewoundFrom
			&& rewoundFrom.Any(executionId => string.Equals(executionId, message.Instance.ExecutionId, StringComparison.Ordinal));

	/// <summary>Records a scheduled step in history and queues the matching work item for the step dispatcher.</summary>
	/// <remarks>
	/// The trace context is passed in rather than read from <see cref="Activity.Current"/>: this method is static
	/// and its dispatcher runs many batches concurrently, so there is no safe ambient value to read — and one that
	/// happens to work today would break the moment translation moved behind an <c>await</c>.
	/// </remarks>
	private static void TranslateSchedule(WorkflowReplayState state, ScheduleStepAction action, List<WorkflowMessage> stepMessages, string? traceParent, string? traceState)
	{
		WorkflowInstanceId instance = state.Instance!;

		// Stamped on BOTH copies below. The step dispatcher reads the message copy and replay reads the history
		// copy, so setting only one would silently desynchronize what a step parents off from what a later replay
		// records — the same duplication trap Tags already sits in.
		state.AddEvent(new StepScheduledRecord { EventId = action.Id, Name = action.Name, Version = action.Version, Input = action.Input, Tags = action.Tags, AttemptTimeout = action.AttemptTimeout, Attempt = action.Attempt, TraceParent = traceParent, TraceState = traceState });

		// The message carries the SAME event id as the history record, and that is the whole correlation
		// mechanism: the step dispatcher echoes this id back as the completion's TaskScheduledId, and replay
		// matches it against the scheduled event to resolve the task the workflow is awaiting. An id of -1 here —
		// the usual convention for an event that has not been appended to a history yet — makes every completion
		// unmatchable, so the workflow waits on a task nothing will ever complete and stays Running forever.
		stepMessages.Add(new WorkflowMessage
		{
			Event = new StepScheduledRecord { EventId = action.Id, Name = action.Name, Version = action.Version, Input = action.Input, Tags = action.Tags, AttemptTimeout = action.AttemptTimeout, Attempt = action.Attempt, TraceParent = traceParent, TraceState = traceState },
			Instance = instance,
		});
	}

	/// <summary>Records a created timer in history and queues its firing. See <see cref="TranslateSchedule"/> for why the context is a parameter.</summary>
	private static void TranslateTimer(WorkflowReplayState state, CreateTimerAction action, List<WorkflowMessage> timerMessages, string? traceParent, string? traceState)
	{
		WorkflowInstanceId instance = state.Instance!;

		state.AddEvent(new TimerCreatedRecord { EventId = action.Id, FireAt = action.FireAt, EventName = action.EventName, IsExecutionDeadline = action.IsExecutionDeadline, RetryAttempt = action.RetryAttempt, TraceParent = traceParent, TraceState = traceState });
		timerMessages.Add(new WorkflowMessage
		{
			Event = new TimerFiredRecord { EventId = -1, TimerId = action.Id, FireAt = action.FireAt },
			Instance = instance,
		});
	}

	/// <summary>Records a sub-workflow creation in history and queues the child instance's start message.</summary>
	/// <remarks>
	/// The child's <see cref="ExecutionStartedRecord"/> built below is the <em>only</em> parent-to-child causality
	/// carrier the engine has — the parent-side history record is a <see cref="SubWorkflowCreatedRecord"/>, which
	/// carries no trace context — so leaving it unstamped would fragment every fan-out workflow into N disconnected
	/// traces. See <see cref="TranslateSchedule"/> for why the context is a parameter.
	/// </remarks>
	private static void TranslateSubWorkflow(WorkflowReplayState state, CreateSubWorkflowAction action, List<WorkflowMessage> workflowMessages, string? traceParent, string? traceState)
	{
		WorkflowInstanceId instance = state.Instance!;
		IReadOnlyDictionary<string, string>? mergedTags = MergeTags(action.Tags, state.Tags);

		state.AddEvent(new SubWorkflowCreatedRecord
		{
			EventId = action.Id,
			Name = action.Name,
			Version = action.Version,
			InstanceId = action.InstanceId,
			Input = action.Input,
			Tags = mergedTags,
			IsHidden = action.IsHidden,
		});

		WorkflowInstanceId childInstance = new() { InstanceId = action.InstanceId, ExecutionId = Guid.NewGuid().ToString("N") };
		ExecutionStartedRecord startedEvent = new()
		{
			EventId = -1,
			Input = action.Input,
			Name = action.Name,
			Version = action.Version,
			Instance = childInstance,
			Parent = new ParentWorkflowInfo { Name = state.Name, Version = state.Version, TaskScheduleId = action.Id, Instance = instance },
			Tags = mergedTags,
			TraceParent = traceParent,
			TraceState = traceState,
			IsHidden = action.IsHidden,
		};
		workflowMessages.Add(new WorkflowMessage { Event = startedEvent, Instance = childInstance });
	}

	/// <summary>Records an outgoing external event in history and queues it for the instance it targets.</summary>
	/// <remarks>
	/// The sending side's history record is an <see cref="EventSentRecord"/>, which carries no trace context by
	/// design: the receiving turn links back to this one rather than the other way round. See
	/// <see cref="TranslateSchedule"/> for why the context is a parameter.
	/// </remarks>
	private static void TranslateSendEvent(WorkflowReplayState state, SendEventAction action, List<WorkflowMessage> workflowMessages, string? traceParent, string? traceState)
	{
		state.AddEvent(new EventSentRecord { EventId = action.Id, InstanceId = action.InstanceId, Name = action.EventName, Input = action.EventData });
		workflowMessages.Add(new WorkflowMessage
		{
			Event = new EventRaisedRecord { EventId = -1, Name = action.EventName, Input = action.EventData, DeliverAt = action.DeliverAt, TraceParent = traceParent, TraceState = traceState },
			Instance = new WorkflowInstanceId { InstanceId = action.InstanceId },
		});
	}

	/// <summary>Records a pinned <c>GetVersion</c> value in history. History-only — unlike every other action here, nothing is sent anywhere.</summary>
	/// <remarks>The record says the call took a task id, so that every later replay takes it again.</remarks>
	private static void TranslateRecordVersion(WorkflowReplayState state, RecordVersionAction action)
		=> state.AddEvent(new VersionRecordedRecord { EventId = action.Id, VersionKey = action.VersionKey, Value = action.Value, ConsumesTaskId = true });

	/// <summary>Finds an approval these actions would open: none when they also end the execution, which opens nothing.</summary>
	private static RequestApprovalAction? FindApprovalToOpen(IReadOnlyList<WorkflowAction> actions)
		=> actions.Any(static action => action is CompleteWorkflowAction) ? null : actions.OfType<RequestApprovalAction>().FirstOrDefault();

	/// <summary>Builds the failure that replaces a turn asking for an approval nothing can keep.</summary>
	private static CompleteWorkflowAction FailForUnsupportedApproval(string workflowName, RequestApprovalAction request)
		=> new()
		{
			Id = request.Id,
			Status = WorkflowStatus.Failed,
			FailureDetails = new FailureDetails(
				errorType: typeof(NotSupportedException).FullName!,
				errorMessage: $"Workflow '{workflowName}' asked group '{request.GroupName}' for an approval, but its workflow store keeps none: it does not implement {nameof(IWorkflowApprovalStore)}.",
				isNonRetriable: true),
		};

	/// <summary>Records an approval request in history and adds the approval to what this checkpoint opens.</summary>
	/// <remarks>The expiry counts from this turn's marker, not from the turn replay was passing through when the body asked.</remarks>
	private static void TranslateRequestApproval(WorkflowReplayState state, RequestApprovalAction action, ApprovalChanges approvals)
	{
		DateTime requestedAt = TurnTime(state);
		ApprovalRequestedRecord requested = new()
		{
			EventId = action.Id,
			ApprovalId = Guid.NewGuid().ToString("N"),
			GroupName = action.GroupName,
			Description = action.Description,
			Timeout = action.Timeout,
			ExpiresAt = ExpiryOf(requestedAt, action.Timeout),
		};

		state.AddEvent(requested);
		approvals.Opened.Add(DescribeApproval(state.Instance!, requested, requestedAt));
	}

	/// <summary>Copies an approval a rewind asks again for the execution it mints: a new id, so decisions on the old one answer nothing, and a new expiry.</summary>
	private static ApprovalRequestedRecord ReissueApproval(ApprovalRequestedRecord requested, DateTime rewoundAt)
		=> new()
		{
			EventId = requested.EventId,
			ApprovalId = Guid.NewGuid().ToString("N"),
			GroupName = requested.GroupName,
			Description = requested.Description,
			Timeout = requested.Timeout,
			ExpiresAt = ExpiryOf(rewoundAt, requested.Timeout),
		};

	/// <summary>Records an approval's withdrawal in history and adds the approval to what this checkpoint closes.</summary>
	private static void TranslateCancelApproval(WorkflowReplayState state, CancelApprovalAction action, ApprovalChanges approvals)
	{
		state.AddEvent(new ApprovalCanceledRecord { EventId = action.Id, TaskScheduledId = action.ApprovalTaskId, ApprovalId = action.ApprovalId });
		approvals.Closed.Add(action.ApprovalId);
	}

	/// <summary>Closes every approval an execution that is ending still has open.</summary>
	private static void CloseApprovals(WorkflowReplayState endedState, ApprovalChanges approvals)
	{
		foreach (ApprovalRequestedRecord unanswered in FindUnansweredApprovals(endedState))
		{
			// One this very batch asked for is simply never opened, so there is nothing to close.
			if (approvals.Opened.RemoveAll(opened => string.Equals(opened.ApprovalId, unanswered.ApprovalId, StringComparison.Ordinal)) == 0)
			{
				approvals.Closed.Add(unanswered.ApprovalId);
			}
		}
	}

	/// <summary>Finds the timed-out approvals a rewind can ask again: those with no work it keeps recorded after the timeout.</summary>
	/// <remarks>
	/// Only a timeout is asked again: an approval granted or denied is a successful result. Work recorded after a timeout
	/// arrived may have been recorded by a body acting on it. A rewind that keeps such work has to keep the timeout too:
	/// asking again would leave the work with nothing to produce it, and replay would reject the new execution. So the
	/// timeout stands both where the workflow carried on successfully past it and where it only did something about it
	/// before failing. A task the rewind strips does not count.
	/// </remarks>
	private static HashSet<string> FindTimeoutsToAskAgain(IReadOnlyList<WorkflowEvent> history, HashSet<int> strippedTaskIds)
	{
		HashSet<string> settled = new(StringComparer.Ordinal);
		HashSet<string> timedOut = new(StringComparer.Ordinal);
		foreach (WorkflowEvent evt in history)
		{
			switch (evt)
			{
				// Only the first answer to a request is applied, and a withdrawn request takes none.
				case ApprovalResolvedRecord resolved:
					if (settled.Add(resolved.ApprovalId) && resolved.Decision == ApprovalDecision.TimeOut)
					{
						timedOut.Add(resolved.ApprovalId);
					}

					break;

				case ApprovalCanceledRecord canceled:
					settled.Add(canceled.ApprovalId);
					timedOut.Clear();
					break;

				case StepScheduledRecord scheduled when strippedTaskIds.Contains(scheduled.EventId):
					break;

				// Every record a replay has to produce again.
				case StepScheduledRecord or TimerCreatedRecord or SubWorkflowCreatedRecord or EventSentRecord
					or EntityCallScheduledRecord or EntityLockRequestedRecord or EntityLockReleasedRecord
					or ApprovalRequestedRecord or VersionRecordedRecord:
					timedOut.Clear();
					break;
			}
		}

		return timedOut;
	}

	/// <summary>Finds the approvals a history asked for and records neither a decision nor a withdrawal of.</summary>
	private static List<ApprovalRequestedRecord> FindUnansweredApprovals(WorkflowReplayState state)
	{
		HashSet<string> answered = new(StringComparer.Ordinal);
		foreach (WorkflowEvent workflowEvent in state.Events)
		{
			switch (workflowEvent)
			{
				case ApprovalResolvedRecord resolved:
					answered.Add(resolved.ApprovalId);
					break;

				case ApprovalCanceledRecord canceled:
					answered.Add(canceled.ApprovalId);
					break;
			}
		}

		return [.. state.Events.OfType<ApprovalRequestedRecord>().Where(requested => !answered.Contains(requested.ApprovalId))];
	}

	/// <summary>Describes a recorded approval for the store, addressed to the execution a decision has to reach.</summary>
	private static WorkflowApprovalRequest DescribeApproval(WorkflowInstanceId instance, ApprovalRequestedRecord requested, DateTime requestedAt)
		=> new()
		{
			ApprovalId = requested.ApprovalId,
			InstanceId = instance.InstanceId,
			ExecutionId = instance.ExecutionId!,
			TaskScheduledId = requested.EventId,
			GroupName = requested.GroupName,
			Description = requested.Description,
			RequestedAt = requestedAt,
			ExpiresAt = requested.ExpiresAt,
		};

	/// <summary>Gets the instant of the turn being translated, from the marker it was stamped with.</summary>
	private static DateTime TurnTime(WorkflowReplayState state) => state.NewEvents.OfType<TurnStartedRecord>().Last().Timestamp;

	/// <summary>Adds an approval's timeout to the instant it is asked for, stopping at <see cref="DateTime.MaxValue"/> instead of overflowing.</summary>
	private static DateTime ExpiryOf(DateTime requestedAt, TimeSpan timeout)
		=> timeout < DateTime.MaxValue - requestedAt ? requestedAt + timeout : DateTime.SpecifyKind(DateTime.MaxValue, DateTimeKind.Utc);

	/// <summary>Records a durable-entity call in history and queues the request the entity will answer.</summary>
	/// <remarks>
	/// The two copies differ, unlike <see cref="TranslateSchedule"/>'s: only the copy sent to the entity carries
	/// the reply address. The history copy is the caller's own record of what it asked for and has no use for
	/// its own address, whereas the entity has no other way to learn it.
	/// <para>
	/// <strong>The reply address names the execution, not just the instance.</strong> Task ids restart at zero
	/// in every new execution, so a reply arriving after this caller continued as new would otherwise resolve
	/// whatever the next generation scheduled under the same id. Naming the execution lets the reply be dropped
	/// as stale (DR-5) instead — which surfaces as a call that never completes, rather than one that completes
	/// with another task's answer.
	/// </para>
	/// </remarks>
	private static void TranslateCallEntity(WorkflowReplayState state, CallEntityAction action, List<WorkflowMessage> workflowMessages, string? traceParent, string? traceState)
	{
		WorkflowInstanceId instance = state.Instance!;

		state.AddEvent(new EntityCallScheduledRecord
		{
			EventId = action.Id,
			InstanceId = action.InstanceId,
			Name = action.OperationName,
			Input = action.Input,
		});

		workflowMessages.Add(new WorkflowMessage
		{
			// The SAME event id as the history record, which is the whole correlation mechanism: the entity
			// echoes it back as the reply's TaskScheduledId and replay matches it against the scheduled call.
			Event = new EntityCallScheduledRecord
			{
				EventId = action.Id,
				InstanceId = action.InstanceId,
				Name = action.OperationName,
				Input = action.Input,
				ReplyToInstanceId = instance.InstanceId,
				ReplyToExecutionId = instance.ExecutionId,
				TraceParent = traceParent,
				TraceState = traceState,
			},
			Instance = new WorkflowInstanceId { InstanceId = action.InstanceId },
		});
	}

	/// <summary>Records a critical section in history and sends the request to the FIRST entity in the sorted set.</summary>
	/// <remarks>
	/// One message, not one per entity: the request travels the chain, each entity locking itself and forwarding
	/// to the next, and only the last grants. Fanning out to all of them instead would acquire the set in
	/// arbitrary order and reintroduce exactly the deadlock the canonical ordering exists to prevent.
	/// </remarks>
	private static void TranslateLockEntities(WorkflowReplayState state, LockEntitiesAction action, List<WorkflowMessage> workflowMessages, string? traceParent, string? traceState)
	{
		WorkflowInstanceId instance = state.Instance!;

		state.AddEvent(new EntityLockRequestedRecord
		{
			EventId = action.Id,
			LockSet = action.InstanceIds,
			ReplyToInstanceId = instance.InstanceId,
			TaskScheduledId = action.Id,
		});

		workflowMessages.Add(new WorkflowMessage
		{
			Event = new EntityLockRequestedRecord
			{
				EventId = -1,
				LockSet = action.InstanceIds,
				ReplyToInstanceId = instance.InstanceId,
				ReplyToExecutionId = instance.ExecutionId,
				TaskScheduledId = action.Id,
				TraceParent = traceParent,
				TraceState = traceState,
			},
			Instance = new WorkflowInstanceId { InstanceId = action.InstanceIds[0] },
		});
	}

	/// <summary>Records leaving a critical section and releases every entity in it at once.</summary>
	/// <remarks>Fanned out rather than chained, unlike acquisition: nothing is being taken, so there is no order to respect and no reason to make the last entity wait on the first.</remarks>
	private static void TranslateReleaseEntityLocks(WorkflowReplayState state, ReleaseEntityLocksAction action, List<WorkflowMessage> workflowMessages)
	{
		WorkflowInstanceId instance = state.Instance!;

		state.AddEvent(new EntityLockReleasedRecord { EventId = action.Id, LockedBy = instance.InstanceId });

		foreach (string instanceId in action.InstanceIds)
		{
			workflowMessages.Add(new WorkflowMessage
			{
				Event = new EntityLockReleasedRecord { EventId = -1, LockedBy = instance.InstanceId },
				Instance = new WorkflowInstanceId { InstanceId = instanceId },
			});
		}
	}

	/// <summary>Records a workflow's terminal completion (success, failure, termination, or cancellation) in history.</summary>
	/// <returns>The failure details this completion carried, or <see langword="null"/> for a non-failure completion — so the caller can attach it to the turn's span without recomputing it.</returns>
	private static FailureDetails? TranslateFinalCompletion(WorkflowReplayState state, CompleteWorkflowAction action, List<WorkflowMessage> workflowMessages)
	{
		state.AddEvent(new ExecutionCompletedRecord { EventId = action.Id, Result = action.Result, Status = action.Status, FailureDetails = action.FailureDetails });
		NotifyParentIfNeeded(state, action.Status, action.Result, action.FailureDetails, workflowMessages);
		return action.FailureDetails;
	}

	/// <summary>Fails a workflow whose continue-as-new chain exceeded its cap, in place of the continuation the action itself requested.</summary>
	/// <returns>The failure details this branch synthesized, so the caller can attach it to the turn's span without recomputing it.</returns>
	private static FailureDetails TranslateRunawayChainFailure(WorkflowReplayState state, CompleteWorkflowAction action, List<WorkflowMessage> workflowMessages)
	{
		FailureDetails failureDetails = new(
			errorType: "System.InvalidOperationException",
			errorMessage: $"Workflow '{state.Name}' exceeded its maximum continue-as-new chain length within a single dispatch turn.");

		state.AddEvent(new ExecutionCompletedRecord { EventId = action.Id, Result = null, Status = WorkflowStatus.Failed, FailureDetails = failureDetails });
		NotifyParentIfNeeded(state, WorkflowStatus.Failed, null, failureDetails, workflowMessages);
		return failureDetails;
	}

	private static void NotifyParentIfNeeded(WorkflowReplayState state, WorkflowStatus status, string? result, FailureDetails? failureDetails, List<WorkflowMessage> workflowMessages)
	{
		if (state.Parent is not { } parent)
		{
			return;
		}

		WorkflowEvent? notifyEvent = status switch
		{
			WorkflowStatus.Completed => new SubWorkflowCompletedRecord { EventId = -1, TaskScheduledId = parent.TaskScheduleId, Result = result },
			WorkflowStatus.Failed or WorkflowStatus.Terminated => new SubWorkflowFailedRecord { EventId = -1, TaskScheduledId = parent.TaskScheduleId, Reason = result, FailureDetails = failureDetails },
			_ => null,
		};

		if (notifyEvent is not null)
		{
			workflowMessages.Add(new WorkflowMessage { Event = notifyEvent, Instance = parent.Instance });
		}
	}

	private WorkflowReplayState TranslateContinueAsNew(WorkflowReplayState state, CompleteWorkflowAction action, string? traceParent, string? traceState, out string newExecutionId)
	{
		state.AddEvent(new ContinueAsNewRecord { EventId = action.Id, Result = action.Result, Status = WorkflowStatus.ContinuedAsNew });

		newExecutionId = Guid.NewGuid().ToString("N");
		IReadOnlyDictionary<string, string>? clonedTags = state.Tags is { } tags ? new Dictionary<string, string>(tags, StringComparer.Ordinal) : null;

		WorkflowReplayState seedState = new();
		seedState.AddEvent(new TurnStartedRecord { EventId = -1, Timestamp = TimeProvider.GetUtcNow().UtcDateTime });
		// Re-rooted from THIS turn, not carried forward from the original start. Copying the original traceparent
		// would make every generation a sibling under a span that ended long ago — an instance that continues as new
		// on a schedule would grow one unbounded trace containing every turn it will ever run, which no backend can
		// hold. Chaining generation to generation keeps the causality without the unbounded trace.
		seedState.AddEvent(new ExecutionStartedRecord
		{
			EventId = -1,
			Input = action.Result,
			Name = state.Name,
			Version = action.NewVersion ?? state.Version,
			Instance = new WorkflowInstanceId { InstanceId = state.Instance!.InstanceId, ExecutionId = newExecutionId },
			Parent = state.Parent,
			Tags = clonedTags,
			TraceParent = traceParent,
			TraceState = traceState,
			IsHidden = state.IsHidden,
		});

		foreach (WorkflowEvent carryOver in action.CarryoverEvents)
		{
			seedState.AddEvent(carryOver);
		}

		return seedState;
	}

	/// <summary>Finds the failed steps and sub-workflows a rewind runs again: those that stopped the run.</summary>
	/// <remarks>
	/// Not an attempt the workflow already retried (see <see cref="FindRetriedTaskIds"/>), and not a failure it handled
	/// (see <see cref="RewindFailureAnalysis"/>). The body is replayed only when history records work after a failure,
	/// since otherwise nothing can have come of one. When history does not replay with the registered workflow, even
	/// without the failed tasks, or replaying it throws, every failure with work recorded after it is kept: the rewound
	/// execution may then fail again, but keeping more failures never leaves a record the workflow no longer asks for.
	/// </remarks>
	private async Task<HashSet<int>> FindFailuresToRunAgainAsync(WorkflowWorkItem workItem, WorkflowReplayState state, IServiceProvider? serviceProvider, CancellationToken cancellationToken)
	{
		HashSet<int> failedTaskIds = [];
		foreach (WorkflowEvent evt in state.Events)
		{
			switch (evt)
			{
				case StepFailedRecord stepFailed:
					failedTaskIds.Add(stepFailed.TaskScheduledId);
					break;

				case SubWorkflowFailedRecord subFailed:
					failedTaskIds.Add(subFailed.TaskScheduledId);
					break;
			}
		}

		// An attempt already retried is not what is left to run again.
		failedTaskIds.ExceptWith(FindRetriedTaskIds(state.Events));

		// What the body has applied: nothing this batch claimed has had anything come of it yet.
		HashSet<int> followedByWork = RewindFailureAnalysis.FindFollowedByWork(state.PastEvents, failedTaskIds);
		if (followedByWork.Count == 0)
		{
			return failedTaskIds;
		}

		Exception? replayFailure = null;
		try
		{
			HashSet<int>? stopping = await RewindFailureAnalysis.FindStoppingAsync(
				state.PastEvents,
				failedTaskIds,
				followedByWork,
				history => ReplayHistoryAsync(workItem, history, serviceProvider),
				cancellationToken).ConfigureAwait(false);

			if (stopping is not null)
			{
				return stopping;
			}
		}
		catch (Exception exception) when (!exception.IsFatal() && exception is not OperationCanceledException)
		{
			replayFailure = exception;
		}

		EngineLog.WorkflowRewindReplayFailed(Logger, _name, MetricName(state), workItem.InstanceId, replayFailure);
		failedTaskIds.ExceptWith(followedByWork);
		return failedTaskIds;
	}

	/// <summary>Replays a history with its registered workflow, inside the middleware pipeline, only to report how it went.</summary>
	/// <exception cref="InvalidOperationException">A middleware component did not call through, so nothing was replayed.</exception>
	private async Task<ReplayTrace> ReplayHistoryAsync(WorkflowWorkItem workItem, IReadOnlyList<WorkflowEvent> history, IServiceProvider? serviceProvider)
	{
		WorkflowReplayState replayed = new(history);
		ReplayTrace trace = new();

		// A definition of its own for every replay: a workflow may keep state in its fields.
		await RunBodyAsync(workItem, replayed, ResolveDefinition(replayed, serviceProvider), serviceProvider, trace).ConfigureAwait(false);

		return trace.Replayed ? trace : throw new InvalidOperationException("A middleware component did not run the replay.");
	}

	/// <summary>Rewrites a terminal execution's history into a fresh execution, stripping every task that stopped the run and its pairing schedule event.</summary>
	/// <remarks>
	/// Every event of the FULL history (not just this batch's new events) that survives is copied into a brand-new
	/// <see cref="WorkflowReplayState"/>. Stripped are the failures in <paramref name="stoppingTaskIds"/>, whatever
	/// their severity, with the records that scheduled them (see <see cref="FindFailuresToRunAgainAsync"/>), not every
	/// failure. A failure the workflow handled stays, so that replay takes the same
	/// path through whatever it did about it; so does an attempt it already retried after a delay, while the retried
	/// call gets its whole budget again: replaying the rewind record restarts every retry loop whose delays history
	/// numbers (<see cref="TimerCreatedRecord.RetryAttempt"/>). A failure handled by work that was then followed by the
	/// body's own failure, such as one compensated and rethrown, therefore leaves nothing to run again, and the new
	/// execution fails as the old one did. The entire surviving history becomes the new
	/// execution's seed (routed through <see cref="WorkflowNewExecution"/>
	/// exactly like a continue-as-new transition) — <paramref name="state"/> itself is left as
	/// the original, terminal execution's own record, unmodified beyond the marker/rewind events this batch
	/// already appended before this method runs. The <c>default:</c> branch below copies every unhandled event —
	/// including this batch's own <see cref="TurnStartedRecord"/> marker and the triggering
	/// <see cref="ExecutionRewoundRecord"/> itself — by reference into <paramref name="workflowMessages"/>'s
	/// seed, so the exact same <see cref="WorkflowEvent"/> instances end up in both
	/// <c>request.ReplayState.NewEvents</c> (the old, terminal execution) and
	/// <c>request.NewExecution.SeedState.NewEvents</c> (the new execution) — a deliberate choice, not
	/// an oversight: no record taken from history is changed after it is read (a turn record's global step results are
	/// set only on the record the running turn added, and one that loses some here is copied), so sharing
	/// the reference across two persisted histories is safe — it costs one allocation fewer per rewind and is
	/// pinned by <c>RewindAloneAtTerminalInstance_MintsNewExecutionAndSelfTriggerMessage</c>'s explicit
	/// <c>Assert.Same</c> checks. A rewound execution also inherits whatever non-terminal status marker survives
	/// the strip verbatim — most notably <see cref="ExecutionSuspendedRecord"/> is carried forward unchanged,
	/// so rewinding a suspended instance mints a new execution that itself starts
	/// <see cref="WorkflowStatus.Suspended"/>, not <see cref="WorkflowStatus.Running"/> — a genuinely surprising but
	/// correct outcome, pinned by <c>Rewind_SuspendedInstance_IsAllowed</c>. Such an execution gets no self-trigger:
	/// nothing may run before a resume, and a rewind message reaching an instance that is not running is read as
	/// another rewind request, which would repeat without end.
	/// <para>
	/// A task still outstanding is not issued again. Its result is addressed to the execution that asked, so the new
	/// start record lists that execution and reconciliation takes the result (DR-5).
	/// </para>
	/// <para>
	/// A queued timer is addressed to the execution that created it, so reconciliation drops it as stale once the
	/// rewind lands. Every timer history has not seen fire is therefore queued again for the new execution, at its
	/// original instant. That includes a timer that came due and was claimed with the rewind, as well as one the body
	/// has since canceled and a deadline since replaced: history cannot tell the last two apart, and their firing
	/// resolves nothing.
	/// </para>
	/// <para>
	/// An approval nobody decided or withdrew is asked for again, in place: the new execution's request keeps its task
	/// id and gets a new approval id and an expiry counted from the rewind, the checkpoint opens it and the old one is
	/// closed. A timeout counts as a failure: one that timed out is asked for again the same way, the timeout stripped,
	/// unless the workflow went on to record work the rewind keeps (see <see cref="FindTimeoutsToAskAgain"/>); the store
	/// already holds the old one as decided, so there is nothing to close. An approval granted or denied is a successful
	/// result and keeps its decision and reason, as a completed step keeps its result.
	/// </para>
	/// </remarks>
	private static WorkflowNewExecution TranslateRewind(WorkflowReplayState state, ExecutionRewoundRecord rewindMessage, HashSet<int> stoppingTaskIds, bool revivesFailed, List<WorkflowMessage> timerMessages, List<WorkflowMessage> workflowMessages, ApprovalChanges approvals)
	{
		string newExecutionId = Guid.NewGuid().ToString("N");
		WorkflowReplayState seedState = new();
		List<WorkflowMessage> childRewindMessages = [];
		WorkflowInstanceId rewoundInstance = new() { InstanceId = state.Instance!.InstanceId, ExecutionId = newExecutionId };
		DateTime rewoundAt = TurnTime(state);
		HashSet<string> unansweredApprovals = FindUnansweredApprovals(state).Select(requested => requested.ApprovalId).ToHashSet(StringComparer.Ordinal);
		HashSet<string> timedOutApprovals = FindTimeoutsToAskAgain(state.Events, stoppingTaskIds);

		// A global step result above every recorded task, removed ones included, reached nothing history keeps. Where a
		// failure is undone it may have been computed while handling that failure, so it is left to be computed again.
		bool dropsUnusedResults = revivesFailed || stoppingTaskIds.Count > 0 || timedOutApprovals.Count > 0;
		int lastRecordedTaskId = state.Events.Where(RewindFailureAnalysis.IsRecordedWork).Select(static recorded => recorded.EventId).DefaultIfEmpty(-1).Max();

		foreach (WorkflowEvent evt in state.Events)
		{
			switch (evt)
			{
				case StepScheduledRecord scheduled when stoppingTaskIds.Contains(scheduled.EventId):
					continue;

				case ApprovalRequestedRecord requested when unansweredApprovals.Contains(requested.ApprovalId) || timedOutApprovals.Contains(requested.ApprovalId):
					ApprovalRequestedRecord reissued = ReissueApproval(requested, rewoundAt);
					seedState.AddEvent(reissued);
					approvals.Opened.Add(DescribeApproval(rewoundInstance, reissued, rewoundAt));

					// A decided approval is complete in the store already: only an open one is left to close.
					if (unansweredApprovals.Contains(requested.ApprovalId))
					{
						approvals.Closed.Add(requested.ApprovalId);
					}

					continue;

				case ApprovalResolvedRecord resolved when timedOutApprovals.Contains(resolved.ApprovalId):
				case StepFailedRecord stepFailed when stoppingTaskIds.Contains(stepFailed.TaskScheduledId):
				case SubWorkflowFailedRecord subFailed when stoppingTaskIds.Contains(subFailed.TaskScheduledId):
				case ExecutionCompletedRecord:
					continue;

				case TurnStartedRecord { GlobalResults: not null } turn when dropsUnusedResults:
					seedState.AddEvent(KeepResultsUpTo(turn, lastRecordedTaskId));
					continue;

				case ExecutionStartedRecord started:
					seedState.AddEvent(CloneStartedForRewind(started, newExecutionId, rewindMessage.ParentExecutionId, rewindMessage.TraceParent, rewindMessage.TraceState));
					continue;

				case SubWorkflowCreatedRecord subCreated when stoppingTaskIds.Contains(subCreated.EventId):
					seedState.AddEvent(subCreated);
					childRewindMessages.Add(new WorkflowMessage
					{
						// The child's rewind inherits the request's context, so rewinding a parent shows up as one
						// trace covering the parent and every child it revived. This record DOES reach the child's
						// history — DR-3 does not trip on a rewind arriving alone, DR-5 is skipped because the
						// message carries no execution id, and DR-6 does not trip at a terminal child.
						Event = new ExecutionRewoundRecord
						{
							EventId = -1,
							Reason = rewindMessage.Reason,
							ParentExecutionId = newExecutionId,
							InstanceId = subCreated.InstanceId,
							TraceParent = rewindMessage.TraceParent,
							TraceState = rewindMessage.TraceState,
						},
						Instance = new WorkflowInstanceId { InstanceId = subCreated.InstanceId! },
					});
					continue;

				default:
					seedState.AddEvent(evt);
					continue;
			}
		}

		seedState.AddEvent(new TurnCompletedRecord { EventId = -1 });

		if (childRewindMessages.Count == 0 && seedState.Status != WorkflowStatus.Suspended)
		{
			// No sub-workflow is run again — this instance is a terminal leaf. A "dummy" self
			// message (never added to history — DR-6 already consumes an ExecutionRewound arriving while Running)
			// is the only thing that actually reruns the freshly-seeded execution. A suspended one is left for a
			// resume to wake: DR-6 would not consume the message there.
			childRewindMessages.Add(new WorkflowMessage
			{
				Event = new ExecutionRewoundRecord { EventId = -1, Reason = string.Empty },
				Instance = new WorkflowInstanceId { InstanceId = state.Instance!.InstanceId, ExecutionId = newExecutionId },
			});
		}

		workflowMessages.AddRange(childRewindMessages);

		HashSet<int> firedTimerIds = [.. state.Events.OfType<TimerFiredRecord>().Select(fired => fired.TimerId)];
		timerMessages.AddRange(state.Events
			.OfType<TimerCreatedRecord>()
			.Where(created => !firedTimerIds.Contains(created.EventId))
			.Select(created => new WorkflowMessage
			{
				Event = new TimerFiredRecord { EventId = -1, TimerId = created.EventId, FireAt = created.FireAt },
				Instance = rewoundInstance,
			}));

		return new WorkflowNewExecution { NewExecutionId = newExecutionId, SeedState = seedState, Reason = WorkflowNewExecutionReason.Rewind };
	}

	/// <summary>Gets a turn record without the global step results above <paramref name="lastTaskId"/>.</summary>
	/// <returns><paramref name="turn"/> itself when it loses none, else a copy: the record is the old execution's too.</returns>
	private static TurnStartedRecord KeepResultsUpTo(TurnStartedRecord turn, int lastTaskId)
	{
		List<GlobalStepResult> kept = [.. turn.GlobalResults!.Where(result => result.TaskId <= lastTaskId)];

		return kept.Count == turn.GlobalResults!.Count
			? turn
			: new TurnStartedRecord
			{
				EventId = turn.EventId,
				Timestamp = turn.Timestamp,
				IsPlayed = turn.IsPlayed,
				GlobalResults = kept.Count == 0 ? null : kept,
			};
	}

	/// <summary>Finds the failed steps and sub-workflows the workflow went on to attempt again after a delay.</summary>
	/// <remarks>
	/// A retry loop answers a failure with a delay timer, recorded by the turn that processes the failure, and makes
	/// the next attempt once it fires. Rewinding such an attempt away would leave its delay in history with nothing to
	/// produce it, so replay would reject the new execution; kept, it replays as it happened and only the attempt
	/// nothing followed is run again. A delay records the attempt it follows
	/// (<see cref="TimerCreatedRecord.RetryAttempt"/>); one recorded without that looks like any plain timer, so the
	/// shape is all there is to go by (see <see cref="FindDelayedFailures"/>). The next attempt is a task scheduled
	/// after the delay that calls the same thing, whatever its input — or, since one attempt can schedule several steps
	/// and fail at a different one each time, a step recorded as the following attempt. Sub-workflows record no attempt
	/// number.
	/// </remarks>
	private static HashSet<int> FindRetriedTaskIds(IReadOnlyList<WorkflowEvent> history)
	{
		Dictionary<int, ScheduledCall> calls = [];
		List<int> failedThisTurn = [];
		List<int> undelayed = [];
		Dictionary<int, int[]> delayedByTimer = [];
		List<int> delayOver = [];
		HashSet<int> retried = [];

		foreach (WorkflowEvent evt in InReplayOrder(history))
		{
			switch (evt)
			{
				case TurnStartedRecord:
					failedThisTurn.Clear();
					break;

				case StepFailedRecord stepFailed:
					failedThisTurn.Add(stepFailed.TaskScheduledId);
					undelayed.Add(stepFailed.TaskScheduledId);
					break;

				case SubWorkflowFailedRecord subFailed:
					failedThisTurn.Add(subFailed.TaskScheduledId);
					undelayed.Add(subFailed.TaskScheduledId);
					break;

				case TimerCreatedRecord { EventName: null, IsExecutionDeadline: false } timer:
					int[] failures = FindDelayedFailures(timer, failedThisTurn, undelayed, calls);
					if (failures.Length > 0)
					{
						delayedByTimer[timer.EventId] = failures;
						undelayed.RemoveAll(taskId => Array.IndexOf(failures, taskId) >= 0);
					}

					break;

				case TimerFiredRecord fired when delayedByTimer.Remove(fired.TimerId, out int[]? delayed):
					delayOver.AddRange(delayed);
					break;

				case StepScheduledRecord step:
					ScheduledCall stepCall = new(IsSubWorkflow: false, step.Name, step.Version, step.Input, step.Attempt);
					calls[step.EventId] = stepCall;
					ClaimRetried(step.EventId, stepCall, calls, delayOver, retried);
					break;

				case SubWorkflowCreatedRecord sub:
					ScheduledCall subCall = new(IsSubWorkflow: true, sub.Name, sub.Version, sub.Input, Attempt: null);
					calls[sub.EventId] = subCall;
					ClaimRetried(sub.EventId, subCall, calls, delayOver, retried);
					break;
			}
		}

		return retried;
	}

	/// <summary>Finds the failures a timer may be the retry delay for.</summary>
	/// <remarks>
	/// Those of its own turn. A delay that numbers its attempt also takes the failed steps of that attempt from earlier
	/// turns: one attempt can run several steps and see their results turns apart, and the delay follows the last.
	/// </remarks>
	private static int[] FindDelayedFailures(TimerCreatedRecord timer, List<int> failedThisTurn, List<int> undelayed, Dictionary<int, ScheduledCall> calls)
		=> timer.RetryAttempt is { } attempt
			? [.. failedThisTurn, .. undelayed.Where(id => !failedThisTurn.Contains(id) && calls.TryGetValue(id, out ScheduledCall? call) && call.Attempt == attempt)]
			: [.. failedThisTurn];

	/// <summary>Marks as retried the one failed task, if any, that a newly scheduled task is the next attempt of.</summary>
	private static void ClaimRetried(int taskId, ScheduledCall next, Dictionary<int, ScheduledCall> calls, List<int> delayOver, HashSet<int> retried)
	{
		// Never itself: a failed replay can record a task a second time under the id it already had.
		bool Matches(int failedId, Func<ScheduledCall, bool> isPreviousAttempt)
			=> failedId != taskId && calls.TryGetValue(failedId, out ScheduledCall? failed) && isPreviousAttempt(failed);

		// The closest match first: the same call, the same target with another input, then the attempt before this one.
		int index = delayOver.FindIndex(id => Matches(id, failed => failed == next with { Attempt = failed.Attempt }));
		if (index < 0)
		{
			index = delayOver.FindIndex(id => Matches(id, failed => failed == next with { Attempt = failed.Attempt, Input = failed.Input }));
		}

		if (index < 0 && next.Attempt is { } attempt)
		{
			index = delayOver.FindIndex(id => Matches(id, failed => failed.Attempt == attempt - 1));
		}

		if (index >= 0)
		{
			retried.Add(delayOver[index]);
			delayOver.RemoveAt(index);
		}
	}

	/// <summary>Orders a history the way replay applies it: what arrives while the execution is suspended applies at the resume.</summary>
	private static IEnumerable<WorkflowEvent> InReplayOrder(IReadOnlyList<WorkflowEvent> history)
	{
		List<WorkflowEvent>? held = null;
		foreach (WorkflowEvent evt in history)
		{
			if (evt is ExecutionSuspendedRecord)
			{
				held ??= [];
			}
			else if (held is null || evt is TurnStartedRecord)
			{
				yield return evt;
			}
			else if (evt is ExecutionResumedRecord)
			{
				foreach (WorkflowEvent arrived in held)
				{
					yield return arrived;
				}

				held = null;
			}
			else
			{
				held.Add(evt);
			}
		}
	}

	/// <summary>Copies a terminal execution's start record into the fresh execution a rewind mints.</summary>
	/// <remarks>
	/// The trace context is <strong>re-rooted from the rewind request</strong>, not copied from
	/// <paramref name="started"/>. Carrying the original forward would parent every post-rewind turn onto a span
	/// that ended before anyone asked for the rewind, and would make the context the client stamped at
	/// <c>RewindAsync</c> the parent of nothing. Falls back to the original only when the rewind carries none, so a
	/// rewind requested outside a trace still keeps whatever lineage the instance had.
	/// <para>
	/// Hand-listed property-by-property because <see cref="ExecutionStartedRecord"/> is a sealed class rather than
	/// a record — there is no <c>with</c> to make the copy total, so a property added to that type and not added
	/// here is dropped silently, with no compiler warning.
	/// </para>
	/// </remarks>
	private static ExecutionStartedRecord CloneStartedForRewind(ExecutionStartedRecord started, string newExecutionId, string? parentExecutionId, string? rewindTraceParent, string? rewindTraceState)
	{
		ParentWorkflowInfo? newParent = started.Parent;
		if (!string.IsNullOrWhiteSpace(parentExecutionId) && newParent is not null)
		{
			newParent = newParent with { Instance = newParent.Instance with { ExecutionId = parentExecutionId } };
		}

		return new ExecutionStartedRecord
		{
			EventId = started.EventId,
			Input = started.Input,
			Name = started.Name,
			Version = started.Version,
			Instance = started.Instance! with { ExecutionId = newExecutionId },
			Parent = newParent,
			Tags = started.Tags,
			ScheduledStartTime = started.ScheduledStartTime,
			Deadline = started.Deadline,
			TraceParent = rewindTraceParent ?? started.TraceParent,
			TraceState = rewindTraceParent is null ? started.TraceState : rewindTraceState,

			// Appended, never replaced: work asked for by any of them can still be outstanding.
			RewoundFromExecutionIds = [.. started.RewoundFromExecutionIds ?? [], started.Instance!.ExecutionId!],
			RerunFromExecutionIds = started.RerunFromExecutionIds,

			// So that a step run again receives the identifiers it was given the first time.
			GuidSeed = started.GuidSeed ?? started.Instance!.ExecutionId,
			IsHidden = started.IsHidden,
		};
	}

	/// <summary>Copies a finished execution's start record into the execution that runs it again from a task.</summary>
	/// <remarks>
	/// Hand-listed for the reason given on <see cref="CloneStartedForRewind"/>. The trace context is re-rooted from the
	/// request. <see cref="ExecutionStartedRecord.RewoundFromExecutionIds"/> is deliberately dropped: see
	/// <see cref="PrepareRerunAsync"/>.
	/// </remarks>
	private static ExecutionStartedRecord CloneStartedForRerun(ExecutionStartedRecord started, string newExecutionId, ExecutionRerunRecord request)
		=> new()
		{
			EventId = started.EventId,
			Input = started.Input,
			Name = started.Name,
			Version = started.Version,
			Instance = started.Instance! with { ExecutionId = newExecutionId },
			Parent = started.Parent,
			Tags = started.Tags,
			ScheduledStartTime = started.ScheduledStartTime,
			Deadline = started.Deadline,
			TraceParent = request.TraceParent ?? started.TraceParent,
			TraceState = request.TraceParent is null ? started.TraceState : request.TraceState,
			RerunFromExecutionIds = [.. started.RerunFromExecutionIds ?? [], .. started.RewoundFromExecutionIds ?? [], started.Instance!.ExecutionId!],
			GuidSeed = started.GuidSeed ?? started.Instance!.ExecutionId,
			IsHidden = started.IsHidden,
		};

	private static IReadOnlyDictionary<string, string>? MergeTags(IReadOnlyDictionary<string, string>? actionTags, IReadOnlyDictionary<string, string>? inheritedTags)
	{
		if (actionTags is null)
		{
			return inheritedTags;
		}

		if (inheritedTags is null)
		{
			return actionTags;
		}

		Dictionary<string, string> merged = new(inheritedTags, StringComparer.Ordinal);
		foreach (KeyValuePair<string, string> pair in actionTags)
		{
			merged[pair.Key] = pair.Value;
		}

		return merged;
	}

	/// <summary>What a scheduled step or sub-workflow called, and which retry attempt recorded it.</summary>
	private sealed record ScheduledCall(bool IsSubWorkflow, string? Name, string? Version, string? Input, int? Attempt);

	/// <summary>What preparing a run again from a task produced: why it is refused, or what its first turn commits.</summary>
	private sealed class RerunTurn
	{
		/// <summary>Gets why the request is refused, or <see langword="null"/> if it is not.</summary>
		public WorkflowRerunRefusal? Refusal { get; init; }

		/// <summary>Gets the refusal in words.</summary>
		public string Detail { get; init; } = string.Empty;

		/// <summary>Gets or sets the execution to start.</summary>
		public WorkflowNewExecution? NewExecution { get; set; }

		/// <summary>Gets the status the workflow published.</summary>
		public string? CustomStatus { get; init; }

		/// <summary>Gets the names of the events the new execution's first turn leaves it waiting for.</summary>
		public IReadOnlyList<string>? PendingEvents { get; init; }

		/// <summary>Gets what the new execution's first turn logged, or <see langword="null"/> when nothing is kept.</summary>
		public WorkflowTurnLogBuffer? Logs { get; init; }

		/// <summary>Gets the steps to queue.</summary>
		public List<WorkflowMessage> StepMessages { get; } = [];

		/// <summary>Gets the timers to queue.</summary>
		public List<WorkflowMessage> TimerMessages { get; } = [];

		/// <summary>Gets the messages for other instances.</summary>
		public List<WorkflowMessage> WorkflowMessages { get; } = [];

		/// <summary>Gets the approvals to open and close.</summary>
		public ApprovalChanges Approvals { get; } = new();

		/// <summary>Builds a refusal.</summary>
		/// <param name="refusal">Why the request is refused.</param>
		/// <param name="detail">The refusal in words.</param>
		/// <returns>The refusal.</returns>
		public static RerunTurn Refused(WorkflowRerunRefusal refusal, string detail) => new() { Refusal = refusal, Detail = detail };
	}

	/// <summary>The approvals one batch opens and closes.</summary>
	private sealed class ApprovalChanges
	{
		/// <summary>Gets the approvals to open.</summary>
		public List<WorkflowApprovalRequest> Opened { get; } = [];

		/// <summary>Gets the ids of the approvals to close without a decision.</summary>
		public List<string> Closed { get; } = [];
	}
}
