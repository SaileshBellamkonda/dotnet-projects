// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Client;

/// <summary>
/// A workflow instance as the REST API reports it.
/// </summary>
/// <remarks>
/// <strong>Declared here rather than shared with the API project, deliberately.</strong> A client that referenced
/// the server's own types would compile against whatever the server currently is, which hides the one thing a
/// client needs to know: that it is talking to a version of an API over a wire. These mirror the published
/// contract, and the API's committed contract snapshot is what catches them drifting apart.
/// </remarks>
public sealed record WorkflowInstanceResponse
{
	/// <summary>Gets the instance identifier.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the identifier of the execution generation this describes.</summary>
	public string? ExecutionId { get; init; }

	/// <summary>Gets the registered workflow name.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the workflow version, when one was recorded.</summary>
	public string? Version { get; init; }

	/// <summary>Gets the instance's runtime status, as its published name.</summary>
	/// <remarks>
	/// A string rather than an enum. The API serializes statuses by name, and a client that bound them to a local
	/// enum would throw on any status added server-side — turning a forward-compatible addition into an outage for
	/// every deployed client.
	/// </remarks>
	public required string Status { get; init; }

	/// <summary>Gets the workflow-published custom status, already serialized.</summary>
	public string? CustomStatus { get; init; }

	/// <summary>Gets the instance's tags.</summary>
	public IReadOnlyDictionary<string, string>? Tags { get; init; }

	/// <summary>Gets when this instance was created.</summary>
	public required DateTimeOffset CreatedTime { get; init; }

	/// <summary>Gets when this instance last changed.</summary>
	public required DateTimeOffset LastUpdatedTime { get; init; }

	/// <summary>Gets when this instance completed, when it has.</summary>
	public DateTimeOffset? CompletedTime { get; init; }

	/// <summary>Gets the instance's input, already serialized.</summary>
	/// <remarks>Forwarded as text and never re-parsed; the engine does not guarantee it is JSON.</remarks>
	public string? Input { get; init; }

	/// <summary>Gets the instance's output, already serialized.</summary>
	public string? Output { get; init; }

	/// <summary>Gets the instance id of the parent workflow, when this is a sub-workflow.</summary>
	public string? ParentInstanceId { get; init; }

	/// <summary>Gets the execution id of the parent workflow that created this one, when this is a sub-workflow.</summary>
	public string? ParentExecutionId { get; init; }

	/// <summary>Gets the UTC instant this execution was scheduled to start, or <see langword="null"/> if it started as soon as claimed.</summary>
	public DateTimeOffset? ScheduledStartTime { get; init; }

	/// <summary>Gets a value indicating whether this instance is hidden.</summary>
	/// <remarks>
	/// A hidden instance is left out of lists, counts, trends and recent runs unless the read asks for hidden instances,
	/// and is always returned by its id and among the children of its parent. A server without
	/// <see cref="WorkflowApiFeatureNames.WORKFLOW_HIDDEN"/> does not report it, which reads as <see langword="false"/>.
	/// </remarks>
	public bool IsHidden { get; init; }

	/// <summary>Gets why this execution failed, when it did.</summary>
	/// <remarks>Reported by the single-instance and execution reads only; a list row never carries it.</remarks>
	public WorkflowFailureResponse? FailureDetails { get; init; }
}

/// <summary>Why an execution failed, as the REST API reports it.</summary>
public sealed record WorkflowFailureResponse
{
	/// <summary>Gets the failing exception's fully-qualified type name.</summary>
	public required string ErrorType { get; init; }

	/// <summary>Gets the failing exception's message.</summary>
	public required string ErrorMessage { get; init; }

	/// <summary>Gets the failing exception's stack trace, when one was captured.</summary>
	public string? StackTrace { get; init; }

	/// <summary>Gets the failure of the failing exception's inner exception, when there was one.</summary>
	public WorkflowFailureResponse? InnerFailure { get; init; }

	/// <summary>Gets a value indicating whether this failure was marked as not to be retried.</summary>
	public required bool IsNonRetriable { get; init; }

	/// <summary>Gets the classification of why this failure happened, as its published name.</summary>
	/// <remarks>A string rather than an enum, for the same reason as <see cref="WorkflowInstanceResponse.Status"/>.</remarks>
	public required string Category { get; init; }

	/// <summary>Gets additional diagnostic properties, when the failure carries any.</summary>
	public IReadOnlyDictionary<string, string>? Properties { get; init; }
}

/// <summary>A page of workflow instances.</summary>
public sealed record WorkflowPageResponse
{
	/// <summary>Gets this page's instances.</summary>
	public required IReadOnlyList<WorkflowInstanceResponse> Instances { get; init; }

	/// <summary>Gets the token that fetches the next page, or <see langword="null"/> at the end.</summary>
	public string? ContinuationToken { get; init; }
}

/// <summary>The recent runs of one workflow.</summary>
public sealed record WorkflowRunsResponse
{
	/// <summary>Gets the workflow name that was asked for.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the runs, newest first: the current execution of each instance of the name.</summary>
	public required IReadOnlyList<WorkflowRunResponse> Runs { get; init; }
}

/// <summary>One run of a workflow.</summary>
public sealed record WorkflowRunResponse
{
	/// <summary>Gets the instance identifier.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the identifier of the execution this describes.</summary>
	public string? ExecutionId { get; init; }

	/// <summary>Gets the workflow version, when one was recorded.</summary>
	public string? Version { get; init; }

	/// <summary>Gets the execution's runtime status, by its published name.</summary>
	public required string Status { get; init; }

	/// <summary>Gets when the execution was created.</summary>
	public required DateTimeOffset CreatedTime { get; init; }

	/// <summary>Gets when the execution completed, when it has.</summary>
	public DateTimeOffset? CompletedTime { get; init; }

	/// <summary>Gets the step names the execution asked for, in the order first asked for, and where each stands.</summary>
	public required IReadOnlyList<WorkflowRunStepResponse> Steps { get; init; }

	/// <summary>Gets a value indicating whether the history is longer than what was read, so steps may be missing or out of date.</summary>
	public bool IsTruncated { get; init; }
}

/// <summary>Where one step name of a run stands: its latest call.</summary>
public sealed record WorkflowRunStepResponse
{
	/// <summary>Gets the step name.</summary>
	public required string Name { get; init; }

