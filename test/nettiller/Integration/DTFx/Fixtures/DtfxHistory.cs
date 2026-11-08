// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// The history of one orchestration execution, parsed from the JSON the server returns (a list of events with camel-case properties such as
/// <c>eventType</c>, <c>name</c>, <c>input</c> and <c>result</c>).
/// </summary>
internal sealed class DtfxHistory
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

	private const int TIMELINE_TEXT_LENGTH = 60;

	private DtfxHistory(IReadOnlyList<Entry> events, string json)
	{
		Events = events;
		Json = json;
	}

	/// <summary>Gets the events in history order.</summary>
	public IReadOnlyList<Entry> Events { get; }

	/// <summary>Gets the history as the server returned it.</summary>
	public string Json { get; }

	/// <summary>Gets the length of the largest single event, in characters of its JSON.</summary>
	public int LargestEventLength => Events.Count == 0 ? 0 : Events.Max(static entry => entry.Json.Length);

	/// <summary>Gets the names of every scheduled activity, in order.</summary>
	public IReadOnlyList<string> ScheduledNames => [.. Events.Where(static entry => entry.Type == TASK_SCHEDULED).Select(static entry => entry.Name ?? string.Empty)];

	/// <summary>Gets the instance ids of every child orchestration this execution created.</summary>
	public IReadOnlyList<string> ChildInstanceIds => [.. Events.Where(static entry => entry.Type == SUB_ORCHESTRATION_CREATED && entry.InstanceId is not null).Select(static entry => entry.InstanceId!)];

	/// <summary>Parses a history.</summary>
	/// <param name="json">The history JSON.</param>
	/// <returns>The parsed history.</returns>
	public static DtfxHistory Parse(string json)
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
				element.GetRawText()));
		}

		return new DtfxHistory(events, json);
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

	/// <summary>
	/// Describes the events one per line, for a failure message: the position, the time, the type, then every other plain field of the event (its ids, name and times), with long texts cut.
	/// It shows what the orchestration did and when, so a failed run explains itself.
	/// </summary>
	/// <returns>One line per event, each ended by a line break.</returns>
	public string Timeline()
	{
		StringBuilder text = new();
		for (int index = 0; index < Events.Count; index++)
		{
			using JsonDocument document = JsonDocument.Parse(Events[index].Json);
			JsonElement element = document.RootElement;
			_ = text.Append(CultureInfo.InvariantCulture, $"  #{index:D2} {Text(element, "timestamp")} {Events[index].Type}");
			foreach (JsonProperty property in element.EnumerateObject())
			{
				if (property.Name is "eventType" or "timestamp" or "isPlayed")
				{
					continue;
				}

				switch (property.Value.ValueKind)
				{
					case JsonValueKind.String:
						string value = property.Value.GetString() ?? string.Empty;
						_ = text.Append(CultureInfo.InvariantCulture, $" {property.Name}={(value.Length > TIMELINE_TEXT_LENGTH ? string.Concat(value.AsSpan(0, TIMELINE_TEXT_LENGTH), "...") : value)}");
						break;
					case JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False:
						_ = text.Append(CultureInfo.InvariantCulture, $" {property.Name}={property.Value.GetRawText()}");
						break;
					default:
						break;
				}
			}

			_ = text.AppendLine();
		}

		return text.ToString();
	}

	private static string? Text(JsonElement element, string property) =>
		element.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

	/// <summary>One event of the history.</summary>
	/// <param name="Type">The event type.</param>
	/// <param name="Name">The name of the activity or orchestration the event is about.</param>
	/// <param name="InstanceId">The instance id of a child orchestration event.</param>
	/// <param name="Reason">The failure reason of a failed event.</param>
	/// <param name="Input">The serialized input of a scheduled or started event.</param>
	/// <param name="Result">The serialized result of a completed event.</param>
	/// <param name="Json">The event as the server returned it.</param>
	internal sealed record Entry(string Type, string? Name, string? InstanceId, string? Reason, string? Input, string? Result, string Json);
}
