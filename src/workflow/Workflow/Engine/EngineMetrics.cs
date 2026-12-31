// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Limits;

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Every metric the engine emits, as one instrument set per <see cref="Meter"/>.
/// </summary>
/// <remarks>
/// One file rather than a set of instruments per type, so the emitted names — dashboard-visible contract an
/// operator alerts on — are visible in one place and stay collision-free. Named for
/// <see cref="EngineLog"/>, whose role this mirrors on the metrics side.
/// <para>
/// <strong>Cardinality rule: an instance id or an execution id is never a tag.</strong> Neither is
/// bounded, and a metrics backend keeps one time series per distinct tag combination forever. This is the
/// solution-wide rule, stated in <c>docs/dev/code-standards.md</c> and enforced by
/// <c>TelemetryCardinalityRuleTests</c>.
/// </para>
/// <para>
/// The workflow- and step-name tags obey the same rule one level down: a name only becomes a tag once the
/// registration catalog has <em>resolved</em> it, so the tag's value set is bounded by what the worker registered.
/// Every pre-resolution branch — a discarded batch, a rewind, an unregistered step — tags
/// <see cref="UNRESOLVED_NAME"/> instead. Without that, an unresolvable name (a free-form caller string) would mint
/// a permanent new series, and because its work item is abandoned and refetched the series would keep receiving
/// points forever.
/// </para>
/// <para>
/// One instrument set per meter, cached in a <see cref="ConditionalWeakTable{TKey, TValue}"/>: a dispatcher and
/// the pump it owns both reach for metrics on the same meter, and two sets would publish duplicate same-named
/// instruments to every listener. The cached value is a <see cref="Lazy{T}"/> with
/// <see cref="LazyThreadSafetyMode.ExecutionAndPublication"/> because the table runs its factory outside its own
/// lock, so a concurrent first touch could otherwise build — and publish — two full sets and keep only one.
/// </para>
/// <para>
/// Durations are milliseconds, matching the solution's only other duration histograms
/// (<c>step.db.execute.*.duration</c>). OpenTelemetry's semantic conventions prefer seconds; the OTel
/// conventions are followed for tracing only, so consistency within this repo wins here. Do not "fix" this to seconds without
/// changing the existing instruments too.
/// </para>
/// </remarks>
internal sealed class EngineMetrics
{
	// ---- Tag keys. Namespaced, matching the solution's existing `db.provider` dotted-key convention. ----

	/// <summary>Tags a measurement with the name of the dispatcher that produced it.</summary>
	internal const string DISPATCHER_TAG = "workflow.dispatcher";

	/// <summary>Tags a measurement with how the operation it describes ended.</summary>
	internal const string OUTCOME_TAG = "workflow.outcome";

	/// <summary>Tags a measurement with the registered workflow name.</summary>
	internal const string WORKFLOW_NAME_TAG = "workflow.name";

	/// <summary>Tags a measurement with the registered step name.</summary>
	internal const string STEP_NAME_TAG = "workflow.step.name";

	/// <summary>Tags an entity measurement with the entity's registered name.</summary>
	/// <remarks>
	/// <strong>The name only — never the key, and never the operation.</strong> A name comes from a
	/// registration and is bounded by the deployment; a key is caller-chosen and unbounded by construction (one
	/// per customer, per order, per tenant), which is precisely the series explosion the cardinality rule at the
	/// top of this file exists to prevent. Operation names are caller strings too, with no catalog to resolve
	/// them against, so they are left off for the same reason.
	/// </remarks>
	internal const string ENTITY_NAME_TAG = "workflow.entity.name";

	/// <summary>Tags a dispatched message with which queue it was written to.</summary>
	internal const string MESSAGE_KIND_TAG = "workflow.message.kind";