	/// <summary>Gets <c>Completed</c> or <c>Failed</c>, or <c>Scheduled</c> for a call that has no answer yet.</summary>
	public required string State { get; init; }
}

/// <summary>One recorded history event.</summary>
public sealed record WorkflowHistoryEventResponse
{
	/// <summary>Gets this event's zero-based position within its execution's history.</summary>
	public required long SequenceNumber { get; init; }

	/// <summary>Gets the event's discriminator, when it could be read.</summary>
	public string? EventType { get; init; }

	/// <summary>Gets the event's identifier within its execution.</summary>
	public int? EventId { get; init; }

	/// <summary>Gets when the event was recorded.</summary>
	public DateTimeOffset? Timestamp { get; init; }

	/// <summary>Gets the complete event exactly as it was stored, or an abridged copy of it in a summary read.</summary>
	/// <remarks>
	/// A summary read leaves out the payload members (<c>input</c>, <c>result</c>, <c>data</c>) and cuts every other
	/// long string short; read the one event to get it in full.
	/// </remarks>
	public JsonElement? Raw { get; init; }

	/// <summary>Gets the start of the event's payload, in a summary read of an event that has one.</summary>
	public string? PayloadPreview { get; init; }

	/// <summary>Gets the size of the whole payload in UTF-8 bytes, in a summary read of an event that has one.</summary>
	public long? PayloadSize { get; init; }
}

/// <summary>One entry of an execution's log.</summary>
public sealed record WorkflowLogEntryResponse
{
	/// <summary>Gets the entry's position in its execution's log: the cursor a later read continues after.</summary>
	public required long SequenceNumber { get; init; }

	/// <summary>Gets when the entry was written.</summary>
	public required DateTimeOffset Timestamp { get; init; }

	/// <summary>Gets the severity, as its published name: <c>Trace</c> to <c>Critical</c>.</summary>
	/// <remarks>A string rather than an enum, for the same reason as <see cref="WorkflowInstanceResponse.Status"/>.</remarks>
	public required string Level { get; init; }

	/// <summary>Gets the logger category that wrote the entry.</summary>
	public required string Category { get; init; }

	/// <summary>Gets the numeric id of the logged event, or zero when it has none.</summary>
	public int EventId { get; init; }

	/// <summary>Gets the name of the logged event, when it has one.</summary>
	public string? EventName { get; init; }

	/// <summary>Gets the formatted message.</summary>
	public required string Message { get; init; }

	/// <summary>Gets the logged exception as text, when one was logged.</summary>
	public string? ExceptionText { get; init; }

	/// <summary>Gets the task id of the step that wrote the entry, or <see langword="null"/> for one the workflow wrote.</summary>
	public int? TaskId { get; init; }

	/// <summary>Gets the name of the step that wrote the entry, or <see langword="null"/> for one the workflow wrote.</summary>
	public string? StepName { get; init; }
}

/// <summary>What one item of an events stream says.</summary>
public enum WorkflowLiveEventKind
{
	/// <summary>
	/// The reader has to read again: it may have missed any number of changes. Always the first item of a stream, and sent
	/// again whenever the server may have dropped a signal.
	/// </summary>
	Resync = 0,

	/// <summary>An instance changed; <see cref="WorkflowLiveEvent.InstanceId"/> says which.</summary>
	Change,
}

/// <summary>One item of an events stream: the reader has to read again, or one instance changed.</summary>
/// <remarks>
/// A signal, not data: it names the instance and the execution and carries no history. A reader reads what it shows after
/// it, the history after the sequence number it last saw being contiguous. Signals may be combined or dropped, and a
/// <see cref="WorkflowLiveEventKind.Resync"/> says so, so a reader that reads the instance when the first one arrives and
/// applies what follows misses nothing. It reads on a timer as well for what the server never signals: log entries, the
/// removal of an instance, a lease that ran out.
/// </remarks>
public sealed record WorkflowLiveEvent
{
	/// <summary>Gets what the item says.</summary>
	public required WorkflowLiveEventKind Kind { get; init; }

	/// <summary>Gets the instance that changed, or an empty string for <see cref="WorkflowLiveEventKind.Resync"/>.</summary>
	public string InstanceId { get; init; } = string.Empty;

	/// <summary>Gets the execution of the instance the change belongs to, or an empty string for <see cref="WorkflowLiveEventKind.Resync"/>.</summary>
	public string ExecutionId { get; init; } = string.Empty;

	/// <summary>Gets what happened, as one of <see cref="WorkflowChangeKindNames"/>, or an empty string for <see cref="WorkflowLiveEventKind.Resync"/>.</summary>
	/// <remarks>A string rather than an enum, for the same reason as <see cref="WorkflowInstanceResponse.Status"/>: a kind a newer server adds must not break a reader. It is a hint about which read to repeat, never a description.</remarks>
	public string ChangeKind { get; init; } = string.Empty;
}

/// <summary>The kinds of change <see cref="WorkflowLiveEvent.ChangeKind"/> reports.</summary>
/// <remarks>
/// Mirrors the engine's own <c>WorkflowChangeKind</c>, which this client does not reference. A server that is newer may report a
/// kind that is not listed.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
	Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields; only enforced by CA1707 now that the type is public to cross the library/host boundary.")]
public static class WorkflowChangeKindNames
{
	/// <summary>An instance was created, or replaced by a new execution of the same id.</summary>
	public const string CREATED = "Created";

	/// <summary>A turn of the instance was checkpointed: history, state or the steps it scheduled changed.</summary>
	public const string CHECKPOINTED = "Checkpointed";

	/// <summary>A worker claimed a step of the instance, so it reads as running.</summary>
	public const string STEP_CLAIMED = "StepClaimed";

	/// <summary>A step of the instance was completed and is gone from the step queue.</summary>
	public const string STEP_COMPLETED = "StepCompleted";

	/// <summary>A worker gave a step of the instance back, so it reads as queued again.</summary>
	public const string STEP_ABANDONED = "StepAbandoned";

	/// <summary>A decision on an approval of the instance was accepted.</summary>
	public const string APPROVAL_RESOLVED = "ApprovalResolved";
}

