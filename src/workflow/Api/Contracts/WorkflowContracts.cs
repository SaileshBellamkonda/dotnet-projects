// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Api.Contracts;

/// <summary>
/// A workflow instance as this API reports it.
/// </summary>
/// <remarks>
/// <strong>Mapped from <see cref="WorkflowSnapshot"/> rather than reusing it, deliberately.</strong> The engine
/// model carries <c>[JsonPropertyName]</c> pins that fix its persisted wire names — <c>Instance</c>
/// serializes as <c>orchestrationInstance</c>, <c>Parent</c> as <c>parentInstance</c>, <c>Status</c> as
/// <c>orchestrationStatus</c>, and — worst of the four — <c>CustomStatus</c> as plain <c>status</c>, so the two
/// status fields read as each other's. Reusing the type would publish all of that into the public contract and
/// into three generated clients, permanently and un-renameably. The mapping cost is one method; the alternative
/// is a wire format nobody chose.
/// </remarks>
internal sealed record WorkflowInstanceResponse
{
	/// <summary>Gets the instance identifier.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the identifier of the execution generation this describes.</summary>
	public string? ExecutionId { get; init; }

	/// <summary>Gets the registered workflow name.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the workflow version, when one was recorded.</summary>
	public string? Version { get; init; }

	/// <summary>Gets the instance's runtime status.</summary>
	public required WorkflowStatus Status { get; init; }

	/// <summary>Gets the workflow-published custom status, already serialized.</summary>
	public string? CustomStatus { get; init; }

	/// <summary>Gets the instance's tags.</summary>
	public IReadOnlyDictionary<string, string>? Tags { get; init; }

	/// <summary>Gets when this instance was created.</summary>
	public required DateTime CreatedTime { get; init; }

	/// <summary>Gets when this instance last changed.</summary>
	public required DateTime LastUpdatedTime { get; init; }

	/// <summary>Gets when this instance completed, when it has.</summary>
	public DateTime? CompletedTime { get; init; }

	/// <summary>Gets the instance's input, already serialized.</summary>
	/// <remarks>
	/// Surfaced as a string and never re-parsed. The engine does not guarantee this is JSON — it is whatever the
	/// configured payload serializer wrote — so parsing it here would corrupt a payload this API only forwards.
	/// </remarks>
	public string? Input { get; init; }

	/// <summary>Gets the instance's output, already serialized.</summary>
	/// <remarks>See <see cref="Input"/>: forwarded verbatim, never re-parsed.</remarks>
	public string? Output { get; init; }

	/// <summary>Gets the instance id of the parent workflow, when this is a sub-workflow.</summary>
	public string? ParentInstanceId { get; init; }

	/// <summary>Gets the execution id of the parent workflow that created this one, when this is a sub-workflow.</summary>
	public string? ParentExecutionId { get; init; }

	/// <summary>Gets the UTC instant this execution was scheduled to start, or <see langword="null"/> if it started as soon as claimed.</summary>
	public DateTime? ScheduledStartTime { get; init; }

	/// <summary>Gets a value indicating whether this instance is hidden.</summary>
	/// <remarks>
	/// A hidden instance is left out of lists, counts, trends and recent runs unless the read asks for hidden instances,
	/// and is always returned by its id and among the children of its parent.
	/// </remarks>
	public bool IsHidden { get; init; }

	/// <summary>Gets why this execution failed, when it did.</summary>
	/// <remarks>Reported by the single-instance and execution reads only, never by the list. See <see cref="ListRow"/>.</remarks>
	public WorkflowFailureResponse? FailureDetails { get; init; }

	/// <summary>Maps an engine snapshot onto a list row, which never says why an instance failed.</summary>
	/// <param name="snapshot">The snapshot to map.</param>
	/// <returns>The mapped row.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The list has its own policy. Failure messages and stack traces are for callers who may read an instance, whatever
	/// a store's query happens to return.
	/// </remarks>
	public static WorkflowInstanceResponse ListRow(WorkflowSnapshot snapshot) => From(snapshot) with { FailureDetails = null };