	/// <summary>Tags the instance-count gauge with the status being counted.</summary>
	/// <remarks>
	/// A bounded enum (<see cref="WorkflowStatus"/>, eight values), unlike every other identifier this file
	/// forbids as a tag — the cardinality rule above is about unbounded values, not tags in general.
	/// </remarks>
	internal const string STATUS_TAG = "workflow.status";

	/// <summary>Tags a limit measurement with the name of the limit, never with a limit key or a fairness key.</summary>
	internal const string LIMIT_NAME_TAG = "workflow.limit.name";

	/// <summary>Tags a limit measurement with whether the hub defines the limit.</summary>
	internal const string LIMIT_DEFINED_TAG = "workflow.limit.defined";

	/// <summary>Tags a measurement with the task hub it was read from.</summary>
	internal const string HUB_NAME_TAG = "workflow.hub.name";

	/// <summary>The value used wherever a name has not been resolved against the registration catalog.</summary>
	internal const string UNRESOLVED_NAME = "<unresolved>";

	// ---- Fetch outcomes. ----

	/// <summary>A fetch that returned a work item.</summary>
	internal const string FETCH_CLAIMED = "claimed";

	/// <summary>A fetch that found no work.</summary>
	internal const string FETCH_EMPTY = "empty";

	/// <summary>A fetch cut short by shutdown, which is neither an idle poll nor a failure.</summary>
	internal const string FETCH_CANCELED = "canceled";

	/// <summary>A fetch that threw.</summary>
	internal const string FETCH_FAILED = "failed";

	// ---- Turn outcomes: one per workflow-body generation, plus one per body-less batch disposition. ----

	/// <summary>The generation ran and is waiting on something — it produced no completion action.</summary>
	internal const string TURN_RUNNING = "running";

	/// <summary>The generation completed the workflow successfully.</summary>
	internal const string TURN_COMPLETED = "completed";

	/// <summary>The generation failed the workflow, including when the continue-as-new chain cap ended it.</summary>
	internal const string TURN_FAILED = "failed";

	/// <summary>The generation ended in an explicit termination.</summary>
	internal const string TURN_TERMINATED = "terminated";

	/// <summary>The generation ended in a cancellation.</summary>
	internal const string TURN_CANCELED = "canceled";

	/// <summary>The generation ended with the instance suspended.</summary>
	internal const string TURN_SUSPENDED = "suspended";

	/// <summary>The generation ended with the instance not yet started.</summary>
	internal const string TURN_PENDING = "pending";

	/// <summary>The generation transitioned into a new one via continue-as-new.</summary>
	internal const string TURN_CONTINUED_AS_NEW = "continued_as_new";

	/// <summary>The batch rewound a terminal execution into a fresh one; no workflow body ran.</summary>
	internal const string TURN_REWOUND = "rewound";

	/// <summary>The batch ran a finished execution again from one of its tasks, in a new execution.</summary>
	internal const string TURN_RERUN = "rerun";

	/// <summary>Reconciliation dropped the whole batch; no workflow body ran.</summary>
	internal const string TURN_DISCARDED = "discarded";

	// ---- Step outcomes. ----

	/// <summary>The step returned a result.</summary>
	internal const string STEP_COMPLETED = "completed";

	/// <summary>The step threw an exception it did not describe.</summary>
	internal const string STEP_FAILED = "failed";

	/// <summary>The step threw a <see cref="Exceptions.StepFailureException"/> — a failure it deliberately described.</summary>
	internal const string STEP_DECLARED_FAILURE = "declared_failure";

	/// <summary>The step name is not registered with this dispatcher.</summary>
	internal const string STEP_UNRESOLVED = "unresolved";

	/// <summary>A middleware component returned without calling through, so the step body never ran.</summary>
	internal const string STEP_SHORT_CIRCUITED = "short_circuited";

	/// <summary>The dispatch produced no response at all — the work was aborted, or an exception escaped the pipeline.</summary>
	internal const string STEP_ABORTED = "aborted";