/// <summary>What a workflow instance's current execution is waiting for.</summary>
public sealed record WorkflowPendingResponse
{
	/// <summary>Gets the names of the events being waited for, or <see langword="null"/> when the server does not know them.</summary>
	/// <remarks>
	/// <see langword="null"/> is not the same as none: an empty list says that no event is awaited, and is what a finished
	/// instance reports. The names are those of the workflow's unanswered <c>ReceiveEvent</c> calls as of its last turn,
	/// once each; a wait made through <c>OnEvent</c> is not listed, and a receive the workflow stopped awaiting without
	/// canceling it is. <see langword="null"/> before an execution's first turn, after a rewind until the new execution's
	/// first turn, for an instance last run by a worker that does not publish the names, and for a durable entity.
	/// </remarks>
	public IReadOnlyList<string>? Events { get; init; }

	/// <summary>Gets the timers that have not fired, in the order they were created. Empty once the instance has finished.</summary>
	/// <remarks>
	/// A canceled timer is listed until it is due: the one behind a receive whose event arrived, or behind a step that
	/// finished within its time limit.
	/// </remarks>
	public required IReadOnlyList<WorkflowPendingTimerResponse> Timers { get; init; }
}

/// <summary>A timer that was created and has not fired.</summary>
public sealed record WorkflowPendingTimerResponse
{
	/// <summary>Gets the timer's identifier: the event id of the history record that created it.</summary>
	public required int TimerId { get; init; }

	/// <summary>Gets the instant the timer is due.</summary>
	public required DateTimeOffset FireAt { get; init; }

	/// <summary>Gets the name of the event whose receive this timer limits, or <see langword="null"/> for any other timer.</summary>
	public string? EventName { get; init; }

	/// <summary>Gets a value indicating whether this timer is the execution deadline, which fails the instance when it fires.</summary>
	public required bool IsExecutionDeadline { get; init; }
}

/// <summary>The scheduled steps of a workflow instance that the step queue still holds.</summary>
public sealed record WorkflowPendingStepsResponse
{
	/// <summary>Gets the steps, in the order they were scheduled, or <see langword="null"/> when the server does not know them.</summary>
	/// <remarks>
	/// <see langword="null"/> is not the same as none: an empty list says that no step is queued or running. It is
	/// <see langword="null"/> for a hub whose store cannot read its step queue; a step the history records as scheduled
	/// and has no result for may then be in either state. The list covers the current execution, and what it was rewound
	/// from; a finished instance can still have steps in it, since ending an execution does not withdraw them.
	/// </remarks>
	public IReadOnlyList<WorkflowPendingStepResponse>? Steps { get; init; }
}

/// <summary>A scheduled step that is queued or running.</summary>
public sealed record WorkflowPendingStepResponse
{
	/// <summary>Gets the step's task id: the <c>eventId</c> of the history event that scheduled it.</summary>
	public required int TaskId { get; init; }

	/// <summary>Gets the step's registered name.</summary>
	public required string Name { get; init; }

	/// <summary>Gets <c>Queued</c> while the step waits for a worker, or <c>Running</c> while a worker holds it.</summary>
	/// <remarks>
	/// A step whose worker stopped reads <c>Running</c> until its lease expires. One held back before it is tried again
	/// reads <c>Queued</c>.
	/// </remarks>
	public required string State { get; init; }
}

/// <summary>How many workflows were created and completed in each interval of a time range.</summary>
public sealed record WorkflowTrendResponse
{
	/// <summary>Gets every interval of the range, oldest first, including those with nothing in them.</summary>
	public required IReadOnlyList<WorkflowTrendBucketResponse> Buckets { get; init; }
}

/// <summary>What happened in one interval of a trend.</summary>
public sealed record WorkflowTrendBucketResponse
{
	/// <summary>Gets the start of the interval. It ends where the next one starts, or at the end of the range.</summary>
	public required DateTimeOffset Start { get; init; }

	/// <summary>Gets the number of workflows created in the interval.</summary>
	public required long Created { get; init; }

	/// <summary>Gets the number of workflows that completed in the interval, keyed by the status name they ended in.</summary>
	/// <remarks>A status with no completions is absent rather than zero.</remarks>
	public required IReadOnlyDictionary<string, long> CompletedByStatus { get; init; }
}

/// <summary>The request to start a workflow.</summary>
public sealed record StartWorkflowRequest
{
	/// <summary>Gets the registered workflow name to start.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the workflow version, or <see langword="null"/> for the unversioned registration.</summary>
	public string? Version { get; init; }

	/// <summary>Gets the instance id to use, or <see langword="null"/> to have one generated.</summary>
	public string? InstanceId { get; init; }

	/// <summary>Gets the workflow's input, forwarded byte-exact.</summary>
	public JsonElement? Input { get; init; }

	/// <summary>Gets the user-supplied, queryable key/value tags to attach to the instance, or <see langword="null"/> for none.</summary>
	/// <remarks>At most 64 entries; each key is 1-128 characters with no <c>:</c>; each value is at most 1,024 characters. A violation is rejected with a <c>400</c>.</remarks>
	public IReadOnlyDictionary<string, string>? Tags { get; init; }

	/// <summary>Gets the UTC instant to defer the instance's first dispatch until, or <see langword="null"/> to start immediately.</summary>
	public DateTimeOffset? StartAt { get; init; }

	/// <summary>Gets the status an existing same-ID instance must be in for this call to replace it, or <see langword="null"/> to never replace one.</summary>
	/// <remarks>
	/// A string rather than an enum, matching <see cref="WorkflowInstanceResponse.Status"/>'s own forward-compat
	/// convention. Must name a terminal status and requires <see cref="InstanceId"/> to be set -- both violations
	/// are rejected with a <c>400</c>.
	/// </remarks>
	public string? ReuseIfStatus { get; init; }

	/// <summary>Gets a value indicating whether the instance is created hidden; <see langword="false"/> by default.</summary>
	/// <remarks>
	/// <see langword="true"/> creates an instance that lists, counts, trends and recent runs leave out. A server without
	/// <see cref="WorkflowApiFeatureNames.WORKFLOW_HIDDEN"/> ignores it and creates a visible instance, so set it only
	/// where <see cref="EntrypointResponse.Features"/> reports that feature.
	/// </remarks>
	public bool IsHidden { get; init; }
}

/// <summary>The identity of a newly started workflow.</summary>
public sealed record StartWorkflowResponse
{
	/// <summary>Gets the started instance's id.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the started execution's id.</summary>
	public string? ExecutionId { get; init; }
}

