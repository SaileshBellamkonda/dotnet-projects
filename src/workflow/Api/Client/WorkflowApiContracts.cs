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

	/// <summary>Gets <c>Queued</c> while the step waits for a worker, <c>Waiting</c> while a limit, running cap or rate holds it back, or <c>Running</c> while a worker holds it.</summary>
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

	/// <summary>Gets the fairness key of the instance.</summary>
	/// <value>
	/// At most 200 characters. The server ignores it unless <see cref="EntrypointResponse.Features"/> reports
	/// <see cref="WorkflowApiFeatureNames.WORKFLOW_FAIRNESS_KEY"/>.
	/// </value>
	public string? FairnessKey { get; init; }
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

/// <summary>How many workflows match a filter, broken down by run status.</summary>
public sealed record WorkflowCountsResponse
{
	/// <summary>Gets the count for each status that has at least one match.</summary>
	/// <remarks>A status with no matches is absent rather than zero.</remarks>
	public required IReadOnlyDictionary<string, long> CountsByStatus { get; init; }

	/// <summary>Gets the total across every status.</summary>
	public required long Total { get; init; }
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