	/// <summary>The step exceeded its own <see cref="Command.ScheduleStepAction.AttemptTimeout"/> and was failed as timed out.</summary>
	internal const string STEP_TIMED_OUT = "timed_out";

	/// <summary>Outcome for an entity batch that applied its operations and rotated the execution.</summary>
	internal const string ENTITY_BATCH_COMMITTED = "committed";

	/// <summary>Outcome for an entity batch consumed without being applied — an unresolvable name, a malformed id, or a definition that could not be constructed.</summary>
	internal const string ENTITY_BATCH_PARKED = "parked";

	/// <summary>Outcome for an operation that committed its state change.</summary>
	internal const string ENTITY_OPERATION_COMPLETED = "completed";

	/// <summary>Outcome for an operation that reported a failure and left the state untouched.</summary>
	internal const string ENTITY_OPERATION_FAILED = "failed";

	/// <summary>Outcome for an operation that threw out of the definition rather than reporting a failure.</summary>
	internal const string ENTITY_OPERATION_THREW = "threw";

	// ---- Lock-renewal outcomes. ----

	/// <summary>A renewal attempt that extended the lease.</summary>
	internal const string RENEWAL_RENEWED = "renewed";

	/// <summary>A renewal attempt that threw; the loop retries until the lease lapses.</summary>
	internal const string RENEWAL_FAILED = "failed";

	/// <summary>A renewal attempt that concluded the lease is genuinely lost — a declared <c>LeaseLostException</c>, or a failure recurring past the lock's own expiry. The loop stops rather than retrying.</summary>
	internal const string RENEWAL_LOST = "lost";

	// ---- Schedule round outcomes. ----

	/// <summary>A round that was planned and applied.</summary>
	internal const string SCHEDULE_ROUND_COMPLETED = "completed";

	/// <summary>A round of a schedule that could not be evaluated, applied with the reason.</summary>
	internal const string SCHEDULE_ROUND_EVALUATION_FAILED = "evaluation_failed";

	/// <summary>A round the store did not apply, because the schedule was changed or claimed again meanwhile.</summary>
	internal const string SCHEDULE_ROUND_LEASE_LOST = "lease_lost";

	/// <summary>A claim of a due schedule or the completion of a round that threw.</summary>
	internal const string SCHEDULE_ROUND_STORE_FAILED = "store_failed";

	// ---- Schedule start outcomes. ----

	/// <summary>A start whose instance the store created.</summary>
	internal const string SCHEDULE_START_CREATED = "created";

	/// <summary>A start whose instance the schedule had already, which counts as started.</summary>
	internal const string SCHEDULE_START_ALREADY_STARTED = "already_started";

	/// <summary>A start that started nothing, because another instance holds its id.</summary>
	internal const string SCHEDULE_START_TAKEN_BY_ANOTHER = "taken_by_another";

	// ---- Message kinds. ----

	/// <summary>A message written to the step queue.</summary>
	internal const string MESSAGE_KIND_STEP = "step";

	/// <summary>A message written to the timer queue.</summary>
	internal const string MESSAGE_KIND_TIMER = "timer";

	/// <summary>A message written to the workflow queue.</summary>
	internal const string MESSAGE_KIND_WORKFLOW = "workflow";

	private static readonly ConditionalWeakTable<Meter, Lazy<EngineMetrics>> _cache = [];