/// <summary>A reason supplied with a control operation.</summary>
public sealed record ControlRequest
{
	/// <summary>Gets the operator-supplied reason, recorded in history.</summary>
	public string? Reason { get; init; }
}

/// <summary>The instances one bulk terminate, suspend or resume acts on.</summary>
public sealed record BulkControlRequest
{
	/// <summary>Gets the instance ids, from 1 to 100 of them.</summary>
	public required IReadOnlyList<string> InstanceIds { get; init; }

	/// <summary>Gets the operator-supplied reason, recorded in each instance's history.</summary>
	public string? Reason { get; init; }
}

/// <summary>The outcome of a bulk control operation for one requested id.</summary>
public sealed record BulkControlResult
{
	/// <summary>Gets the instance id as it was requested.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets what happened, as its published name.</summary>
	/// <remarks>
	/// <c>Accepted</c> (queued, applied when the instance is next dispatched), <c>NotFound</c>, <c>Finished</c> (already
	/// in a terminal status), <c>Rejected</c> (a blank id or a durable entity) or <c>Failed</c> (the store failed).
	/// Only <c>Accepted</c> entries were sent. A string rather than an enum, for the same reason as
	/// <see cref="WorkflowInstanceResponse.Status"/>.
	/// </remarks>
	public required string Outcome { get; init; }
}

/// <summary>The outcomes of a bulk control operation.</summary>
public sealed record BulkControlResponse
{
	/// <summary>Gets one result per requested id, in the order the ids were given.</summary>
	public required IReadOnlyList<BulkControlResult> Results { get; init; }
}

/// <summary>Asks for a finished workflow to be run again as a new instance.</summary>
public sealed record RestartWorkflowRequest
{
	/// <summary>Gets a value indicating whether <see cref="Input"/> replaces the original instance's input.</summary>
	public bool OverrideInput { get; init; }

	/// <summary>Gets the new instance's input when <see cref="OverrideInput"/> is set, forwarded byte-exact.</summary>
	/// <remarks>Refused with a <c>400</c> when <see cref="OverrideInput"/> is not set.</remarks>
	public JsonElement? Input { get; init; }

	/// <summary>Gets the id for the new instance, or <see langword="null"/> to have one generated.</summary>
	public string? NewInstanceId { get; init; }
}

/// <summary>Asks for a finished execution to be run again from one of its tasks.</summary>
public sealed record RerunWorkflowRequest
{
	/// <summary>Gets the execution the task was picked in. The request is refused if the instance has moved on from it.</summary>
	public required string ExpectedExecutionId { get; init; }

	/// <summary>Gets the <see cref="WorkflowHistoryEventResponse.SequenceNumber"/> of the record that scheduled the picked task.</summary>
	/// <remarks>A step, sub-workflow, entity call or approval.</remarks>
	public required long SequenceNumber { get; init; }

	/// <summary>Gets the operator-supplied reason, recorded in the new execution's history.</summary>
	public string? Reason { get; init; }
}

/// <summary>What running a finished execution again from one of its tasks would do.</summary>
public sealed record RerunPreviewResponse
{
	/// <summary>Gets the tasks that would run again, in history order; their side effects happen again.</summary>
	/// <remarks>
	/// Approvals asked again are among them, with the <see cref="RerunTaskResponse.Kind"/> <c>ApprovalRequested</c>. The
	/// new execution runs what the workflow asks for then, which need not be these tasks.
	/// </remarks>
	public required IReadOnlyList<RerunTaskResponse> TasksToRun { get; init; }

	/// <summary>Gets the names of the external events the new execution would be given again, one per event.</summary>
	public required IReadOnlyList<string> EventsToDeliver { get; init; }

	/// <summary>Gets the instance ids of the entities whose locks would be released.</summary>
	/// <remarks>One the new execution locks again at once is left held for it.</remarks>
	public required IReadOnlyList<string> LocksToRelease { get; init; }

	/// <summary>Gets the timers that would be set again.</summary>
	/// <remarks>A history records no cancellation, so a canceled timer that never fired is among them.</remarks>
	public required IReadOnlyList<RerunTimerResponse> TimersToSet { get; init; }
}

/// <summary>A task that would run again.</summary>
public sealed record RerunTaskResponse
{
	/// <summary>Gets the sequence number, in the history run again, of the record that scheduled the task.</summary>
	public required long SequenceNumber { get; init; }

	/// <summary>Gets the task's id.</summary>
	public required int TaskId { get; init; }

	/// <summary>Gets the kind of record that scheduled the task, as a <see cref="WorkflowHistoryEventResponse.EventType"/>.</summary>
	/// <remarks><c>StepScheduled</c>, <c>SubWorkflowCreated</c>, <c>EntityCallScheduled</c> or <c>ApprovalRequested</c>.</remarks>
	public required string Kind { get; init; }

	/// <summary>Gets the step or sub-workflow name, the entity operation name, or the approving group's name.</summary>
	public required string Name { get; init; }
}

/// <summary>A timer that would be set again.</summary>
public sealed record RerunTimerResponse
{
	/// <summary>Gets the timer's identifier: the event id of the history record that created it.</summary>
	public required int TimerId { get; init; }

	/// <summary>Gets the name of the event whose receive this timer limits, or <see langword="null"/> for any other timer.</summary>
	public string? EventName { get; init; }

	/// <summary>Gets a value indicating whether this timer is the execution deadline.</summary>
	public required bool IsExecutionDeadline { get; init; }

	/// <summary>Gets the instant the execution deadline keeps, or <see langword="null"/> for any other timer.</summary>
	/// <remarks>Another timer is set for the time it had left when the picked task was asked for, counted from when the request is applied.</remarks>
	public DateTimeOffset? FireAt { get; init; }
}

/// <summary>A signal to send to a durable entity.</summary>
public sealed record SignalEntityRequest
{
	/// <summary>Gets the name of the operation to invoke.</summary>
	public required string Operation { get; init; }

	/// <summary>Gets the operation's input, forwarded byte-exact.</summary>
	public JsonElement? Input { get; init; }

	/// <summary>Gets the instant before which the signal must not be delivered, or <see langword="null"/> to deliver it as soon as possible.</summary>
	public DateTimeOffset? DeliverAt { get; init; }
}

