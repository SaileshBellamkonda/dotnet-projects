// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;

using GoldBull.Workflow.Testing.Internal;

namespace GoldBull.Workflow.Testing;

/// <summary>The recorded history of one execution of a workflow.</summary>
/// <remarks>
/// <para>
/// A history holds the inputs and results of the workflow and its steps, which can be secrets or personal data. Treat a
/// saved history accordingly.
/// </para>
/// <para>
/// Reading does not throw for content that cannot be used. The history then has no events, <see cref="UnreadableReason"/>
/// says why, and a replay of it gives <see cref="WorkflowReplayOutcome.Unreadable"/>. A file or an answer of more than 64
/// MiB or 100000 events is refused this way.
/// </para>
/// </remarks>
public sealed class WorkflowHistory
{
	internal const long MAX_BYTES = 64 * 1024 * 1024;
	internal const int MAX_EVENTS = 100_000;

	private const string FORMAT = "goldbull.workflow.history";
	private const int FORMAT_VERSION = 1;

	// The records as they were read, one JSON object each.
	private readonly IReadOnlyList<string> _records;

	private WorkflowHistory(string instanceId, string executionId, bool isRedacted, IReadOnlyList<string> records, string? unreadableReason)
	{
		InstanceId = instanceId;
		ExecutionId = executionId;
		IsRedacted = isRedacted;
		UnreadableReason = unreadableReason;
		_records = records;
	}

	/// <summary>Gets the instance the history belongs to.</summary>
	/// <value>The instance id, or an empty string when the history could not be read.</value>
	public string InstanceId { get; }

	/// <summary>Gets the execution the history records.</summary>
	/// <value>The execution id, or an empty string when the history could not be read.</value>
	public string ExecutionId { get; }

	/// <summary>Gets a value indicating whether values were masked in the history.</summary>
	/// <value><see langword="true"/> for a history read from a file that says so. Saving does not change the history.</value>
	public bool IsRedacted { get; }

	/// <summary>Gets why the history could not be read.</summary>
	/// <value>The reason, which never repeats content of the input, or <see langword="null"/> when the history was read.</value>
	public string? UnreadableReason { get; }

	/// <summary>Gets the number of events of the history.</summary>
	/// <value>Zero when the history could not be read.</value>
	public int EventCount => _records.Count;

	/// <summary>Reads a history file, as <see cref="Save"/> writes it.</summary>
	/// <param name="stream">The file, read from its current position.</param>
	/// <returns>The history. See <see cref="UnreadableReason"/> before using it.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="stream"/> is <see langword="null"/>.</exception>
	public static WorkflowHistory Load(Stream stream)
	{
		ArgumentNullException.ThrowIfNull(stream);
		using MemoryStream content = new();
		byte[] buffer = new byte[81920];
		int read;
		while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
		{
			if (content.Length + read > MAX_BYTES)
			{
				return TooLarge();
			}

			content.Write(buffer, 0, read);
		}

		ReadOnlyMemory<byte> bytes = content.GetBuffer().AsMemory(0, (int)content.Length);
		if (bytes.Span.StartsWith(Encoding.UTF8.Preamble))
		{
			bytes = bytes[Encoding.UTF8.Preamble.Length..];
		}

		try
		{
			using JsonDocument document = JsonDocument.Parse(bytes);
			return ReadFile(document.RootElement);
		}
		catch (JsonException)
		{
			return Refuse("The file is not valid JSON; it may be cut short.");
		}
	}

	/// <summary>Reads what the history route of the workflow API answered for one execution.</summary>
	/// <param name="pages">
	/// The JSON arrays the route returned, in full and in order: one for a history read at once, or every page from the
	/// first. An answer to <c>summary=true</c> is abridged and cannot be replayed.
	/// </param>
	/// <returns>The history. See <see cref="UnreadableReason"/> before using it.</returns>
	/// <remarks>Missing pages at the end cannot be told from an instance that has not got further.</remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="pages"/> or a page is <see langword="null"/>.</exception>
	public static WorkflowHistory FromApiResponse(params string[] pages)
	{
		ArgumentNullException.ThrowIfNull(pages);
		long bytes = 0;
		foreach (string page in pages)
		{
			ArgumentNullException.ThrowIfNull(page, nameof(pages));
			bytes += page.Length > MAX_BYTES ? page.Length : Encoding.UTF8.GetByteCount(page);
		}

		if (bytes > MAX_BYTES)
		{
			return TooLarge();
		}

		List<string> records = [];
		try
		{
			foreach (string page in pages)
			{
				using JsonDocument document = JsonDocument.Parse(page);
				if (ReadPage(document.RootElement, records) is { } reason)
				{
					return Refuse(reason);
				}
			}
		}
		catch (JsonException)
		{
			return Refuse("A page is not valid JSON; it may be cut short.");
		}

		return Create(records, isRedacted: false);
	}