	private readonly Histogram<double> _fetchDuration;
	private readonly UpDownCounter<long> _activeWorkItems;
	private readonly Counter<long> _abandonedWorkItems;
	private readonly Counter<long> _poisonedWorkItems;
	private readonly Counter<long> _turnCount;
	private readonly Histogram<double> _turnDuration;
	private readonly Counter<long> _stepCount;
	private readonly Counter<long> _globalStepCount;
	private readonly Histogram<double> _stepDuration;
	private readonly Counter<long> _dispatchedMessages;
	private readonly Counter<long> _lockRenewals;
	private readonly Counter<long> _entityBatchCount;
	private readonly Histogram<double> _entityBatchDuration;
	private readonly Counter<long> _entityOperationCount;
	private readonly Counter<long> _cleanupPurgedEntries;
	private readonly UpDownCounter<long> _cleanupActive;
	private readonly Counter<long> _scheduleRounds;
	private readonly Counter<long> _scheduleStarts;
	private readonly Counter<long> _scheduleSkipped;
	private readonly Counter<long> _scheduleMissed;
	private readonly ConcurrentDictionary<WorkflowStatus, long> _instanceCountsByStatus = new();

	private readonly ConcurrentDictionary<string, LimitSteps[]> _limitStepsByHub = new(StringComparer.Ordinal);

	private EngineMetrics(Meter meter)
	{
		_fetchDuration = meter.CreateHistogram<double>("workflow.engine.work_item.fetch.duration", "ms");
		_activeWorkItems = meter.CreateUpDownCounter<long>("workflow.engine.work_item.active");
		_abandonedWorkItems = meter.CreateCounter<long>("workflow.engine.work_item.abandoned");
		_poisonedWorkItems = meter.CreateCounter<long>("workflow.engine.work_item.poisoned");
		_turnCount = meter.CreateCounter<long>("workflow.engine.turn.count");
		_turnDuration = meter.CreateHistogram<double>("workflow.engine.turn.duration", "ms");
		_stepCount = meter.CreateCounter<long>("workflow.engine.step.count");
		_stepDuration = meter.CreateHistogram<double>("workflow.engine.step.duration", "ms");
		_globalStepCount = meter.CreateCounter<long>("workflow.engine.global_step.count");
		_dispatchedMessages = meter.CreateCounter<long>("workflow.engine.message.dispatched");
		_lockRenewals = meter.CreateCounter<long>("workflow.engine.lock.renewal.count");
		_entityBatchCount = meter.CreateCounter<long>("workflow.engine.entity.batch.count");
		_entityBatchDuration = meter.CreateHistogram<double>("workflow.engine.entity.batch.duration", "ms");
		_entityOperationCount = meter.CreateCounter<long>("workflow.engine.entity.operation.count");
		_cleanupPurgedEntries = meter.CreateCounter<long>("workflow.cleanup.purged_entries");
		_cleanupActive = meter.CreateUpDownCounter<long>("workflow.cleanup.active");
		_scheduleRounds = meter.CreateCounter<long>("workflow.engine.schedule.round.count");
		_scheduleStarts = meter.CreateCounter<long>("workflow.engine.schedule.start.count");
		_scheduleSkipped = meter.CreateCounter<long>("workflow.engine.schedule.skipped.count");
		_scheduleMissed = meter.CreateCounter<long>("workflow.engine.schedule.missed.count");

		// Pull-based, not pushed: the SDK's own collection cycle decides how often this is sampled, so nothing
		// here owns a timer. UpdateInstanceCounts is what keeps the observed values current — see its own remarks
		// for who calls it and why a synchronous callback cannot query the store directly.
		meter.CreateObservableGauge("workflow.engine.instances.by_status", ObserveInstanceCounts);
		meter.CreateObservableGauge("workflow.engine.limit.step.waiting", () => ObserveLimitSteps(static steps => steps.Waiting));
		meter.CreateObservableGauge("workflow.engine.limit.step.admitted", () => ObserveLimitSteps(static steps => steps.Admitted));
	}

	/// <summary>Gets the one instrument set belonging to a meter, creating it on first use.</summary>
	/// <param name="meter">The meter the engine publishes to.</param>
	/// <returns>The instrument set for <paramref name="meter"/>; the same instance on every later call.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="meter"/> is <see langword="null"/>.</exception>
	internal static EngineMetrics For(Meter meter)
	{
		ArgumentNullException.ThrowIfNull(meter);

		return _cache.GetValue(
			meter,
			static key => new Lazy<EngineMetrics>(() => new EngineMetrics(key), LazyThreadSafetyMode.ExecutionAndPublication)).Value;
	}

