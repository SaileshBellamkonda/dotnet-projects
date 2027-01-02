// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Every log message the engine emits, as source-generated <see cref="LoggerMessageAttribute"/> delegates.
/// </summary>
/// <remarks>
/// One file rather than a partial class per type, so the event-id table is visible in one place and stays
/// collision-free. Ids are grouped by component in blocks of one hundred and are <strong>stable</strong>: an
/// operator alerting on one is depending on it, so ids are retired rather than renumbered or reused.
/// <list type="table">
/// <item><term>1000–1099</term><description><see cref="WorkItemPump{T}"/></description></item>
/// <item><term>1100–1199</term><description><see cref="StepDispatcher"/></description></item>
/// <item><term>1200–1299</term><description><see cref="WorkflowDispatcher"/></description></item>
/// <item><term>1300–1399</term><description><see cref="WorkflowWorker"/></description></item>
/// <item><term>1400–1499</term><description><see cref="LockRenewalLoop"/></description></item>
/// <item><term>1500–1599</term><description><see cref="EntityDispatcher"/></description></item>
/// </list>
/// <para>
/// Source-generated rather than plain <c>ILogger</c> calls for a reason that matters on this hot path: a
/// generated delegate does no boxing, allocates no parameter array, and — the part a benchmark misses — checks
/// whether the level is enabled <em>before</em> evaluating its arguments. Several of these interpolate work-item
/// identity on paths that run per work item at a level usually switched off.
/// </para>
/// </remarks>
internal static partial class EngineLog
{
	// ---- WorkItemPump: 1000–1099 ----

	[LoggerMessage(EventId = 1001, Level = LogLevel.Warning, Message = "Work-item pump '{Name}' failed to fetch a work item.")]
	public static partial void PumpFetchFailed(ILogger logger, string name, Exception exception);

	[LoggerMessage(EventId = 1002, Level = LogLevel.Error, Message = "Work-item pump '{Name}' failed to process work item '{WorkItemId}'.")]
	public static partial void PumpProcessFailed(ILogger logger, string name, string workItemId, Exception exception);

	[LoggerMessage(EventId = 1003, Level = LogLevel.Error, Message = "Work-item pump '{Name}' dispatch loop iteration failed unexpectedly.")]
	public static partial void PumpLoopIterationFailed(ILogger logger, string name, Exception exception);

	[LoggerMessage(EventId = 1004, Level = LogLevel.Critical, Message = "Work-item pump '{Name}' dispatch loop terminated unexpectedly and will fetch no further work.")]
	public static partial void PumpLoopTerminated(ILogger logger, string name, Exception? exception);

	[LoggerMessage(EventId = 1005, Level = LogLevel.Critical, Message = "Work-item pump '{Name}' failed to process a work item outside its own exception handling.")]
	public static partial void PumpProcessFailedOutsideHandling(ILogger logger, string name, Exception? exception);

	[LoggerMessage(EventId = 1006, Level = LogLevel.Critical, Message = "Work-item pump '{Name}' released more concurrency slots than it acquired for work item '{WorkItemId}'; its concurrency limit can no longer be trusted.")]
	public static partial void PumpConcurrencyOverReleased(ILogger logger, string name, string workItemId, Exception exception);

	[LoggerMessage(EventId = 1007, Level = LogLevel.Warning, Message = "Work-item pump '{Name}' failed to identify a work item.")]
	public static partial void PumpIdentifyFailed(ILogger logger, string name, Exception exception);

	[LoggerMessage(EventId = 1008, Level = LogLevel.Error, Message = "Work-item pump '{Name}' failed a release or abandon hook for work item '{WorkItemId}'; its lease will lapse instead.")]
	public static partial void PumpReleaseHookFailed(ILogger logger, string name, string workItemId, Exception exception);

	// ---- StepDispatcher: 1100–1199 ----

	[LoggerMessage(EventId = 1101, Level = LogLevel.Debug, Message = "Step dispatcher '{Name}' observed a declared failure from step '{Step}'.")]
	public static partial void StepDeclaredFailure(ILogger logger, string name, string step, Exception exception);

	[LoggerMessage(EventId = 1102, Level = LogLevel.Warning, Message = "Step dispatcher '{Name}' could not resolve step '{Step}' for work item '{WorkItemId}'; the workflow will observe a failure.")]
	public static partial void StepUnresolved(ILogger logger, string name, string step, string workItemId, Exception exception);