	/// <summary>Reads the history of one execution from a state store.</summary>
	/// <param name="store">The store.</param>
	/// <param name="instanceId">The instance.</param>
	/// <param name="executionId">The execution.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the history. See <see cref="UnreadableReason"/> before using it.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="store"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="instanceId"/> or <paramref name="executionId"/> is <see langword="null"/>, empty or white space.</exception>
	public static async Task<WorkflowHistory> FromStoreAsync(IWorkflowStateStore store, string instanceId, string executionId, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(store);
		ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
		ArgumentException.ThrowIfNullOrWhiteSpace(executionId);

		IReadOnlyList<WorkflowHistoryEnvelope> envelopes = await store.GetHistoryEventsAsync(instanceId, executionId, cancellationToken).ConfigureAwait(false);
		List<string> records = [];
		long bytes = 0;
		foreach (WorkflowHistoryEnvelope envelope in envelopes)
		{
			if (envelope.SequenceNumber != records.Count)
			{
				return Refuse(OutOfSequence(records.Count));
			}

			bytes += Encoding.UTF8.GetByteCount(envelope.Payload);
			if (bytes > MAX_BYTES)
			{
				return TooLarge();
			}

			records.Add(envelope.Payload);
		}

		return Create(records, isRedacted: false);
	}

	/// <summary>Writes the history as a file that <see cref="Load"/> reads, with the values of secret properties masked.</summary>
	/// <param name="stream">Where to write. It is left open.</param>
	/// <param name="options">What to mask, or <see langword="null"/> for the defaults.</param>
	/// <remarks>
	/// <para>
	/// Masking looks at the property names in the records and in the JSON that their strings hold. A masked value keeps its
	/// JSON type. The file says that it is redacted, and so does the result of replaying it, because a workflow that reads
	/// a masked value can take another branch.
	/// </para>
	/// <para>
	/// Masking is a help and no guarantee. A secret under another name, in plain text such as an error message, or in a
	/// payload that is not JSON stays. Check a file before you share it.
	/// </para>
	/// </remarks>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="stream"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">Thrown when the history could not be read, so there is nothing to write.</exception>
	public void Save(Stream stream, WorkflowHistorySaveOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(stream);
		if (UnreadableReason is not null)
		{
			throw new InvalidOperationException($"There is no history to save. {UnreadableReason}");
		}

		options ??= new WorkflowHistorySaveOptions();
		bool isRedacted = IsRedacted;
		string[] records = [.. _records];
		if (options.Redact)
		{
			SecretMask mask = new(options.SecretPropertyNames);
			for (int index = 0; index < records.Length; index++)
			{
				if (mask.Apply(records[index]) is { } masked)
				{
					records[index] = masked;
					isRedacted = true;
				}
			}
		}

		using Utf8JsonWriter writer = new(stream);
		writer.WriteStartObject();
		writer.WriteString("format", FORMAT);
		writer.WriteNumber("formatVersion", FORMAT_VERSION);
		writer.WriteString("instanceId", InstanceId);
		writer.WriteString("executionId", ExecutionId);
		writer.WriteBoolean("redacted", isRedacted);
		writer.WriteStartArray("events");
		foreach (string record in records)
		{
			writer.WriteRawValue(record);
		}

		writer.WriteEndArray();
		writer.WriteEndObject();
	}

	/// <summary>Deserializes the events anew, since a replay marks the ones it is given.</summary>
	/// <returns>The events in the order they were recorded.</returns>
	internal WorkflowEvent[] ReadEvents() => [.. _records.Select(static record => ReadEvent(record)!)];