	/// <summary>Records how long one fetch took and how it ended.</summary>
	/// <param name="dispatcher">The pump's name.</param>
	/// <param name="outcome">One of <see cref="FETCH_CLAIMED"/>, <see cref="FETCH_EMPTY"/>, <see cref="FETCH_CANCELED"/> or <see cref="FETCH_FAILED"/>.</param>
	/// <param name="elapsed">How long the fetch delegate ran, excluding the wait for a concurrency slot.</param>
	internal void RecordFetch(string dispatcher, string outcome, TimeSpan elapsed)
	{
		TagList tags = [new(DISPATCHER_TAG, dispatcher), new(OUTCOME_TAG, outcome)];
		_fetchDuration.Record(elapsed.TotalMilliseconds, tags);
	}

	/// <summary>Records that a work item has been handed to processing.</summary>
	/// <param name="dispatcher">The pump's name.</param>
	/// <remarks>Must stay immediately adjacent to the pump's own in-flight counter, and paired with <see cref="WorkItemFinished"/> in a <c>finally</c>, or the gauge drifts away from reality and never recovers.</remarks>
	internal void WorkItemStarted(string dispatcher) => _activeWorkItems.Add(1, new KeyValuePair<string, object?>(DISPATCHER_TAG, dispatcher));

	/// <summary>Records that a work item has finished processing, however it ended.</summary>
	/// <param name="dispatcher">The pump's name.</param>
	internal void WorkItemFinished(string dispatcher) => _activeWorkItems.Add(-1, new KeyValuePair<string, object?>(DISPATCHER_TAG, dispatcher));

	/// <summary>Records that a work item was abandoned rather than acknowledged, so it will be redelivered.</summary>
	/// <param name="dispatcher">The name of the pump or dispatcher that abandoned it.</param>
	/// <remarks>
	/// Emitted from two mutually exclusive places: the pump, when processing threw, and
	/// <see cref="StepDispatcher"/>, which handles <see cref="Exceptions.WorkAbortedException"/> itself and
	/// therefore never lets the pump see it. Widening either handler without checking the other would turn that
	/// exclusivity into a double count.
	/// </remarks>
	internal void WorkItemAbandoned(string dispatcher) => _abandonedWorkItems.Add(1, new KeyValuePair<string, object?>(DISPATCHER_TAG, dispatcher));

	/// <summary>Records that a work item was failed outright after exceeding its configured maximum delivery attempts, rather than being retried again.</summary>
	/// <param name="dispatcher">The name of the pump, dispatcher or binding that gave up on it.</param>
	/// <remarks>Tagged by dispatcher only — not by outcome or reason — so this stays a simple, cheap-to-alert-on "poisoning is happening" signal rather than a second, overlapping outcome taxonomy.</remarks>
	internal void WorkItemPoisoned(string dispatcher) => _poisonedWorkItems.Add(1, new KeyValuePair<string, object?>(DISPATCHER_TAG, dispatcher));

	/// <summary>Records one workflow turn — a single generation of the workflow body, or a batch that ran none.</summary>
	/// <param name="workflowName">The catalog-resolved workflow name, or <see cref="UNRESOLVED_NAME"/> if it has not been resolved.</param>
	/// <param name="outcome">One of the <c>TURN_*</c> values.</param>
	/// <param name="elapsed">How long the generation took, or the batch for a body-less disposition.</param>
	/// <remarks>
	/// Per generation rather than per dispatched batch, for the same reason user middleware runs per generation: a
	/// chained continue-as-new executes genuinely new generations, and a metric that saw only the first would
	/// silently under-report the rest.
	/// </remarks>
	internal void RecordTurn(string workflowName, string outcome, TimeSpan elapsed)
	{
		TagList tags = [new(WORKFLOW_NAME_TAG, workflowName), new(OUTCOME_TAG, outcome)];
		_turnCount.Add(1, tags);
		_turnDuration.Record(elapsed.TotalMilliseconds, tags);
	}

