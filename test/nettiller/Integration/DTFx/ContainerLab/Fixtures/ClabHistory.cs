// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

/// <summary>
/// The history of one orchestration execution, parsed from the JSON the server returns (a list of events with camel-case properties such as <c>eventType</c>, <c>name</c>, <c>input</c> and
/// <c>result</c>). Modelled on <c>DtfxHistory</c> of the rest of the project (Fixtures folder), narrowed to what this folder reads.
/// </summary>
internal sealed class ClabHistory
{
	/// <summary>The event type of a scheduled activity.</summary>
	public const string TASK_SCHEDULED = "TaskScheduled";

	/// <summary>The event type of a failed activity.</summary>
	public const string TASK_FAILED = "TaskFailed";

	/// <summary>The event type of a completed activity.</summary>
	public const string TASK_COMPLETED = "TaskCompleted";

	/// <summary>The event type of a created durable timer.</summary>
	public const string TIMER_CREATED = "TimerCreated";

	/// <summary>The event type of a created child orchestration.</summary>
	public const string SUB_ORCHESTRATION_CREATED = "SubOrchestrationInstanceCreated";

	/// <summary>The event type of a completed child orchestration.</summary>
	public const string SUB_ORCHESTRATION_COMPLETED = "SubOrchestrationInstanceCompleted";

	/// <summary>The event type of a failed child orchestration.</summary>
	public const string SUB_ORCHESTRATION_FAILED = "SubOrchestrationInstanceFailed";

	/// <summary>The event type of an external event the orchestration received.</summary>
	public const string EVENT_RAISED = "EventRaised";

	private ClabHistory(IReadOnlyList<Entry> events, string json)
	{
		Events = events;
		Json = json;
	}

	/// <summary>Gets the events in history order.</summary>
	public IReadOnlyList<Entry> Events { get; }

	/// <summary>Gets the history as the server returned it.</summary>
	public string Json { get; }

	/// <summary>Gets the names of every scheduled activity, in order.</summary>
	public IReadOnlyList<string> ScheduledNames => [.. Events.Where(static entry => entry.Type == TASK_SCHEDULED).Select(static entry => entry.Name ?? string.Empty)];

	/// <summary>Gets the instance ids of every child orchestration this execution created.</summary>
	public IReadOnlyList<string> ChildInstanceIds => [.. Events.Where(static entry => entry.Type == SUB_ORCHESTRATION_CREATED && entry.InstanceId is not null).Select(static entry => entry.InstanceId!)];

	/// <summary>Parses a history.</summary>
	/// <param name="json">The history JSON.</param>
	/// <returns>The parsed history.</returns>
	public static ClabHistory Parse(string json)
	{
		ArgumentNullException.ThrowIfNull(json);

		using JsonDocument document = JsonDocument.Parse(json);
		List<Entry> events = [];
		foreach (JsonElement element in document.RootElement.EnumerateArray())
		{
			events.Add(new Entry(
				Text(element, "eventType") ?? string.Empty,
				Text(element, "name"),
				Text(element, "instanceId"),
				Text(element, "reason"),
				Text(element, "input"),
				Text(element, "result"),
				Number(element, "eventId"),
				Number(element, "taskScheduledId"),
				element.GetRawText()));
		}

		return new ClabHistory(events, json);
	}

	/// <summary>
	/// Counts the activities of one operation that the orchestration scheduled. The match is on the end of the task name, so a keyed domain
	/// (<c>lab/NetTiller/Command/SendBatch</c>) counts like the default one (<c>NetTiller/Command/SendBatch</c>).
	/// </summary>
	/// <param name="operation">The operation name without the domain, for example <c>NetTiller/Command/SendBatch</c>.</param>
	/// <returns>How many <c>TaskScheduled</c> events name that operation.</returns>
	public int Scheduled(string operation)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(operation);

		return Events.Count(entry => entry.Type == TASK_SCHEDULED && entry.Name is { } name && (name == operation || name.EndsWith("/" + operation, StringComparison.Ordinal)));
	}

	/// <summary>Counts the events of one type.</summary>
	/// <param name="type">The event type, for example <see cref="TASK_FAILED"/>.</param>
	/// <returns>The count.</returns>
	public int Count(string type)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(type);

		return Events.Count(entry => entry.Type == type);
	}

	/// <summary>Counts the completed activities of one operation (a <c>TaskCompleted</c> event is matched to its <c>TaskScheduled</c> event by id, so the count follows the operation, not just the name).</summary>
	/// <param name="operation">The operation name without the domain, for example <c>NetTiller/Command/SendBatch</c>.</param>
	/// <returns>How many scheduled activities of the operation have a completion event.</returns>
	public int Completed(string operation)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(operation);

		HashSet<int> scheduled = [.. Events
			.Where(entry => entry.Type == TASK_SCHEDULED && entry.Name is { } name && (name == operation || name.EndsWith("/" + operation, StringComparison.Ordinal)))
			.Select(static entry => entry.EventId)];
		return Events.Count(entry => entry.Type == TASK_COMPLETED && scheduled.Contains(entry.TaskScheduledId));
	}

	/// <summary>Counts the finished child orchestrations (completed or failed) whose name ends with a name.</summary>
	/// <param name="orchestration">The child orchestration name, for example <c>NetTiller/Config/Push</c>.</param>
	/// <returns>How many created children of that name have a completion or failure event.</returns>
	public int ChildrenFinished(string orchestration)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(orchestration);

		HashSet<int> created = [.. Events
			.Where(entry => entry.Type == SUB_ORCHESTRATION_CREATED && entry.Name is { } name && (name == orchestration || name.EndsWith("/" + orchestration, StringComparison.Ordinal)))
			.Select(static entry => entry.EventId)];
		return Events.Count(entry => entry.Type is SUB_ORCHESTRATION_COMPLETED or SUB_ORCHESTRATION_FAILED && created.Contains(entry.TaskScheduledId));
	}

	private static string? Text(JsonElement element, string property) =>
		element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

	private static int Number(JsonElement element, string property) =>
		element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number) ? number : -1;

	/// <summary>One event of the history.</summary>
	/// <param name="Type">The event type.</param>
	/// <param name="Name">The name of the activity or orchestration the event is about.</param>
	/// <param name="InstanceId">The instance id of a child orchestration event.</param>
	/// <param name="Reason">The failure reason of a failed event.</param>
	/// <param name="Input">The serialized input of a scheduled or started event.</param>
	/// <param name="Result">The serialized result of a completed event.</param>
	/// <param name="EventId">The id of this event (the key a completion event refers back to), or -1 when the event has none.</param>
	/// <param name="TaskScheduledId">The id of the scheduling event a completion or failure event refers to, or -1 when it has none.</param>
	/// <param name="Json">The event as the server returned it.</param>
	internal sealed record Entry(string Type, string? Name, string? InstanceId, string? Reason, string? Input, string? Result, int EventId, int TaskScheduledId, string Json);
}
