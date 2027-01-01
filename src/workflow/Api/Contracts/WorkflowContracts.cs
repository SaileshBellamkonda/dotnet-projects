// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Contracts;

/// <summary>A page of workflow instances.</summary>
internal sealed record WorkflowPageResponse
{
	/// <summary>Gets this page's instances.</summary>
	public required IReadOnlyList<WorkflowInstanceResponse> Instances { get; init; }

	/// <summary>Gets the token that fetches the next page, or <see langword="null"/> at the end.</summary>
	public string? ContinuationToken { get; init; }
}

/// <summary>How many workflows match a filter, broken down by run status.</summary>
/// <remarks>
/// Counted against the same filter the list endpoint would use, minus paging. A count honouring a different
/// filter than the rows beside it is worse than no count: the totals disagree with the table and nothing looks
/// broken.
/// </remarks>
internal sealed record WorkflowCountsResponse
{
	/// <summary>Gets the count for each status that has at least one match.</summary>
	/// <remarks>
	/// Keyed by the status NAME rather than its ordinal, so the JSON is self-describing and matches how the status
	/// reaches the wire everywhere else here. A status with no matches is absent rather than zero.
	/// </remarks>
	public required IReadOnlyDictionary<string, long> CountsByStatus { get; init; }

	/// <summary>Gets the total across every status.</summary>
	public required long Total { get; init; }
}

/// <summary>How many workflows were created and completed in each interval of a time range.</summary>
internal sealed record WorkflowTrendResponse
{
	/// <summary>Gets every interval of the range, oldest first, including those with nothing in them.</summary>
	public required IReadOnlyList<WorkflowTrendBucketResponse> Buckets { get; init; }
}

/// <summary>What happened in one interval of a trend.</summary>
internal sealed record WorkflowTrendBucketResponse
{
	/// <summary>Gets the start of the interval, in UTC. It ends where the next one starts, or at the end of the range.</summary>
	public required DateTime Start { get; init; }

	/// <summary>Gets the number of workflows created in the interval.</summary>
	public required long Created { get; init; }

	/// <summary>Gets the number of workflows that completed in the interval, keyed by the status name they ended in.</summary>
	/// <remarks>A status with no completions is absent rather than zero.</remarks>
	public required IReadOnlyDictionary<string, long> CompletedByStatus { get; init; }
}

/// <summary>One recorded history event.</summary>
/// <remarks>
/// <strong>A hybrid on purpose.</strong> There are 27 concrete history record types behind 28 discriminator
/// values, and they are plain classes rather than records, so a per-subtype DTO tree would be 27 hand-maintained
/// mappings that drift the moment a record gains a property. The common fields are typed because every consumer
/// needs them; <see cref="Raw"/> carries the event losslessly for the rest.
/// </remarks>
internal sealed record WorkflowHistoryEventResponse
{
	/// <summary>Gets this event's zero-based position within its execution's history.</summary>
	public required long SequenceNumber { get; init; }

	/// <summary>Gets the event's discriminator, when it could be read.</summary>
	public string? EventType { get; init; }

	/// <summary>Gets the event's identifier within its execution.</summary>
	public int? EventId { get; init; }

	/// <summary>Gets when the event was recorded.</summary>
	public DateTime? Timestamp { get; init; }

	/// <summary>Gets the complete event exactly as it was stored, or an abridged copy of it in a summary read.</summary>
	/// <remarks>
	/// The escape hatch, and the reason this endpoint loses nothing. A consumer that understands a specific record
	/// type reads it from here; the typed fields above exist so that consumers which do not still get something
	/// orderable and filterable. A summary read leaves out the payload members (<c>input</c>, <c>result</c>,
	/// <c>data</c>) and cuts every other long string short; read the one event to get it in full.
	/// </remarks>
	public JsonElement? Raw { get; init; }

	/// <summary>Gets the start of the event's payload, in a summary read of an event that has one.</summary>
	public string? PayloadPreview { get; init; }

	/// <summary>Gets the size of the whole payload in UTF-8 bytes, in a summary read of an event that has one.</summary>
	public long? PayloadSize { get; init; }
}

/// <summary>What a workflow instance's current execution is waiting for.</summary>
internal sealed record WorkflowPendingResponse
{
	/// <summary>Gets the names of the events being waited for, or <see langword="null"/> when that is not known.</summary>
	/// <remarks>
	/// Written even when <see langword="null"/>, so that "not known" is never read as "none". Empty once the instance has
	/// finished; otherwise as <see cref="WorkflowSnapshot.PendingEvents"/> publishes them.
	/// </remarks>
	[JsonIgnore(Condition = JsonIgnoreCondition.Never)]
	public IReadOnlyList<string>? Events { get; init; }