	private static WorkflowHistory ReadFile(JsonElement root)
	{
		if (root.ValueKind != JsonValueKind.Object
			|| !root.TryGetProperty("format", out JsonElement format)
			|| format.ValueKind != JsonValueKind.String
			|| !format.ValueEquals(FORMAT))
		{
			return Refuse("This is not a workflow history file.");
		}

		if (!root.TryGetProperty("formatVersion", out JsonElement version)
			|| version.ValueKind != JsonValueKind.Number
			|| !version.TryGetInt32(out int number)
			|| number != FORMAT_VERSION)
		{
			return Refuse("The file has a format version this version of the package does not read.");
		}

		if (!root.TryGetProperty("events", out JsonElement events) || events.ValueKind != JsonValueKind.Array)
		{
			return Refuse("The file has no list of events.");
		}

		if (events.GetArrayLength() > MAX_EVENTS)
		{
			return TooMany();
		}

		bool isRedacted = root.TryGetProperty("redacted", out JsonElement redacted) && redacted.ValueKind == JsonValueKind.True;
		return Create([.. events.EnumerateArray().Select(static record => record.GetRawText())], isRedacted);
	}

	// Adds the records of one page, or says why the page cannot be used.
	private static string? ReadPage(JsonElement page, List<string> records)
	{
		if (page.ValueKind != JsonValueKind.Array)
		{
			return "A page is not the JSON array the history route answers with.";
		}

		foreach (JsonElement entry in page.EnumerateArray())
		{
			if (entry.ValueKind != JsonValueKind.Object)
			{
				return "A page holds an entry that is not an object.";
			}

			if (!entry.TryGetProperty("sequenceNumber", out JsonElement sequence)
				|| sequence.ValueKind != JsonValueKind.Number
				|| !sequence.TryGetInt64(out long number)
				|| number != records.Count)
			{
				return OutOfSequence(records.Count);
			}

			if (HasValue(entry, "payloadPreview")
				|| HasValue(entry, "payloadSize")
				|| !entry.TryGetProperty("raw", out JsonElement raw)
				|| raw.ValueKind != JsonValueKind.Object
				|| IsAbridged(raw))
			{
				return "The answer is abridged, as the answer to summary=true is. Ask for the history without it.";
			}

			if (records.Count == MAX_EVENTS)
			{
				return TooMany().UnreadableReason;
			}

			records.Add(raw.GetRawText());
		}

		return null;
	}

	private static bool HasValue(JsonElement entry, string name)
		=> entry.TryGetProperty(name, out JsonElement value) && value.ValueKind != JsonValueKind.Null;

	// The member the route puts where it left out others.
	private static bool IsAbridged(JsonElement value) => value.ValueKind switch
	{
		JsonValueKind.Object => value.EnumerateObject().Any(static member => member.NameEquals("$omitted") || IsAbridged(member.Value)),
		JsonValueKind.Array => value.EnumerateArray().Any(IsAbridged),
		_ => false,
	};

	// The one gate every source passes: each record is an event, and one of them starts an execution.
	private static WorkflowHistory Create(List<string> records, bool isRedacted)
	{
		if (records.Count > MAX_EVENTS)
		{
			return TooMany();
		}

		ExecutionStartedRecord? started = null;
		for (int index = 0; index < records.Count; index++)
		{
			switch (ReadEvent(records[index]))
			{
				case null:
					return Refuse($"Record {index} is not a history event this version of the package knows.");
				case ExecutionStartedRecord first when started is null:
					started = first;
					break;
				case ExecutionStartedRecord:
					return Refuse("The history holds more than one start of an execution.");
				default:
					break;
			}
		}

		return started?.Instance is { ExecutionId: { } executionId } instance
			? new WorkflowHistory(instance.InstanceId, executionId, isRedacted, records, unreadableReason: null)
			: Refuse("The history holds no start of an execution.");
	}

	// Null for what is not an event. The set of event types is closed: no type name is taken from the input.
	private static WorkflowEvent? ReadEvent(string record)
	{
		try
		{
			return (WorkflowEvent?)JsonPayloadSerializer.Default.Deserialize(record, typeof(WorkflowEvent));
		}
		catch (Exception exception) when (exception is JsonException or NotSupportedException or InvalidOperationException or ArgumentException or FormatException)
		{
			return null;
		}
	}

	private static string OutOfSequence(int expected)
		=> $"The entry with sequence number {expected} is missing or out of order: pass every page, whole and from the first.";

	private static WorkflowHistory TooLarge() => Refuse("The history is larger than 64 MiB.");

	private static WorkflowHistory TooMany() => Refuse($"The history holds more than {MAX_EVENTS} events.");

	private static WorkflowHistory Refuse(string reason) => new(string.Empty, string.Empty, isRedacted: false, [], reason);
}