	[LoggerMessage(EventId = 1103, Level = LogLevel.Warning, Message = "Step dispatcher '{Name}' captured an unhandled exception from step '{Step}'.")]
	public static partial void StepUnhandledException(ILogger logger, string name, string step, Exception exception);

	[LoggerMessage(EventId = 1104, Level = LogLevel.Information, Message = "Step dispatcher '{Name}' abandoned work item '{WorkItemId}' without recording a result: {Reason}")]
	public static partial void StepWorkAbandoned(ILogger logger, string name, string workItemId, string reason);

	[LoggerMessage(EventId = 1105, Level = LogLevel.Debug, Message = "Step dispatcher '{Name}' observed an exception while stopping the lock-renewal loop for work item '{WorkItemId}'.")]
	public static partial void StepRenewalStopFailed(ILogger logger, string name, string workItemId, Exception exception);

	[LoggerMessage(EventId = 1106, Level = LogLevel.Error, Message = "Step dispatcher '{Name}' failed step '{Step}' (work item '{WorkItemId}') outright after {Attempts} delivery attempt(s) rather than running it again.")]
	public static partial void StepPoisoned(ILogger logger, string name, string step, string workItemId, int attempts);

	[LoggerMessage(EventId = 1108, Level = LogLevel.Error, Message = "Step dispatcher '{Name}' cannot read step message '{WorkItemId}' of instance '{InstanceId}' after {Attempts} delivery attempt(s), nor tell which step it is. The message stays queued and is held back for the longest retry delay.")]
	public static partial void UnreadableStepHeld(ILogger logger, string name, string workItemId, string instanceId, int attempts, Exception exception);

	[LoggerMessage(EventId = 1107, Level = LogLevel.Warning, Message = "Step dispatcher '{Name}' timed out step '{Step}' (work item '{WorkItemId}') after its {AttemptTimeout} attempt timeout.")]
	public static partial void StepTimedOut(ILogger logger, string name, string step, string workItemId, TimeSpan attemptTimeout);

	[LoggerMessage(EventId = 1109, Level = LogLevel.Warning, Message = "Step dispatcher '{Name}' abandoned step '{Step}' version '{Version}' (work item '{WorkItemId}', delivery {Delivery}) without recording a result: {Reason}")]
	public static partial void PublishedStepAbandoned(ILogger logger, string name, string step, string version, string workItemId, int delivery, string reason);

	// ---- WorkflowDispatcher: 1200–1299 ----

	[LoggerMessage(EventId = 1201, Level = LogLevel.Debug, Message = "Workflow dispatcher '{Name}' observed an exception while stopping the lock-renewal loop for instance '{InstanceId}'.")]
	public static partial void WorkflowRenewalStopFailed(ILogger logger, string name, string instanceId, Exception exception);

	[LoggerMessage(EventId = 1202, Level = LogLevel.Debug, Message = "Workflow dispatcher '{Name}' started a turn for workflow '{WorkflowName}'.")]
	public static partial void WorkflowTurnStarted(ILogger logger, string name, string workflowName);

	[LoggerMessage(EventId = 1203, Level = LogLevel.Debug, Message = "Workflow dispatcher '{Name}' completed a turn for workflow '{WorkflowName}': {Outcome}.")]
	public static partial void WorkflowTurnCompleted(ILogger logger, string name, string workflowName, string outcome);

	[LoggerMessage(EventId = 1204, Level = LogLevel.Warning, Message = "Workflow dispatcher '{Name}' failed workflow '{WorkflowName}'.")]
	public static partial void WorkflowTurnFailed(ILogger logger, string name, string workflowName);

	[LoggerMessage(EventId = 1205, Level = LogLevel.Information, Message = "Workflow dispatcher '{Name}' discarded a batch; its messages were consumed without running the workflow body.")]
	public static partial void WorkflowBatchDiscarded(ILogger logger, string name);

	[LoggerMessage(EventId = 1206, Level = LogLevel.Information, Message = "Workflow dispatcher '{Name}' rewound workflow '{WorkflowName}' into a new execution.")]
	public static partial void WorkflowRewound(ILogger logger, string name, string workflowName);

	[LoggerMessage(EventId = 1207, Level = LogLevel.Warning, Message = "Workflow dispatcher '{Name}' observed an exception from workflow '{WorkflowName}''s custom-status hook; no status will be published for this turn.")]
	public static partial void WorkflowCustomStatusHookThrew(ILogger logger, string name, string workflowName, Exception exception);