	/// <summary>Gets the timers that have not fired, in the order they were created. Empty once the instance has finished.</summary>
	public required IReadOnlyList<WorkflowPendingTimerResponse> Timers { get; init; }
}

/// <summary>A timer that was created and has not fired.</summary>
internal sealed record WorkflowPendingTimerResponse
{
	/// <summary>Gets the timer's identifier: the event id of the history record that created it.</summary>
	public required int TimerId { get; init; }

	/// <summary>Gets the instant the timer is due.</summary>
	public required DateTime FireAt { get; init; }

	/// <summary>Gets the name of the event whose receive this timer limits, or <see langword="null"/> for any other timer.</summary>
	public string? EventName { get; init; }

	/// <summary>Gets a value indicating whether this timer is the execution deadline, which fails the instance when it fires.</summary>
	public required bool IsExecutionDeadline { get; init; }
}

/// <summary>The scheduled steps of a workflow instance that the step queue still holds.</summary>
internal sealed record WorkflowPendingStepsResponse
{
	/// <summary>Gets the steps, in the order they were scheduled, or <see langword="null"/> when that is not known.</summary>
	/// <remarks>Written even when <see langword="null"/>, so that "not known" is never read as "none".</remarks>
	[JsonIgnore(Condition = JsonIgnoreCondition.Never)]
	public IReadOnlyList<WorkflowPendingStepResponse>? Steps { get; init; }
}

/// <summary>A scheduled step that is queued or running.</summary>
internal sealed record WorkflowPendingStepResponse
{
	/// <summary>Gets the step's task id: the event id of the history record that scheduled it.</summary>
	public required int TaskId { get; init; }

	/// <summary>Gets the step's registered name.</summary>
	public required string Name { get; init; }

	/// <summary>Gets <c>Queued</c> while the step waits for a worker, <c>Waiting</c> while a limit, running cap or rate holds it back, or <c>Running</c> while a worker holds it.</summary>
	public required string State { get; init; }
}

/// <summary>The request to start a workflow.</summary>
internal sealed record StartWorkflowRequest
{
	/// <summary>Gets the registered workflow name to start.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the workflow version, or <see langword="null"/> for the unversioned registration.</summary>
	public string? Version { get; init; }

	/// <summary>Gets the instance id to use, or <see langword="null"/> to have one generated.</summary>
	public string? InstanceId { get; init; }

	/// <summary>Gets the workflow's input.</summary>
	/// <remarks>
	/// Accepted as raw JSON and forwarded byte-exact. Binding it to <see cref="JsonElement"/> rather than a typed
	/// shape is what keeps unicode, large integers and nested nulls intact — a round-trip through any intermediate
	/// representation is where those get quietly rewritten.
	/// </remarks>
	public JsonElement? Input { get; init; }

	/// <summary>Gets the user-supplied, queryable key/value tags to attach to the instance, or <see langword="null"/> for none.</summary>
	/// <remarks>See <see cref="StartWorkflowOptions.Tags"/> for the count/length limits a request violating them is rejected for.</remarks>
	public IReadOnlyDictionary<string, string>? Tags { get; init; }

	/// <summary>Gets the UTC instant to defer the instance's first dispatch until, or <see langword="null"/> to start immediately.</summary>
	public DateTime? StartAt { get; init; }

	/// <summary>Gets the status an existing same-ID instance must be in for this call to replace it, or <see langword="null"/> to never replace one.</summary>
	/// <remarks>Must be a terminal status, and requires <see cref="InstanceId"/> to be set -- both violations are rejected with a 400.</remarks>
	public WorkflowStatus? ReuseIfStatus { get; init; }

	/// <summary>Gets a value indicating whether the instance is created hidden; <see langword="false"/> by default.</summary>
	/// <remarks><see langword="true"/> creates an instance that lists, counts, trends and recent runs leave out. See <see cref="StartWorkflowOptions.IsHidden"/>.</remarks>
	public bool IsHidden { get; init; }

	/// <summary>Gets the fairness key of the instance, at most 200 characters.</summary>
	/// <remarks>Read only where <see cref="Configuration.WorkflowApiOptions.AllowCallerFairnessKey"/> is on.</remarks>
	public string? FairnessKey { get; init; }
}

/// <summary>The identity of a newly started workflow.</summary>
internal sealed record StartWorkflowResponse
{
	/// <summary>Gets the started instance's id.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the started execution's id.</summary>
	public string? ExecutionId { get; init; }
}

/// <summary>A reason supplied with a control operation.</summary>
internal sealed record ControlRequest
{
	/// <summary>Gets the operator-supplied reason, recorded in history.</summary>
	public string? Reason { get; init; }
}