/// <summary>A call to make on a durable entity, whose reply the caller wants.</summary>
public sealed record CallEntityRequest
{
	/// <summary>Gets the name of the operation to invoke.</summary>
	public required string Operation { get; init; }

	/// <summary>Gets the operation's input.</summary>
	public JsonElement? Input { get; init; }
}

/// <summary>One worker serving a task hub.</summary>
public sealed record WorkerResponse
{
	/// <summary>Gets the id the worker is listed under, which often holds its host name.</summary>
	public required string WorkerId { get; init; }

	/// <summary>Gets how often the worker sends a heartbeat.</summary>
	public required TimeSpan HeartbeatInterval { get; init; }

	/// <summary>Gets when the worker last registered.</summary>
	public required DateTimeOffset RegisteredAt { get; init; }

	/// <summary>Gets when the worker was last heard from.</summary>
	public required DateTimeOffset LastHeartbeatAt { get; init; }

	/// <summary>Gets whether the worker has been silent for more than three heartbeat intervals.</summary>
	public required bool IsStale { get; init; }

	/// <summary>Gets the workflows and entities the worker runs.</summary>
	public required IReadOnlyList<WorkerDefinitionResponse> Definitions { get; init; }
}

/// <summary>One workflow or entity a worker runs.</summary>
public sealed record WorkerDefinitionResponse
{
	/// <summary>Gets what it is: <c>Workflow</c> or <c>Entity</c>.</summary>
	/// <remarks>A string rather than an enum, for the same reason as <see cref="WorkflowInstanceResponse.Status"/>.</remarks>
	public required string Kind { get; init; }

	/// <summary>Gets its registered name.</summary>
	public required string Name { get; init; }

	/// <summary>Gets its registered version, absent for an unversioned one.</summary>
	public string? Version { get; init; }
}

/// <summary>A workflow or entity some healthy worker of the task hub can run.</summary>
public sealed record DefinitionResponse
{
	/// <summary>Gets what it is: <c>Workflow</c>, which can be started, or <c>Entity</c>, which can be signalled and called.</summary>
	/// <remarks>A string rather than an enum, for the same reason as <see cref="WorkflowInstanceResponse.Status"/>.</remarks>
	public required string Kind { get; init; }

	/// <summary>Gets its registered name.</summary>
	public required string Name { get; init; }

	/// <summary>Gets its registered version, absent for an unversioned one.</summary>
	public string? Version { get; init; }

	/// <summary>Gets the JSON Schema of its input, absent when none is known.</summary>
	public JsonElement? InputSchema { get; init; }

	/// <summary>Gets how many healthy workers run it.</summary>
	public required int WorkerCount { get; init; }
}

/// <summary>Selects the instances a bulk purge deletes. Deletion is unrecoverable.</summary>
/// <remarks>
/// The predicates narrow one another: an instance is purged only when it matches all of the ones given. The API
/// refuses a request whose <see cref="RuntimeStatus"/> is empty or names a status that is not terminal, or whose
/// <see cref="InstanceIds"/> is empty.
/// </remarks>
public sealed record PurgeWorkflowsRequest
{
	/// <summary>Gets the earliest creation time to purge, inclusive.</summary>
	public required DateTimeOffset CreatedTimeFrom { get; init; }

	/// <summary>Gets the latest creation time to purge, inclusive, or <see langword="null"/> for no upper bound.</summary>
	public DateTimeOffset? CreatedTimeTo { get; init; }

	/// <summary>Gets the latest completion time to purge, inclusive, or <see langword="null"/> for no bound.</summary>
	/// <remarks>Set it to purge by how long ago an instance finished; the creation times say only how old it is.</remarks>
	public DateTimeOffset? CompletedTimeTo { get; init; }

	/// <summary>Gets the statuses to purge, by published name: <c>Completed</c>, <c>Failed</c>, <c>Canceled</c> or <c>Terminated</c>.</summary>
	public required IReadOnlyList<string> RuntimeStatus { get; init; }

	/// <summary>Gets the instances to purge, or <see langword="null"/> to purge by the other predicates alone.</summary>
	public IReadOnlyList<string>? InstanceIds { get; init; }

	/// <summary>Gets the most instances to delete in this call, or <see langword="null"/> for no cap.</summary>
	/// <remarks>To drain a larger set, repeat until fewer than this many were deleted.</remarks>
	public int? Limit { get; init; }
}

/// <summary>How many instances a purge removed.</summary>
public sealed record PurgeResponse
{
	/// <summary>Gets the number of instances deleted.</summary>
	public required int DeletedInstanceCount { get; init; }
}

/// <summary>How many workflows match a filter, broken down by run status.</summary>
public sealed record WorkflowCountsResponse
{
	/// <summary>Gets the count for each status that has at least one match.</summary>
	/// <remarks>A status with no matches is absent rather than zero.</remarks>
	public required IReadOnlyDictionary<string, long> CountsByStatus { get; init; }

	/// <summary>Gets the total across every status.</summary>
	public required long Total { get; init; }
}

/// <summary>A durable entity as the REST API reports it.</summary>
public sealed record EntityResponse
{
	/// <summary>Gets the entity's full instance id, in <c>@name@key</c> form.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the entity's name, when the id could be parsed.</summary>
	public string? Name { get; init; }

	/// <summary>Gets the entity's key, when the id could be parsed.</summary>
	public string? Key { get; init; }

	/// <summary>Gets when this entity last changed.</summary>
	public required DateTimeOffset LastModifiedTime { get; init; }

	/// <summary>Gets the entity's state, already serialized, when it was requested.</summary>
	public string? State { get; init; }

	/// <summary>Gets the instance id holding the entity's critical section, or <see langword="null"/> when unlocked.</summary>
	public string? LockedBy { get; init; }

	/// <summary>Gets the number of operations still waiting to be applied.</summary>
	public int BacklogQueueSize { get; init; }
}

/// <summary>One message queued against a durable entity, as reported by its backlog.</summary>
public sealed record EntityBacklogMessageResponse
{
	/// <summary>Gets the store-assigned identifier of this message.</summary>
	public required string MessageId { get; init; }

	/// <summary>Gets the event's discriminator, when it could be read.</summary>
	public string? EventType { get; init; }

	/// <summary>Gets when this message becomes deliverable.</summary>
	public required DateTimeOffset AvailableAt { get; init; }

	/// <summary>Gets when this message was enqueued.</summary>
	public required DateTimeOffset CreatedAt { get; init; }