	/// <summary>Records one step dispatch.</summary>
	/// <param name="stepName">The catalog-resolved step name, or <see cref="UNRESOLVED_NAME"/> if it has not been resolved.</param>
	/// <param name="outcome">One of the <c>STEP_*</c> values.</param>
	/// <param name="elapsed">How long the dispatch took, middleware included.</param>
	internal void RecordStep(string stepName, string outcome, TimeSpan elapsed)
	{
		TagList tags = [new(STEP_NAME_TAG, stepName), new(OUTCOME_TAG, outcome)];
		_stepCount.Add(1, tags);
		_stepDuration.Record(elapsed.TotalMilliseconds, tags);
	}

	/// <summary>Counts one global step result a workflow turn computed.</summary>
	/// <param name="workflowName">The workflow's name.</param>
	/// <param name="stepName">The global step's name, one of the few the engine has. The name of the call is not recorded.</param>
	/// <remarks>A counter of its own: a global step is computed inside the turn and is not among the dispatched steps.</remarks>
	internal void RecordGlobalStep(string workflowName, string stepName)
	{
		TagList tags = [new(WORKFLOW_NAME_TAG, workflowName), new(STEP_NAME_TAG, stepName)];
		_globalStepCount.Add(1, tags);
	}

	/// <summary>Records the messages one checkpoint dispatched, by queue.</summary>
	/// <param name="stepMessages">How many step messages the checkpoint carries.</param>
	/// <param name="timerMessages">How many timer messages the checkpoint carries.</param>
	/// <param name="workflowMessages">How many workflow messages the checkpoint carries.</param>
	/// <remarks>Called from the single checkpoint choke point, so the rewind path — whose messages live in their own list — is counted too.</remarks>
	internal void RecordDispatchedMessages(int stepMessages, int timerMessages, int workflowMessages)
	{
		AddMessages(stepMessages, MESSAGE_KIND_STEP);
		AddMessages(timerMessages, MESSAGE_KIND_TIMER);
		AddMessages(workflowMessages, MESSAGE_KIND_WORKFLOW);
	}

	/// <summary>Records one dispatched entity batch.</summary>
	/// <param name="entityName">The entity's registered name, or <see cref="UNRESOLVED_NAME"/> when the id could not be parsed.</param>
	/// <param name="outcome">Either <see cref="ENTITY_BATCH_COMMITTED"/> or <see cref="ENTITY_BATCH_PARKED"/>.</param>
	/// <param name="elapsed">How long the whole batch took, every operation included.</param>
	/// <remarks>Per batch rather than per operation, because a batch is what holds one lease and commits as one transaction — it is the unit whose duration an operator compares against the lease.</remarks>
	internal void RecordEntityBatch(string entityName, string outcome, TimeSpan elapsed)
	{
		TagList tags = [new(ENTITY_NAME_TAG, entityName), new(OUTCOME_TAG, outcome)];
		_entityBatchCount.Add(1, tags);
		_entityBatchDuration.Record(elapsed.TotalMilliseconds, tags);
	}

	/// <summary>Records one entity operation.</summary>
	/// <param name="entityName">The entity's registered name.</param>
	/// <param name="outcome">One of the <c>ENTITY_OPERATION_*</c> values.</param>
	/// <remarks>Counted but not timed: an operation is a synchronous fold step inside a batch that is already timed, so a second duration series would cost cardinality for a number the batch histogram already bounds.</remarks>
	internal void RecordEntityOperation(string entityName, string outcome)
	{
		TagList tags = [new(ENTITY_NAME_TAG, entityName), new(OUTCOME_TAG, outcome)];
		_entityOperationCount.Add(1, tags);
	}