/// <summary>The instances one bulk terminate, suspend or resume acts on.</summary>
internal sealed record BulkControlRequest
{
	/// <summary>Gets the instance ids, from 1 to 100 of them.</summary>
	public required IReadOnlyList<string> InstanceIds { get; init; }

	/// <summary>Gets the operator-supplied reason, recorded in each instance's history.</summary>
	public string? Reason { get; init; }
}

/// <summary>What a bulk control operation did with one instance.</summary>
internal enum BulkControlOutcome
{
	/// <summary>The request is queued. It is applied when the instance is next dispatched.</summary>
	Accepted,

	/// <summary>No instance has this id, so nothing was sent.</summary>
	NotFound,

	/// <summary>The instance has already finished, so nothing was sent.</summary>
	Finished,

	/// <summary>The id cannot be controlled: it is blank or names a durable entity.</summary>
	Rejected,

	/// <summary>The store failed while the instance was being read or the request queued.</summary>
	Failed,
}

/// <summary>The outcome of a bulk control operation for one requested id.</summary>
internal sealed record BulkControlResult
{
	/// <summary>Gets the instance id as it was requested.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets what happened.</summary>
	public required BulkControlOutcome Outcome { get; init; }
}

/// <summary>The outcomes of a bulk control operation.</summary>
internal sealed record BulkControlResponse
{
	/// <summary>Gets one result per requested id, in the order the ids were given.</summary>
	public required IReadOnlyList<BulkControlResult> Results { get; init; }
}

/// <summary>Asks for a finished workflow to be run again as a new instance.</summary>
internal sealed record RestartWorkflowRequest
{
	/// <summary>Gets a value indicating whether <see cref="Input"/> replaces the original instance's input.</summary>
	public bool OverrideInput { get; init; }

	/// <summary>Gets the new instance's input when <see cref="OverrideInput"/> is set, forwarded byte-exact.</summary>
	/// <remarks>Refused with a <c>400</c> when <see cref="OverrideInput"/> is not set, so that it is never silently ignored.</remarks>
	public JsonElement? Input { get; init; }

	/// <summary>Gets the id for the new instance, or <see langword="null"/> to have one generated.</summary>
	public string? NewInstanceId { get; init; }
}

/// <summary>The request to run a finished execution again from one of its tasks.</summary>
internal sealed record RerunWorkflowRequest
{
	/// <summary>Gets the execution the task was picked in. The request is refused if the instance has moved on from it.</summary>
	public required string ExpectedExecutionId { get; init; }

	/// <summary>Gets the sequence number, in that execution's history, of the record that scheduled the picked task.</summary>
	public required long SequenceNumber { get; init; }

	/// <summary>Gets the operator-supplied reason, recorded in the new execution's history.</summary>
	public string? Reason { get; init; }
}

/// <summary>A task that would run again.</summary>
internal sealed record RerunTaskResponse
{
	/// <summary>Gets the sequence number, in the history run again, of the record that scheduled the task.</summary>
	public required long SequenceNumber { get; init; }

	/// <summary>Gets the task's id.</summary>
	public required int TaskId { get; init; }

	/// <summary>Gets the kind of record that scheduled the task.</summary>
	public required WorkflowEventType Kind { get; init; }

	/// <summary>Gets the step or sub-workflow name, the entity operation name, or the approving group's name.</summary>
	public required string Name { get; init; }
}

/// <summary>A timer that would be set again.</summary>
internal sealed record RerunTimerResponse
{
	/// <summary>Gets the timer's identifier: the event id of the history record that created it.</summary>
	public required int TimerId { get; init; }

	/// <summary>Gets the name of the event whose receive this timer limits, or <see langword="null"/> for any other timer.</summary>
	public string? EventName { get; init; }

	/// <summary>Gets a value indicating whether this timer is the execution deadline.</summary>
	public required bool IsExecutionDeadline { get; init; }

	/// <summary>Gets the instant the execution deadline keeps, or <see langword="null"/> for any other timer.</summary>
	/// <remarks>Another timer is set for the time it had left when the picked task was asked for, counted from when the request is applied.</remarks>
	public DateTime? FireAt { get; init; }
}

/// <summary>A signal to send to a durable entity.</summary>
internal sealed record SignalEntityRequest
{
	/// <summary>Gets the name of the operation to invoke.</summary>
	public required string Operation { get; init; }

	/// <summary>Gets the operation's input, forwarded byte-exact.</summary>
	public JsonElement? Input { get; init; }