	/// <summary>Gets the complete message exactly as it was stored.</summary>
	public JsonElement? Raw { get; init; }
}

/// <summary>A page of durable entities.</summary>
public sealed record EntityPageResponse
{
	/// <summary>Gets this page's entities.</summary>
	public required IReadOnlyList<EntityResponse> Entities { get; init; }

	/// <summary>Gets the token that fetches the next page, or <see langword="null"/> at the end.</summary>
	public string? ContinuationToken { get; init; }
}

/// <summary>Asks for a new API key authorizing the store plane of a task hub.</summary>
public sealed record CreateWorkflowApiKeyRequest
{
	/// <summary>Gets an operator-facing label for the key.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the space-delimited scopes the key grants.</summary>
	public required string Scopes { get; init; }
}

/// <summary>A newly created API key, including the raw value that is never reported again.</summary>
public sealed record WorkflowApiKeyCreatedResponse
{
	/// <summary>Gets the key's identifier.</summary>
	public required Guid Id { get; init; }

	/// <summary>Gets the task hub the key authorizes.</summary>
	public required string HubName { get; init; }

	/// <summary>Gets the key's label.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the raw key. A secret: show it to the operator once and keep no copy.</summary>
	public required string RawKey { get; init; }

	/// <summary>Gets the raw key's leading characters, which identify it in a listing.</summary>
	public required string KeyPrefix { get; init; }

	/// <summary>Gets the space-delimited scopes the key grants.</summary>
	public required string Scopes { get; init; }

	/// <summary>Gets when the key was created.</summary>
	public required DateTimeOffset CreatedAt { get; init; }
}

/// <summary>An API key as listed: never its raw value or hash.</summary>
public sealed record WorkflowApiKeyResponse
{
	/// <summary>Gets the key's identifier.</summary>
	public required Guid Id { get; init; }

	/// <summary>Gets the task hub the key authorizes.</summary>
	public required string HubName { get; init; }

	/// <summary>Gets the key's label.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the raw key's leading characters.</summary>
	public required string KeyPrefix { get; init; }

	/// <summary>Gets the space-delimited scopes the key grants.</summary>
	public required string Scopes { get; init; }

	/// <summary>Gets a value indicating whether the key still authenticates.</summary>
	public required bool IsActive { get; init; }

	/// <summary>Gets when the key was created.</summary>
	public required DateTimeOffset CreatedAt { get; init; }

	/// <summary>Gets when the key was last changed.</summary>
	public required DateTimeOffset UpdatedAt { get; init; }
}

/// <summary>The task hubs the deployment serves that the caller may reach.</summary>
public sealed record HubListResponse
{
	/// <summary>Gets the hubs, ordered by name.</summary>
	public required IReadOnlyList<HubResponse> Hubs { get; init; }
}

/// <summary>One task hub.</summary>
public sealed record HubResponse
{
	/// <summary>Gets the name to pass as <c>taskHub</c> on every other operation.</summary>
	public required string Name { get; init; }
}

/// <summary>What this deployment can do, and what this caller may do, as the REST API reports it.</summary>
/// <remarks>
/// <strong>Drives every client's nav and actions, so no page or component needs to reason about auth directly.</strong>
/// <see cref="Features"/> is a deployment-wide capability flag (does the configured store support this at all);
/// <see cref="Authorized"/> is per-caller (may <em>this</em> token do this) and is checked for real against the
/// server's authorization policies, not inferred from the token's shape. An action absent from both is an action a
/// page should not render at all - hidden, not disabled.
/// </remarks>
public sealed record EntrypointResponse
{
	/// <summary>Gets the task hub this document describes.</summary>
	public required string TaskHub { get; init; }

	/// <summary>Gets the capabilities this deployment's configured store actually offers, keyed by <see cref="WorkflowApiFeatureNames"/>.</summary>
	public required IReadOnlyDictionary<string, bool> Features { get; init; }

	/// <summary>Gets, for every policy the API defines, whether the calling principal satisfies it. Keyed by <see cref="WorkflowApiPolicyNames"/>.</summary>
	public required IReadOnlyDictionary<string, bool> Authorized { get; init; }
}

/// <summary>The feature names <see cref="EntrypointResponse.Features"/> reports.</summary>
/// <remarks>
/// Mirrors the API's own <c>WorkflowApiFeatures</c>, which is internal to the server project — see
/// <see cref="EntrypointResponse"/>'s remarks for why the client keeps its own copy rather than sharing the type.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
	Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields; only enforced by CA1707 now that the type is public to cross the library/host boundary.")]
public static class WorkflowApiFeatureNames
{
	/// <summary>Querying and reading workflow instances.</summary>
	public const string WORKFLOW_QUERY = "workflow.query";

	/// <summary>Purging workflow instances.</summary>
	public const string WORKFLOW_PURGE = "workflow.purge";

	/// <summary>Reading durable entities.</summary>
	public const string ENTITY_QUERY = "entity.query";

	/// <summary>Suspending and resuming workflow instances.</summary>
	public const string WORKFLOW_SUSPEND_RESUME = "workflow.suspendResume";

	/// <summary>Counting the workflows created and completed in each interval of a time range.</summary>
	public const string WORKFLOW_TREND = "workflow.trend";

	/// <summary>Listing the recent runs of one workflow with where their steps stand.</summary>
	public const string WORKFLOW_RUNS = "workflow.runs";

	/// <summary>Listing the child workflows of an execution.</summary>
	public const string WORKFLOW_CHILDREN = "workflow.children";

	/// <summary>Totalling the durable entities a list request matches.</summary>
	public const string ENTITY_COUNT = "entity.count";

	/// <summary>
	/// Cleaning up only the entities a request names, which it requires. A server without it ignores
	/// <see cref="EntityCleanupApplyRequest.InstanceIds"/> and deletes every entity that qualifies, so a request is sent
	/// only to a server that reports this feature.
	/// </summary>
	public const string ENTITY_CLEANUP_BY_ID = "entity.cleanupByIds";

	/// <summary>
	/// Creating hidden instances and asking reads to include them. A server without it ignores <c>includeHidden</c> and
	/// <see cref="StartWorkflowRequest.IsHidden"/>, so a client offers either only where the entrypoint reports this
	/// feature.
	/// </summary>
	public const string WORKFLOW_HIDDEN = "workflow.hidden";