	/// <summary>Maps an engine snapshot onto this API's shape.</summary>
	/// <param name="snapshot">The snapshot to map.</param>
	/// <returns>The mapped response.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is <see langword="null"/>.</exception>
	public static WorkflowInstanceResponse From(WorkflowSnapshot snapshot)
	{
		ArgumentNullException.ThrowIfNull(snapshot);

		return new WorkflowInstanceResponse
		{
			InstanceId = snapshot.Instance.InstanceId,
			ExecutionId = snapshot.Instance.ExecutionId,
			Name = snapshot.Name,
			Version = snapshot.Version,
			Status = snapshot.Status,
			CustomStatus = snapshot.CustomStatus,
			Tags = snapshot.Tags,
			CreatedTime = snapshot.CreatedTime,
			LastUpdatedTime = snapshot.LastUpdatedTime,
			CompletedTime = snapshot.CompletedTime,
			Input = snapshot.Input,
			Output = snapshot.Output,
			ParentInstanceId = snapshot.Parent?.Instance?.InstanceId,
			ParentExecutionId = snapshot.Parent?.Instance?.ExecutionId,
			ScheduledStartTime = snapshot.ScheduledStartTime,
			IsHidden = snapshot.IsHidden,
			FailureDetails = WorkflowFailureResponse.From(snapshot.FailureDetails),
		};
	}
}

/// <summary>Why an execution failed, as this API reports it.</summary>
/// <remarks>
/// Mapped rather than reusing <see cref="FailureDetails"/>, which leaves <see cref="Category"/> off the wire when it
/// is <see cref="FailureCategory.Unknown"/> so that stored history keeps its shape.
/// </remarks>
internal sealed record WorkflowFailureResponse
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

	/// <summary>Gets the classification of why this failure happened.</summary>
	public required FailureCategory Category { get; init; }

	/// <summary>Gets additional diagnostic properties, when the failure carries any.</summary>
	public IReadOnlyDictionary<string, string>? Properties { get; init; }

	/// <summary>Maps an engine failure, with its whole inner chain, onto this API's shape.</summary>
	/// <param name="failure">The failure to map, or <see langword="null"/>.</param>
	/// <returns>The mapped response, or <see langword="null"/> when there is no failure.</returns>
	public static WorkflowFailureResponse? From(FailureDetails? failure)
		=> failure is null
			? null
			: new WorkflowFailureResponse
			{
				ErrorType = failure.ErrorType,
				ErrorMessage = failure.ErrorMessage,
				StackTrace = failure.StackTrace,
				InnerFailure = From(failure.InnerFailure),
				IsNonRetriable = failure.IsNonRetriable,
				Category = failure.Category,
				Properties = failure.Properties,
			};
}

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

/// <summary>One entry of an execution's log.</summary>
internal sealed record WorkflowLogEntryResponse
{
	/// <summary>Gets the entry's position in its execution's log: the cursor a later read continues after.</summary>
	public required long SequenceNumber { get; init; }

	/// <summary>Gets when the entry was written.</summary>
	public required DateTimeOffset Timestamp { get; init; }

	/// <summary>Gets the severity, as its published name.</summary>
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

	/// <summary>Maps a stored entry onto this API's shape.</summary>
	/// <param name="entry">The entry to map.</param>
	/// <returns>The entry as this API reports it.</returns>
	public static WorkflowLogEntryResponse From(WorkflowLogEntry entry)
	{
		ArgumentNullException.ThrowIfNull(entry);

		return new WorkflowLogEntryResponse
		{
			SequenceNumber = entry.SequenceNumber,
			Timestamp = new DateTimeOffset(DateTime.SpecifyKind(entry.Timestamp, DateTimeKind.Utc)),
			Level = entry.Level.ToString(),
			Category = entry.Category,
			EventId = entry.EventId,
			EventName = entry.EventName,
			Message = entry.Message,
			ExceptionText = entry.ExceptionText,
			TaskId = entry.TaskId,
			StepName = entry.StepName,
		};
	}
}

/// <summary>The data of one <c>change</c> event of the events streams: an instance changed.</summary>
/// <remarks>
/// Names the instance and execution and says nothing of the change itself: the reader reads what it shows afterwards.
/// The <c>resync</c> event carries no instance and so no such record.
/// </remarks>
internal sealed record WorkflowChangeResponse
{
	/// <summary>Gets the instance that changed.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the execution of the instance the change belongs to.</summary>
	public required string ExecutionId { get; init; }

	/// <summary>Gets what happened, as the name of a <see cref="WorkflowChangeKind"/>.</summary>
	/// <remarks>A string rather than an enum, for the same reason as <see cref="WorkflowInstanceResponse.Status"/>: a kind added later must not break a reader.</remarks>
	public required string Kind { get; init; }

