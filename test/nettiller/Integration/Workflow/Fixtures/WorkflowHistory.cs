// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The history of one workflow execution, parsed from the <see cref="WorkflowHistoryEnvelope"/> payloads the store returns, into the engine's own strongly-typed
/// <see cref="WorkflowEvent"/> records.
/// </summary>
internal sealed class WorkflowHistory
{
	// Mirrors GoldBull.Workflow.Serializing.WorkflowJson.Wire (internal to Workflow.Abstractions): the wire format
	// every engine type actually serializes through, camelCase and all - not something this test project may
	// simply reference, so it is replicated here for the one purpose of reading history payloads back.
	private static readonly JsonSerializerOptions _options = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		PropertyNameCaseInsensitive = true,
		Converters = { new WorkflowEventJsonConverter(), new UtcDateTimeConverter(), new JsonStringEnumConverter() },
	};

	private WorkflowHistory(IReadOnlyList<WorkflowEvent> events, IReadOnlyList<string> eventJsons)
	{
		Events = events;
		EventJsons = eventJsons;
	}

	/// <summary>The type of an <see cref="Entry"/> for a scheduled step.</summary>
	public const string TASK_SCHEDULED = "TaskScheduled";

	/// <summary>The type of an <see cref="Entry"/> for a failed step.</summary>
	public const string TASK_FAILED = "TaskFailed";

	/// <summary>The type of an <see cref="Entry"/> for a completed step.</summary>
	public const string TASK_COMPLETED = "TaskCompleted";

	/// <summary>The type of an <see cref="Entry"/> for a created durable timer.</summary>
	public const string TIMER_CREATED = "TimerCreated";

	/// <summary>The type of an <see cref="Entry"/> for a created sub-workflow.</summary>
	public const string SUB_WORKFLOW_CREATED = "SubWorkflowCreated";

	/// <summary>The type of an <see cref="Entry"/> for a completed sub-workflow.</summary>
	public const string SUB_WORKFLOW_COMPLETED = "SubWorkflowCompleted";

	/// <summary>The type of an <see cref="Entry"/> for a failed sub-workflow.</summary>
	public const string SUB_WORKFLOW_FAILED = "SubWorkflowFailed";

	/// <summary>The type of an <see cref="Entry"/> for an external event the workflow received.</summary>
	public const string EVENT_RAISED = "EventRaised";

	private IReadOnlyList<Entry>? _entries;

	/// <summary>Gets the events in history order.</summary>
	public IReadOnlyList<WorkflowEvent> Events { get; }

	/// <summary>
	/// Gets the events in history order as flat, string-typed entries (the event type as text, and the name, instance id, reason, input and result when the event has them), for the assertions that
	/// read a history as a sequence of what happened without caring which record type says it.
	/// </summary>
	public IReadOnlyList<Entry> Entries => _entries ??= [.. Events.Select((record, index) => ToEntry(record, EventJsons[index]))];

	/// <summary>
	/// Gets every event's raw serialized payload, in history order: not valid JSON on its own once joined, but exactly the text a secret scan must see, since the
	/// parsed <see cref="WorkflowEvent"/> records do not surface every field (for example a step's raw <c>Input</c>/<c>Result</c> string) as strongly-typed
	/// properties this class exposes.
	/// </summary>
	public IReadOnlyList<string> EventJsons { get; }

	/// <summary>Gets every event's raw serialized payload, concatenated in history order, for a secret scan over the whole history at once.</summary>
	public string Json => string.Join('\n', EventJsons);

	/// <summary>Gets the length of the largest single event, in characters of its JSON.</summary>
	public int LargestEventLength => EventJsons.Count == 0 ? 0 : EventJsons.Max(static json => json.Length);

	/// <summary>Gets the names of every scheduled step, in order.</summary>
	public IReadOnlyList<string> ScheduledNames => [.. Events.OfType<StepScheduledRecord>().Select(static record => record.Name)];

	/// <summary>Gets the instance ids of every sub-workflow this execution created.</summary>
	public IReadOnlyList<string> ChildInstanceIds => [.. Events.OfType<SubWorkflowCreatedRecord>().Select(static record => record.InstanceId).Where(static id => id is not null)!];

	/// <summary>Parses a history from the envelopes the store returns.</summary>
	/// <param name="envelopes">The history envelopes, in any order.</param>
	/// <returns>The parsed history, ordered by <see cref="WorkflowHistoryEnvelope.SequenceNumber"/>.</returns>
	public static WorkflowHistory Parse(IEnumerable<WorkflowHistoryEnvelope> envelopes)
	{
		ArgumentNullException.ThrowIfNull(envelopes);

		List<WorkflowHistoryEnvelope> ordered = [.. envelopes.OrderBy(static envelope => envelope.SequenceNumber)];
		return new WorkflowHistory(
			[.. ordered.Select(static envelope => JsonSerializer.Deserialize<WorkflowEvent>(envelope.Payload, _options)!)],
			[.. ordered.Select(static envelope => envelope.Payload)]);
	}

	/// <summary>Builds a history from events a test constructed, serializing each the way the store does, so a helper that reads a history can be tested without running a workflow.</summary>
	/// <param name="events">The events, in history order.</param>
	/// <returns>The history.</returns>
	public static WorkflowHistory FromEvents(IEnumerable<WorkflowEvent> events)
	{
		ArgumentNullException.ThrowIfNull(events);

		List<WorkflowEvent> list = [.. events];
		return new WorkflowHistory(list, [.. list.Select(static record => JsonSerializer.Serialize<WorkflowEvent>(record, _options))]);
	}

	/// <summary>
	/// Counts the steps of one operation that the workflow scheduled. The match is on the end of the step name, so a keyed domain
	/// (<c>lab/NetTiller/Command/SendBatch</c>) counts like the default one (<c>NetTiller/Command/SendBatch</c>).
	/// </summary>
	/// <param name="operation">The operation name without the domain, for example <c>NetTiller/Command/SendBatch</c>.</param>
	/// <returns>How many <see cref="StepScheduledRecord"/> events name that operation.</returns>
	public int Scheduled(string operation)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(operation);

		return Events.OfType<StepScheduledRecord>().Count(record => record.Name == operation || record.Name.EndsWith("/" + operation, StringComparison.Ordinal));
	}

	private static Entry ToEntry(WorkflowEvent record, string json) => record switch
	{
		StepScheduledRecord scheduled => new Entry(TASK_SCHEDULED, scheduled.Name, null, null, scheduled.Input, null, scheduled.EventId, -1, json),
		StepCompletedRecord completed => new Entry(TASK_COMPLETED, null, null, null, null, completed.Result, completed.EventId, completed.TaskScheduledId, json),
		StepFailedRecord failed => new Entry(TASK_FAILED, null, null, failed.Reason, null, null, failed.EventId, failed.TaskScheduledId, json),
		TimerCreatedRecord timer => new Entry(TIMER_CREATED, timer.EventName, null, null, null, null, timer.EventId, -1, json),
		SubWorkflowCreatedRecord created => new Entry(SUB_WORKFLOW_CREATED, created.Name, created.InstanceId, null, created.Input, null, created.EventId, -1, json),
		SubWorkflowCompletedRecord subCompleted => new Entry(SUB_WORKFLOW_COMPLETED, null, null, null, null, subCompleted.Result, subCompleted.EventId, subCompleted.TaskScheduledId, json),
		SubWorkflowFailedRecord subFailed => new Entry(SUB_WORKFLOW_FAILED, null, null, subFailed.Reason, null, null, subFailed.EventId, subFailed.TaskScheduledId, json),
		EventRaisedRecord raised => new Entry(EVENT_RAISED, raised.Name, null, null, raised.Input, null, raised.EventId, -1, json),
		_ => new Entry(record.EventType.ToString(), null, null, null, null, null, record.EventId, -1, json),
	};

	/// <summary>Counts the events of one record type.</summary>
	/// <typeparam name="TRecord">The record type, for example <see cref="StepCompletedRecord"/>.</typeparam>
	/// <returns>The count.</returns>
	public int Count<TRecord>()
		where TRecord : WorkflowEvent => Events.OfType<TRecord>().Count();

	/// <summary>
	/// Counts the steps of one operation that have completed. A <see cref="StepCompletedRecord"/> is matched to its <see cref="StepScheduledRecord"/> by id, so the count follows the
	/// operation, not just the name; the name is matched like <see cref="Scheduled"/> does.
	/// </summary>
	/// <param name="operation">The operation name without the domain, for example <c>NetTiller/Command/SendBatch</c>.</param>
	/// <returns>How many scheduled steps of the operation have a completion event.</returns>
	public int Completed(string operation)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(operation);

		HashSet<int> scheduled = [.. Events.OfType<StepScheduledRecord>().Where(record => record.Name == operation || record.Name.EndsWith("/" + operation, StringComparison.Ordinal)).Select(static record => record.EventId)];
		return Events.OfType<StepCompletedRecord>().Count(record => scheduled.Contains(record.TaskScheduledId));
	}

	/// <summary>Counts the finished (completed or failed) sub-workflows whose name ends with a name.</summary>
	/// <param name="workflow">The sub-workflow name, for example <c>NetTiller/Config/Push</c>.</param>
	/// <returns>How many created sub-workflows of that name have a completion or failure event.</returns>
	public int ChildrenFinished(string workflow)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(workflow);

		HashSet<int> created = [.. Events.OfType<SubWorkflowCreatedRecord>().Where(record => record.Name is { } name && (name == workflow || name.EndsWith("/" + workflow, StringComparison.Ordinal))).Select(static record => record.EventId)];
		return Events.OfType<SubWorkflowCompletedRecord>().Count(record => created.Contains(record.TaskScheduledId))
			+ Events.OfType<SubWorkflowFailedRecord>().Count(record => created.Contains(record.TaskScheduledId));
	}

	/// <summary>Counts the <see cref="StepFailedRecord"/> events.</summary>
	/// <returns>The count.</returns>
	public int FailedCount() => Events.OfType<StepFailedRecord>().Count();

	/// <summary>Counts the <see cref="TimerCreatedRecord"/> events.</summary>
	/// <returns>The count.</returns>
	public int TimerCreatedCount() => Events.OfType<TimerCreatedRecord>().Count();

	/// <summary>
	/// Counts the plain durable timers the workflow created itself: neither the execution-deadline timer nor the timeout of a receive race. This is the count that says the workflow is
	/// waiting out a hold-down, an interval or a stabilization period of its own.
	/// </summary>
	/// <returns>The count.</returns>
	public int PlainTimerCount() => Events.OfType<TimerCreatedRecord>().Count(static record => !record.IsExecutionDeadline && record.EventName is null);

	/// <summary>One event of the history, flattened.</summary>
	/// <param name="Type">The event type (one of the constants of <see cref="WorkflowHistory"/>, or the name of the record's own type).</param>
	/// <param name="Name">The name of the step or sub-workflow the event is about; the event name of an external event; the event a timer raced, when it raced one.</param>
	/// <param name="InstanceId">The instance id of a sub-workflow event.</param>
	/// <param name="Reason">The failure reason of a failed event.</param>
	/// <param name="Input">The serialized input of a scheduled, created or raised event.</param>
	/// <param name="Result">The serialized result of a completed event.</param>
	/// <param name="EventId">The id of this event (the key a completion event refers back to).</param>
	/// <param name="TaskScheduledId">The id of the scheduling event a completion or failure event refers to, or -1 when it has none.</param>
	/// <param name="Json">The event as the store returned it.</param>
	internal sealed record Entry(string Type, string? Name, string? InstanceId, string? Reason, string? Input, string? Result, int EventId, int TaskScheduledId, string Json);
}