	/// <summary>Gets the instant before which the signal must not be delivered, or <see langword="null"/> to deliver it as soon as possible.</summary>
	public DateTimeOffset? DeliverAt { get; init; }
}

/// <summary>A call to make on a durable entity, whose reply the caller wants.</summary>
internal sealed record CallEntityRequest
{
	/// <summary>Gets the name of the operation to invoke.</summary>
	public required string Operation { get; init; }

	/// <summary>Gets the operation's input.</summary>
	public JsonElement? Input { get; init; }
}

/// <summary>How many instances a purge removed.</summary>
internal sealed record PurgeResponse
{
	/// <summary>Gets the number of instances deleted.</summary>
	public required int DeletedInstanceCount { get; init; }
}

/// <summary>A page of durable entities.</summary>
internal sealed record EntityPageResponse
{
	/// <summary>Gets this page's entities.</summary>
	public required IReadOnlyList<EntityResponse> Entities { get; init; }

	/// <summary>Gets the token that fetches the next page, or <see langword="null"/> at the end.</summary>
	public string? ContinuationToken { get; init; }
}

/// <summary>One message queued against a durable entity, as reported by its backlog.</summary>
internal sealed record EntityBacklogMessageResponse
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
	/// <remarks>The escape hatch, matching <see cref="WorkflowHistoryEventResponse.Raw"/>'s same reasoning.</remarks>
	public JsonElement? Raw { get; init; }
}

/// <summary>The entities a cleanup sweep reported as candidates.</summary>
internal sealed record EntityCleanupResponse
{
	/// <summary>Gets the entities holding a lock whose owner may be gone.</summary>
	public required IReadOnlyList<string> InstanceIdsWithOrphanedLocks { get; init; }

	/// <summary>Gets the entities with no state, no lock, no backlog and no mail waiting.</summary>
	public required IReadOnlyList<string> EmptyEntityInstanceIds { get; init; }
}

/// <summary>The entities a cleanup apply call actually deleted.</summary>
internal sealed record EntityCleanupApplyResponse
{
	/// <summary>Gets the entities that were actually deleted.</summary>
	public required IReadOnlyList<string> DeletedInstanceIds { get; init; }
}

/// <summary>The task hubs this deployment serves that the caller may reach.</summary>
internal sealed record TaskHubListResponse
{
	/// <summary>Gets the hubs, ordered by name.</summary>
	public required IReadOnlyList<TaskHubResponse> Hubs { get; init; }
}

/// <summary>One task hub.</summary>
internal sealed record TaskHubResponse
{
	/// <summary>Gets the name that addresses this hub in the <c>{taskHub}</c> route segment.</summary>
	public required string Name { get; init; }
}

/// <summary>What this deployment can do, and what this caller may do, reported by the discovery entrypoint.</summary>
internal sealed record EntrypointResponse
{
	/// <summary>Gets the task hub this document describes.</summary>
	public required string TaskHub { get; init; }

	/// <summary>Gets the capabilities this deployment's configured store actually offers.</summary>
	/// <remarks>
	/// Reported rather than assumed, so the screens, in either Blazor render mode, can render nav and actions without hardcoded
	/// backend knowledge — and so an operation this build maps but cannot service reads as unavailable rather than
	/// as broken.
	/// </remarks>
	public required IReadOnlyDictionary<string, bool> Features { get; init; }

	/// <summary>Gets, for every named policy this API defines, whether the calling principal satisfies it.</summary>
	/// <remarks>
	/// This is what lets a client hide an action the caller is not authorized for instead of showing it disabled —
	/// each policy is evaluated for real against the caller, including the authentication scheme the policy is
	/// pinned to, so a deployment-wide feature flag and a per-caller permission never get confused with each other.
	/// Every key from <see cref="Security.WorkflowApiPolicies.All"/> is present.
	/// </remarks>
	public required IReadOnlyDictionary<string, bool> Authorized { get; init; }
}

/// <summary>Serializer context hints for payload passthrough.</summary>
internal static class PayloadPassthrough
{
	/// <summary>Renders an inbound JSON payload as the string the engine stores.</summary>
	/// <param name="payload">The payload as it arrived, or <see langword="null"/>.</param>
	/// <returns>The payload's exact text, or <see langword="null"/>.</returns>
	/// <remarks>
	/// <c>GetRawText</c> rather than a re-serialize. Re-serializing would normalize number formats and escape
	/// sequences, so a payload that round-tripped through this API would stop being byte-identical to the one the
	/// caller sent — which is the one property a passthrough owes.
	/// </remarks>
	public static string? ToStoredText(JsonElement? payload)
		=> payload is { } element && element.ValueKind != JsonValueKind.Undefined
			? element.GetRawText()
			: null;
}