	/// <summary>Maps a signal of the change feed onto this API's shape.</summary>
	/// <param name="change">The signal to map, which is not <see cref="WorkflowChangeKind.ResyncRequired"/>.</param>
	/// <returns>The signal as this API reports it.</returns>
	public static WorkflowChangeResponse From(WorkflowChange change)
	{
		ArgumentNullException.ThrowIfNull(change);

		return new WorkflowChangeResponse
		{
			InstanceId = change.InstanceId,
			ExecutionId = change.ExecutionId,
			Kind = change.Kind.ToString(),
		};
	}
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

	/// <summary>Gets <c>Queued</c> while the step waits for a worker, or <c>Running</c> while a worker holds it.</summary>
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

/// <summary>What running a finished execution again from one of its tasks would do.</summary>
internal sealed record RerunPreviewResponse
{
	/// <summary>Gets the tasks that would run again, approvals asked again among them, in history order.</summary>
	public required IReadOnlyList<RerunTaskResponse> TasksToRun { get; init; }

	/// <summary>Gets the names of the external events the new execution would be given again, one per event.</summary>
	public required IReadOnlyList<string> EventsToDeliver { get; init; }

	/// <summary>Gets the instance ids of the entities whose locks would be released.</summary>
	public required IReadOnlyList<string> LocksToRelease { get; init; }

	/// <summary>Gets the timers that would be set again.</summary>
	public required IReadOnlyList<RerunTimerResponse> TimersToSet { get; init; }

	/// <summary>Maps a plan that carries no refusal onto this API's shape.</summary>
	/// <param name="plan">The plan to map.</param>
	/// <returns>The mapped response.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="plan"/> is <see langword="null"/>.</exception>
	public static RerunPreviewResponse From(WorkflowRerunPlan plan)
	{
		ArgumentNullException.ThrowIfNull(plan);

		return new RerunPreviewResponse
		{
			TasksToRun = [.. plan.TasksToRun.Select(static task => new RerunTaskResponse { SequenceNumber = task.SequenceNumber, TaskId = task.TaskId, Kind = task.Kind, Name = task.Name })],
			EventsToDeliver = plan.EventsToDeliver,
			LocksToRelease = plan.LocksToRelease,
			TimersToSet =
			[
				.. plan.PendingTimers.Select(static timer => new RerunTimerResponse
				{
					TimerId = timer.EventId,
					EventName = timer.EventName,
					IsExecutionDeadline = timer.IsExecutionDeadline,
					FireAt = timer.IsExecutionDeadline ? timer.FireAt : null,
				}),
			],
		};
	}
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

/// <summary>A durable entity as this API reports it.</summary>
internal sealed record EntityResponse
{
	/// <summary>Gets the entity's full instance id, in <c>@name@key</c> form.</summary>
	public required string InstanceId { get; init; }

	/// <summary>Gets the entity's name, when the id could be parsed.</summary>
	public string? Name { get; init; }

	/// <summary>Gets the entity's key, when the id could be parsed.</summary>
	public string? Key { get; init; }

	/// <summary>Gets when this entity last changed.</summary>
	public required DateTime LastModifiedTime { get; init; }

	/// <summary>Gets the entity's state, already serialized, when it was requested.</summary>
	/// <remarks>
	/// <see langword="null"/> is ambiguous at the source and stays ambiguous here: it means either "state was not
	/// requested" or "this entity has no state". A caller distinguishes them by knowing what it asked for.
	/// </remarks>
	public string? State { get; init; }

	/// <summary>Gets the instance id holding the entity's critical section, or <see langword="null"/> when unlocked.</summary>
	public string? LockedBy { get; init; }

	/// <summary>Gets the number of operations still waiting to be applied.</summary>
	public int BacklogQueueSize { get; init; }

	/// <summary>Maps entity metadata onto this API's shape.</summary>
	/// <param name="metadata">The metadata to map.</param>
	/// <returns>The mapped response.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="metadata"/> is <see langword="null"/>.</exception>
	public static EntityResponse From(WorkflowEntityMetadata metadata)
	{
		ArgumentNullException.ThrowIfNull(metadata);

		_ = EntityInstanceId.TryParse(metadata.InstanceId, out string? name, out string? key);

		return new EntityResponse
		{
			InstanceId = metadata.InstanceId,
			Name = name,
			Key = key,
			LastModifiedTime = metadata.LastModifiedTime,
			State = metadata.State,
			LockedBy = metadata.LockedBy,
			BacklogQueueSize = metadata.BacklogQueueSize,
		};
	}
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

/// <summary>The feature names the entrypoint reports.</summary>
internal static class WorkflowApiFeatures
{
	/// <summary>Querying and reading workflow instances.</summary>
	public const string WORKFLOW_QUERY = "workflow.query";