	/// <summary>Reading history a page at a time, as a summary, and one event at a time.</summary>
	public const string WORKFLOW_HISTORY_SUMMARY = "workflow.historySummary";

	/// <summary>Reading what an instance is waiting for.</summary>
	public const string WORKFLOW_PENDING = "workflow.pending";

	/// <summary>Reading what an execution's workflow and steps logged: the hub's store keeps logs.</summary>
	public const string WORKFLOW_LOGS = "workflow.logs";

	/// <summary>Telling queued steps from running ones: the hub's store can read its step queue.</summary>
	public const string WORKFLOW_STEP_STATES = "workflow.stepStates";

	/// <summary>Listing the task hubs the deployment serves.</summary>
	public const string HUB_LIST = "hub.list";

	/// <summary>The admin plane is mapped, so hubs can be created and deleted.</summary>
	public const string ADMIN = "admin";

	/// <summary>The admin plane is mapped and a dynamic API-key store is registered, so keys can be created, listed and revoked.</summary>
	public const string ADMIN_API_KEYS = "admin.apiKeys";

	/// <summary>The admin plane is mapped and this hub's store can run maintenance.</summary>
	public const string ADMIN_MAINTENANCE = "admin.maintenance";

	/// <summary>Terminating, suspending and resuming several instances in one request.</summary>
	public const string WORKFLOW_BULK_CONTROL = "workflow.bulkControl";

	/// <summary>Running a finished instance again as a new one.</summary>
	public const string WORKFLOW_RESTART = "workflow.restart";

	/// <summary>Running a finished execution again from one of its tasks: the hub's store can revive a finished instance.</summary>
	public const string WORKFLOW_RERUN = "workflow.rerun";

	/// <summary>Signalling a durable entity.</summary>
	public const string ENTITY_SIGNAL = "entity.signal";

	/// <summary>The approval routes are mapped and this hub's store keeps approvals.</summary>
	public const string APPROVALS = "approvals";

	/// <summary>Listing the workers of the hub: the hub's store keeps a worker registry.</summary>
	public const string WORKER_LIST = "worker.list";

	/// <summary>Listing what the hub's workers can run: the hub's store keeps a worker registry.</summary>
	public const string DEFINITION_LIST = "definition.list";

	/// <summary>
	/// Calling a durable entity and reading its reply: the hub's store keeps a worker registry. A call still answers
	/// <c>501</c> when no healthy worker runs entity calls.
	/// </summary>
	public const string ENTITY_CALL = "entity.call";

	/// <summary>
	/// Following an instance as server-sent events instead of polling: the hub's store implements the change feed. Where it
	/// is missing, or false, read on a timer. A client that reads the stream through a forwarder sends
	/// <c>Accept: text/event-stream</c>, which <see cref="WorkflowApiEventExtensions"/> does.
	/// </summary>
	public const string WORKFLOW_EVENTS = "workflow.events";
}

/// <summary>The policy names <see cref="EntrypointResponse.Authorized"/> reports.</summary>
/// <remarks>
/// Mirrors the API's own <c>WorkflowApiPolicies</c>, which is internal to the server project — one named policy
/// per operation, fine-grained rather than a coarse role model.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores",
	Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields; only enforced by CA1707 now that the type is public to cross the library/host boundary.")]
public static class WorkflowApiPolicyNames
{
	/// <summary>Reads the API's own discovery document.</summary>
	public const string DISCOVERY_READ = "workflow.discovery.read";

	/// <summary>Lists the task hubs the deployment serves. A bearer token only, never an API key.</summary>
	public const string HUBS_LIST = "workflow.hubs.list";

	/// <summary>Lists and searches workflow instances.</summary>
	public const string WORKFLOWS_LIST = "workflow.workflows.list";

	/// <summary>Reads a single workflow instance, its executions, its history, or what it is waiting for.</summary>
	public const string WORKFLOWS_READ = "workflow.workflows.read";

	/// <summary>Creates a workflow instance.</summary>
	public const string WORKFLOWS_CREATE = "workflow.workflows.create";

	/// <summary>Terminates, suspends, resumes, rewinds, or runs again from a task a workflow instance.</summary>
	public const string WORKFLOWS_CONTROL = "workflow.workflows.control";

	/// <summary>Raises an external event against a workflow instance.</summary>
	public const string WORKFLOWS_RAISE_EVENT = "workflow.workflows.raiseEvent";

	/// <summary>Purges one workflow instance, or many by filter.</summary>
	public const string WORKFLOWS_PURGE = "workflow.workflows.purge";

	/// <summary>Reads what an execution's workflow and steps logged. <see cref="WORKFLOWS_READ"/> does not include it.</summary>
	public const string LOGS_READ = "workflow.logs.read";

	/// <summary>Lists, searches, and reads durable entities.</summary>
	public const string ENTITIES_READ = "workflow.entities.read";

	/// <summary>Deletes entities, and runs entity storage cleanup.</summary>
	public const string ENTITIES_CLEAN = "workflow.entities.clean";

	/// <summary>Force-releases a stuck durable-entity critical-section lock.</summary>
	public const string ENTITIES_CONTROL = "workflow.entities.control";

	/// <summary>Signals a durable entity, which creates it if it does not exist.</summary>
	public const string ENTITIES_SIGNAL = "workflow.entities.signal";

	/// <summary>Lists the workers serving a task hub.</summary>
	public const string WORKERS_READ = "workflow.workers.read";

	/// <summary>Lists and reads the approvals of the caller's approval groups.</summary>
	public const string APPROVALS_READ = "workflow.approvals.read";

	/// <summary>Approves or denies an approval of one of the caller's approval groups. A signed-in user only.</summary>
	public const string APPROVALS_DECIDE = "workflow.approvals.decide";

	/// <summary>Claims, leases, checkpoints, and reads state on the store plane — a worker's credential, not a caller's.</summary>
	public const string STORE = "workflow.store";

	/// <summary>Creates or deletes a task hub's backing resources.</summary>
	public const string ADMIN = "workflow.admin";