	[LoggerMessage(EventId = 1208, Level = LogLevel.Error, Message = "Workflow dispatcher '{Name}' failed workflow '{WorkflowName}' (instance '{InstanceId}') outright after {Attempts} delivery attempt(s) rather than retrying it again.")]
	public static partial void WorkflowPoisoned(ILogger logger, string name, string workflowName, string instanceId, int attempts);

	[LoggerMessage(EventId = 1209, Level = LogLevel.Error, Message = "Workflow dispatcher '{Name}' failed workflow '{WorkflowName}' (instance '{InstanceId}'): it asked for an approval, and the workflow store keeps none.")]
	public static partial void WorkflowApprovalUnsupported(ILogger logger, string name, string workflowName, string instanceId);

	[LoggerMessage(EventId = 1210, Level = LogLevel.Information, Message = "Workflow dispatcher '{Name}' ran workflow '{WorkflowName}' again from sequence number {SequenceNumber} in a new execution.")]
	public static partial void WorkflowRerun(ILogger logger, string name, string workflowName, long sequenceNumber);

	[LoggerMessage(EventId = 1211, Level = LogLevel.Warning, Message = "Workflow dispatcher '{Name}' refused to run workflow '{WorkflowName}' (instance '{InstanceId}') again from sequence number {SequenceNumber}: {Refusal}. {Detail}")]
	public static partial void WorkflowRerunRefused(ILogger logger, string name, string workflowName, string instanceId, long sequenceNumber, WorkflowRerunRefusal refusal, string detail);

	[LoggerMessage(EventId = 1212, Level = LogLevel.Warning, Message = "Workflow dispatcher '{Name}' could not replay the history of workflow '{WorkflowName}' (instance '{InstanceId}') to tell which failures it handled; the rewind runs again only those after which nothing was recorded.")]
	public static partial void WorkflowRewindReplayFailed(ILogger logger, string name, string workflowName, string instanceId, Exception? exception);

	// ---- WorkflowWorker: 1300–1399 ----

	[LoggerMessage(EventId = 1301, Level = LogLevel.Warning, Message = "Workflow worker could not stop cleanly while being disposed; disposing anyway.")]
	public static partial void WorkerStopFailedDuringDispose(ILogger logger, Exception exception);

	[LoggerMessage(EventId = 1302, Level = LogLevel.Warning, Message = "Workflow worker could not stop the {Dispatcher} dispatcher while unwinding a failed start.")]
	public static partial void WorkerDispatcherStopFailedDuringUnwind(ILogger logger, string dispatcher, Exception exception);

	[LoggerMessage(EventId = 1303, Level = LogLevel.Warning, Message = "Workflow worker failed to refresh instance-count metrics; it will retry on the next interval.")]
	public static partial void InstanceCountRefreshFailed(ILogger logger, Exception exception);

	[LoggerMessage(EventId = 1304, Level = LogLevel.Warning, Message = "Workflow worker could not append {Count} log entries of instance '{InstanceId}' to the log store; they are dropped, and no further failure is reported until an append succeeds.")]
	public static partial void LogAppendFailed(ILogger logger, int count, string instanceId, Exception exception);

	[LoggerMessage(EventId = 1305, Level = LogLevel.Warning, Message = "Workflow worker dropped {Count} log entries because they arrived faster than the log store takes them.")]
	public static partial void LogEntriesDropped(ILogger logger, int count);

	[LoggerMessage(EventId = 1306, Level = LogLevel.Warning, Message = "Workflow worker '{WorkerId}' could not publish itself to the worker registry; it will retry at each interval, and no further failure is reported until a call succeeds.")]
	public static partial void WorkerRegistryPublishFailed(ILogger logger, string workerId, Exception exception);

	[LoggerMessage(EventId = 1307, Level = LogLevel.Warning, Message = "Workflow worker '{WorkerId}' could not remove itself from the worker registry; it will be listed as stale until the registry reclaims it.")]
	public static partial void WorkerRegistryRemovalFailed(ILogger logger, string workerId, Exception exception);

	[LoggerMessage(EventId = 1308, Level = LogLevel.Warning, Message = "The worker registry cannot keep everything this worker publishes, so it leaves out: {LeftOut}.")]
	public static partial void WorkerRegistryEntriesDropped(ILogger logger, string leftOut);