	/// <summary>Records one lock-renewal attempt.</summary>
	/// <param name="dispatcher">The owning dispatcher's name.</param>
	/// <param name="outcome">One of <see cref="RENEWAL_RENEWED"/>, <see cref="RENEWAL_FAILED"/> or <see cref="RENEWAL_LOST"/>.</param>
	internal void RecordLockRenewal(string dispatcher, string outcome)
	{
		TagList tags = [new(DISPATCHER_TAG, dispatcher), new(OUTCOME_TAG, outcome)];
		_lockRenewals.Add(1, tags);
	}

	/// <summary>Records how many instances one <see cref="CleanupWorkflowV2"/> purge iteration removed.</summary>
	/// <param name="count">The number of purged instances this iteration, or 0 for an iteration that purged nothing.</param>
	/// <remarks>
	/// Deliberately untagged, per <see cref="CleanupWorkflowV2"/>'s own remarks: an instance or execution id would
	/// mint one time series per workflow instance, and cleanup runs forever, so the series would never stop
	/// growing and none would ever be written to again. Correlation to one run belongs on the span, not this
	/// counter.
	/// </remarks>
	internal void RecordCleanupPurged(int count) => _cleanupPurgedEntries.Add(count);

	/// <summary>Records that a <see cref="CleanupWorkflowV2"/> generation has started running.</summary>
	/// <remarks>Pair with <see cref="CleanupFinished"/> in a <c>finally</c>, mirroring <see cref="WorkItemStarted"/>/<see cref="WorkItemFinished"/>.</remarks>
	internal void CleanupStarted() => _cleanupActive.Add(1);

	/// <summary>Records that a <see cref="CleanupWorkflowV2"/> generation has finished running, however it ended.</summary>
	internal void CleanupFinished() => _cleanupActive.Add(-1);

	/// <summary>Records one round of the scheduler.</summary>
	/// <param name="outcome">One of the <c>SCHEDULE_ROUND_*</c> values.</param>
	/// <remarks>
	/// The schedule measurements carry no schedule id and no workflow name: both are caller strings, and a scheduler has no
	/// registration catalog to resolve them against. The log messages of the scheduler name them.
	/// </remarks>
	internal void RecordScheduleRound(string outcome) => _scheduleRounds.Add(1, new KeyValuePair<string, object?>(OUTCOME_TAG, outcome));

	/// <summary>Records what became of starts of an applied round.</summary>
	/// <param name="outcome">One of the <c>SCHEDULE_START_*</c> values.</param>
	/// <param name="count">How many starts ended that way; none records nothing.</param>
	internal void RecordScheduleStarts(string outcome, int count)
	{
		if (count > 0)
		{
			_scheduleStarts.Add(count, new KeyValuePair<string, object?>(OUTCOME_TAG, outcome));
		}
	}

	/// <summary>Records the due times an applied round left out.</summary>
	/// <param name="skipped">How many due times the overlap policy or a later due time left out.</param>
	/// <param name="missed">How many due times were older than the catch-up window, as far as the round counted them.</param>
	internal void RecordScheduleDueTimes(long skipped, long missed)
	{
		if (skipped > 0)
		{
			_scheduleSkipped.Add(skipped);
		}

		if (missed > 0)
		{
			_scheduleMissed.Add(missed);
		}
	}