	/// <summary>Gets every policy name this API defines, in declaration order.</summary>
	/// <remarks>Mirrors the API's own <c>WorkflowApiPolicies.All</c> — kept in sync by <c>PolicyNames_MatchThePublishedPolicySet</c>.</remarks>
	public static IReadOnlyList<string> All { get; } =
	[
		DISCOVERY_READ,
		HUBS_LIST,
		WORKFLOWS_LIST,
		WORKFLOWS_READ,
		WORKFLOWS_CREATE,
		WORKFLOWS_CONTROL,
		WORKFLOWS_RAISE_EVENT,
		WORKFLOWS_PURGE,
		LOGS_READ,
		ENTITIES_READ,
		ENTITIES_CLEAN,
		ENTITIES_CONTROL,
		ENTITIES_SIGNAL,
		WORKERS_READ,
		APPROVALS_READ,
		APPROVALS_DECIDE,
		STORE,
		ADMIN,
	];
}

/// <summary>Asks the API which entities need cleaning up. A report, not an instruction — see <see cref="EntityCleanupResponse"/>.</summary>
public sealed record EntityCleanupRequest
{
	/// <summary>Gets a value indicating whether entities holding locks whose owner no longer exists are reported.</summary>
	public required bool ReleaseOrphanedLocks { get; init; }

	/// <summary>Gets a value indicating whether entities with no state and no pending work are reported.</summary>
	public required bool RemoveEmptyEntities { get; init; }

	/// <summary>Gets how long an empty entity must have been idle before it is reported, or <see langword="null"/> to apply no minimum.</summary>
	public TimeSpan? EmptyEntityIdleWindow { get; init; }
}

/// <summary>The entities a cleanup sweep reported as candidates.</summary>
/// <remarks>Advisory only: nothing is deleted or unlocked by asking. See <see cref="IWorkflowApiClient.ApplyEntityCleanupAsync"/> to act on the report.</remarks>
public sealed record EntityCleanupResponse
{
	/// <summary>Gets the entities holding a lock whose owner may be gone.</summary>
	public required IReadOnlyList<string> InstanceIdsWithOrphanedLocks { get; init; }

	/// <summary>Gets the entities with no state, no lock, no backlog and no mail waiting.</summary>
	public required IReadOnlyList<string> EmptyEntityInstanceIds { get; init; }
}

/// <summary>Asks the API to delete the entities it names that currently match an empty-entity cleanup filter. Unrecoverable.</summary>
public sealed record EntityCleanupApplyRequest
{
	/// <summary>Gets the only entities that may be deleted.</summary>
	/// <remarks>
	/// It narrows and never widens: a named entity is deleted only if it still qualifies, and one not named is never
	/// deleted. The API answers <c>400</c> to a request without the list or with an empty one, and never falls back to
	/// every entity that qualifies. Send it only where <see cref="EntrypointResponse.Features"/> reports
	/// <see cref="WorkflowApiFeatureNames.ENTITY_CLEANUP_BY_ID"/>.
	/// </remarks>
	public required IReadOnlyList<string> InstanceIds { get; init; }

	/// <summary>Gets how long an empty entity must have been idle before it is deleted, or <see langword="null"/> to apply no minimum.</summary>
	public TimeSpan? EmptyEntityIdleWindow { get; init; }

	/// <summary>Gets the maximum number of entities to delete in this call, or <see langword="null"/> for unbounded.</summary>
	public int? Limit { get; init; }
}

/// <summary>The entities a cleanup apply call actually deleted.</summary>
/// <remarks>
/// May report fewer entities than a prior <see cref="EntityCleanupResponse"/> scan did — a message can arrive
/// for one of them in the time between the scan and this call, which apply re-checks before deleting anything.
/// </remarks>
public sealed record EntityCleanupApplyResponse
{
	/// <summary>Gets the entities that were actually deleted.</summary>
	public required IReadOnlyList<string> DeletedInstanceIds { get; init; }
}

/// <summary>One approval a workflow asked for, as the REST API reports it.</summary>
public sealed record WorkflowApprovalResponse
{
	/// <summary>Gets the approval's identifier, which a decision names.</summary>
	public required string ApprovalId { get; init; }

	/// <summary>Gets the instance that asked.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the execution that asked. A decision is only good for this one.</summary>
	public required string ExecutionId { get; init; }

	/// <summary>Gets the event id of the request in that execution's history.</summary>
	public required int TaskScheduledId { get; init; }

	/// <summary>Gets the group asked to decide.</summary>
	public required string GroupName { get; init; }

	/// <summary>Gets everything an approver needs to decide.</summary>
	public required string Description { get; init; }

	/// <summary>Gets when the approval was asked for.</summary>
	public required DateTimeOffset RequestedAt { get; init; }

	/// <summary>Gets when the approval expires.</summary>
	public required DateTimeOffset ExpiresAt { get; init; }

	/// <summary>Gets where the approval stands, as its published name: <c>Pending</c>, <c>Approved</c>, <c>Denied</c>, <c>TimedOut</c> or <c>Closed</c>.</summary>
	/// <remarks>A string rather than an enum, for the same reason as <see cref="WorkflowInstanceResponse.Status"/>.</remarks>
	public required string Status { get; init; }

	/// <summary>Gets the reason given with the decision, when one was.</summary>
	public string? Reason { get; init; }

	/// <summary>Gets who decided, or <see langword="null"/> while pending, after an expiry or a close, or when nobody was named.</summary>
	public string? DecidedBy { get; init; }

	/// <summary>Gets when the approval stopped being pending, or <see langword="null"/> while it is.</summary>
	public DateTimeOffset? CompletedAt { get; init; }
}

/// <summary>A page of approvals, oldest request first.</summary>
public sealed record WorkflowApprovalPageResponse
{
	/// <summary>Gets this page's approvals.</summary>
	public required IReadOnlyList<WorkflowApprovalResponse> Approvals { get; init; }

	/// <summary>Gets the token that fetches the next page, or <see langword="null"/> at the end.</summary>
	/// <remarks>A token does not promise that the next page is non-empty.</remarks>
	public string? ContinuationToken { get; init; }
}

/// <summary>A decision on an approval.</summary>
public sealed record DecideApprovalRequest
{
	/// <summary>Gets the decision, by its published name: <c>Approve</c> or <c>Deny</c>.</summary>
	public required string Decision { get; init; }

	/// <summary>Gets why. Required to deny, optional to approve.</summary>
	/// <remarks>Recorded in the instance's history, which anyone allowed to read the instance can see: put no secret in it.</remarks>
	public string? Reason { get; init; }
}