	[LoggerMessage(EventId = 1309, Level = LogLevel.Debug, Message = "No input schema can be derived from '{InputType}'; none is published for it.")]
	public static partial void InputSchemaNotDerived(ILogger logger, string inputType, Exception exception);

	// ---- LockRenewalLoop: 1400–1499 ----

	[LoggerMessage(EventId = 1401, Level = LogLevel.Warning, Message = "Dispatcher '{Name}' fetched work item '{WorkItemId}' with a finite lock expiry but no renewal hook is wired; its lock will not be renewed.")]
	public static partial void RenewalHookMissing(ILogger logger, string name, string workItemId);

	[LoggerMessage(EventId = 1402, Level = LogLevel.Warning, Message = "Dispatcher '{Name}' failed to renew the lock for work item '{WorkItemId}'; it will retry until the lease lapses.")]
	public static partial void RenewalFailed(ILogger logger, string name, string workItemId, Exception exception);

	[LoggerMessage(EventId = 1403, Level = LogLevel.Warning, Message = "Dispatcher '{Name}' lost the lease on work item '{WorkItemId}'; the renewal loop is stopping and its abort token has been signaled.")]
	public static partial void RenewalLost(ILogger logger, string name, string workItemId, Exception exception);

	// ---- EntityDispatcher: 1500–1599 ----

	[LoggerMessage(EventId = 1501, Level = LogLevel.Error, Message = "Entity dispatcher '{Name}' has no registration for entity '{EntityName}'; instance '{InstanceId}' is parked and its {MessageCount} message(s) consumed.")]
	public static partial void EntityNotRegistered(ILogger logger, string name, string entityName, string instanceId, int messageCount);

	[LoggerMessage(EventId = 1502, Level = LogLevel.Error, Message = "Entity dispatcher '{Name}' claimed instance '{InstanceId}', which is not entity-addressed; it is parked and its messages consumed.")]
	public static partial void EntityIdMalformed(ILogger logger, string name, string instanceId);

	[LoggerMessage(EventId = 1503, Level = LogLevel.Warning, Message = "Entity dispatcher '{Name}' discarded a '{EventType}' message for entity '{InstanceId}': entities handle signals and termination only.")]
	public static partial void EntityMessageUnsupported(ILogger logger, string name, string eventType, string instanceId);

	[LoggerMessage(EventId = 1504, Level = LogLevel.Warning, Message = "Entity '{InstanceId}' operation '{OperationName}' failed; its state was left unchanged.")]
	public static partial void EntityOperationFailed(ILogger logger, string instanceId, string operationName, Exception exception);

	[LoggerMessage(EventId = 1505, Level = LogLevel.Error, Message = "Entity '{InstanceId}' operation '{OperationName}' threw out of the definition rather than reporting a failure; its state was left unchanged.")]
	public static partial void EntityOperationThrew(ILogger logger, string instanceId, string operationName, Exception exception);

	[LoggerMessage(EventId = 1506, Level = LogLevel.Warning, Message = "Entity dispatcher '{Name}' observed an exception while stopping the lock-renewal loop for entity '{InstanceId}'.")]
	public static partial void EntityRenewalStopFailed(ILogger logger, string name, string instanceId, Exception exception);

	[LoggerMessage(EventId = 1507, Level = LogLevel.Error, Message = "Entity dispatcher '{Name}' could not construct entity '{EntityName}' for instance '{InstanceId}'; it is parked and its messages consumed.")]
	public static partial void EntityDefinitionFactoryFailed(ILogger logger, string name, string entityName, string instanceId, Exception exception);

	[LoggerMessage(EventId = 1508, Level = LogLevel.Warning, Message = "Entity dispatcher '{Name}' force-released the lock on '{InstanceId}' held by '{LockedBy}' (applied: {Applied}). Reason: {Reason}")]
	public static partial void EntityLockForceReleased(ILogger logger, string name, string instanceId, string lockedBy, bool applied, string? reason);

	[LoggerMessage(EventId = 1509, Level = LogLevel.Warning, Message = "Entity dispatcher '{Name}' has no registration for entity '{EntityName}'; instance '{InstanceId}' will be retried (attempt {Attempt} of {Max}).")]
	public static partial void EntityNotRegisteredRetrying(ILogger logger, string name, string entityName, string instanceId, int attempt, int max);
}