	/// <summary>Publishes a fresh instance count per status, replacing whatever <see cref="ObserveInstanceCounts"/> currently reports.</summary>
	/// <param name="countsByStatus">The latest counts, keyed by status — e.g. from <see cref="Store.IWorkflowStateStore.CountAsync"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="countsByStatus"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// Called from a background refresh loop (see <see cref="WorkflowWorker.CollectInstanceCountMetrics"/>), never
	/// from the SDK's own collection callback: <see cref="ObservableGauge{T}"/> callbacks are synchronous, and
	/// querying a store is not. Every <see cref="WorkflowStatus"/> value is written on every call, not only the
	/// ones present in <paramref name="countsByStatus"/> — a status count that just dropped to zero must publish a
	/// zero, or the gauge keeps reporting its last nonzero value forever.
	/// </remarks>
	internal void UpdateInstanceCounts(IReadOnlyDictionary<WorkflowStatus, long> countsByStatus)
	{
		ArgumentNullException.ThrowIfNull(countsByStatus);

		foreach (WorkflowStatus status in Enum.GetValues<WorkflowStatus>())
		{
			_instanceCountsByStatus[status] = countsByStatus.TryGetValue(status, out long count) ? count : 0;
		}
	}

	/// <summary>Publishes the steps each limit of one hub has, replacing what was reported for the hub before.</summary>
	/// <param name="hub">The task hub the usage was read from.</param>
	/// <param name="usage">The usage, one entry for each name and key; the keys of a name are summed.</param>
	/// <remarks>A name that has no step any more has no entry, so it is no longer reported.</remarks>
	internal void UpdateLimitSteps(string hub, IReadOnlyList<WorkflowLimitUsage> usage)
		=> _limitStepsByHub[hub] =
		[
			.. usage
				.GroupBy(static entry => entry.Name, StringComparer.Ordinal)
				.Select(static name => new LimitSteps(
					name.Key,
					name.First().IsDefined,
					name.Sum(static entry => (long)entry.Waiting),
					name.Sum(static entry => (long)entry.Running))),
		];

	/// <summary>Stops reporting the limit steps of one hub, for a reader that stopped or whose read failed.</summary>
	/// <param name="hub">The task hub.</param>
	internal void ClearLimitSteps(string hub) => _ = _limitStepsByHub.TryRemove(hub, out _);

	/// <summary>Maps a workflow's terminal status onto the turn outcome an operator groups by.</summary>
	/// <param name="status">The status the completion action carried.</param>
	/// <returns>The matching <c>TURN_*</c> value.</returns>
	internal static string TurnOutcomeFor(WorkflowStatus status) => status switch
	{
		WorkflowStatus.Completed => TURN_COMPLETED,
		WorkflowStatus.Failed => TURN_FAILED,
		WorkflowStatus.Terminated => TURN_TERMINATED,
		WorkflowStatus.Canceled => TURN_CANCELED,
		WorkflowStatus.Suspended => TURN_SUSPENDED,
		WorkflowStatus.Pending => TURN_PENDING,
		WorkflowStatus.ContinuedAsNew => TURN_CONTINUED_AS_NEW,
		_ => TURN_RUNNING,
	};

	private void AddMessages(int count, string kind)
	{
		if (count > 0)
		{
			_dispatchedMessages.Add(count, new KeyValuePair<string, object?>(MESSAGE_KIND_TAG, kind));
		}
	}

	private IEnumerable<Measurement<long>> ObserveInstanceCounts()
	{
		foreach (KeyValuePair<WorkflowStatus, long> entry in _instanceCountsByStatus)
		{
			yield return new Measurement<long>(entry.Value, new KeyValuePair<string, object?>(STATUS_TAG, entry.Key.ToString()));
		}
	}

	private IEnumerable<Measurement<long>> ObserveLimitSteps(Func<LimitSteps, long> count)
	{
		foreach (KeyValuePair<string, LimitSteps[]> hub in _limitStepsByHub)
		{
			foreach (LimitSteps steps in hub.Value)
			{
				yield return new Measurement<long>(
					count(steps),
					new(HUB_NAME_TAG, hub.Key),
					new(LIMIT_NAME_TAG, steps.Name),
					new(LIMIT_DEFINED_TAG, steps.IsDefined));
			}
		}
	}

	private readonly record struct LimitSteps(string Name, bool IsDefined, long Waiting, long Admitted);
}