	/// <summary>Purging workflow instances.</summary>
	public const string WORKFLOW_PURGE = "workflow.purge";

	/// <summary>Reading durable entities.</summary>
	public const string ENTITY_QUERY = "entity.query";

	/// <summary>Counting the workflows created and completed in each interval of a time range.</summary>
	public const string WORKFLOW_TREND = "workflow.trend";

	/// <summary>Listing the recent runs of one workflow with where their steps stand.</summary>
	public const string WORKFLOW_RUNS = "workflow.runs";

	/// <summary>Listing the child workflows of an execution.</summary>
	public const string WORKFLOW_CHILDREN = "workflow.children";

	/// <summary>Totalling the durable entities a list request matches.</summary>
	public const string ENTITY_COUNT = "entity.count";

	/// <summary>Cleaning up only the entities a request names.</summary>
	public const string ENTITY_CLEANUP_BY_ID = "entity.cleanupByIds";

	/// <summary>
	/// Creating hidden instances and asking reads to include them. A server without it ignores <c>includeHidden</c> and
	/// <c>isHidden</c>, so a client offers either only where the entrypoint reports this feature.
	/// </summary>
	public const string WORKFLOW_HIDDEN = "workflow.hidden";

	/// <summary>Reading history a page at a time, as a summary, and one event at a time.</summary>
	public const string WORKFLOW_HISTORY_SUMMARY = "workflow.historySummary";

	/// <summary>Reading what an instance is waiting for.</summary>
	public const string WORKFLOW_PENDING = "workflow.pending";

	/// <summary>Reading what an execution's workflow and steps logged: this hub's store keeps logs.</summary>
	public const string WORKFLOW_LOGS = "workflow.logs";

	/// <summary>Telling queued steps from running ones: this hub's store can read its step queue.</summary>
	public const string WORKFLOW_STEP_STATES = "workflow.stepStates";

	/// <summary>Listing the task hubs this deployment serves.</summary>
	public const string HUB_LIST = "hub.list";

	/// <summary>The admin plane is mapped, so hubs can be created and deleted.</summary>
	public const string ADMIN = "admin";

	/// <summary>The admin plane is mapped and a dynamic API-key store is registered, so keys can be created, listed and revoked.</summary>
	public const string ADMIN_API_KEYS = "admin.apiKeys";

	/// <summary>The admin plane is mapped and this hub's store can run maintenance.</summary>
	public const string ADMIN_MAINTENANCE = "admin.maintenance";

	/// <summary>Suspending and resuming an instance, and raising events into one.</summary>
	/// <remarks>
	/// <see langword="false"/> in every build today. The engine replays the suspend, resume and event-raised
	/// records, but no client-side surface produces them, so the endpoints answer <c>501</c>.
	/// </remarks>
	public const string WORKFLOW_SUSPEND_RESUME = "workflow.suspendResume";

	/// <summary>Terminating, suspending and resuming several instances in one request.</summary>
	public const string WORKFLOW_BULK_CONTROL = "workflow.bulkControl";

	/// <summary>Running a finished instance again as a new one.</summary>
	public const string WORKFLOW_RESTART = "workflow.restart";

	/// <summary>Running a finished execution again from one of its tasks: this hub's store can revive a finished instance.</summary>
	public const string WORKFLOW_RERUN = "workflow.rerun";

	/// <summary>Signalling a durable entity.</summary>
	public const string ENTITY_SIGNAL = "entity.signal";

	/// <summary>The approval routes are mapped and this hub's store keeps approvals.</summary>
	public const string APPROVALS = "approvals";

	/// <summary>Listing the workers of the hub: this hub's store keeps a worker registry.</summary>
	public const string WORKER_LIST = "worker.list";

	/// <summary>Listing what the hub's workers can run: this hub's store keeps a worker registry.</summary>
	public const string DEFINITION_LIST = "definition.list";

	/// <summary>
	/// Calling a durable entity and reading its reply: this hub's store keeps a worker registry. Whether a healthy worker
	/// runs entity calls is only known when one is made, which answers <c>501</c> when none does.
	/// </summary>
	public const string ENTITY_CALL = "entity.call";

	/// <summary>
	/// Following an instance as server-sent events instead of polling: this hub's store implements the change feed. A client that reads the stream through a forwarder sends <c>Accept: text/event-stream</c>.
	/// </summary>
	public const string WORKFLOW_EVENTS = "workflow.events";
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
