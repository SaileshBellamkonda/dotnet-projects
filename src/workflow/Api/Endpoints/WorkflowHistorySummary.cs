// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.Workflow.Api.Endpoints;

/// <summary>
/// Abridges a history event for a summary read: the payload becomes a short preview and a size, no other string or
/// member name stays much longer than the preview, and no array or object keeps more than a bounded number of entries.
/// </summary>
/// <remarks>
/// A view of one run asks for every event at once and needs the structure — names, task ids, timer times, statuses —
/// rather than the payloads, which can be megabytes each. Everything structural is therefore kept, and the payload of
/// one event is read in full only when it is asked for.
/// <para>
/// The member names are the engine's own wire format. A payload is whatever the configured serializer wrote, so it is
/// cut as text and never parsed.
/// </para>
/// <para>
/// A container that was cut says so: an object gains a <c>$omitted</c> member holding the number of members left out,
/// and an array gains a last item of the form <c>{"$omitted": n}</c>. A member name that was cut ends in an ellipsis and
/// the member's position, so two names that start the same way stay distinct.
/// </para>
/// </remarks>
internal static class WorkflowHistorySummary
{
	/// <summary>The longest preview, and the longest string kept anywhere else in an abridged event, in characters.</summary>
	internal const int PREVIEW_LENGTH = 256;

	/// <summary>The most items an abridged array keeps, and the most members an abridged object keeps.</summary>
	internal const int CONTAINER_LIMIT = 100;

	/// <summary>The member that holds the number of items or members left out of a cut container.</summary>
	internal const string OMITTED_MEMBER = "$omitted";

	/// <summary>Abridges one event.</summary>
	/// <param name="full">The event as a full read describes it.</param>
	/// <param name="storedPayload">The event's stored text, previewed when it could not be read as a JSON object.</param>
	/// <returns>The abridged event.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="full"/> is <see langword="null"/>.</exception>
	public static WorkflowHistoryEventResponse Abridge(WorkflowHistoryEventResponse full, string? storedPayload)
	{
		ArgumentNullException.ThrowIfNull(full);

		// Not an object: there is no structure to keep, and passing it through would pass all of it through.
		if (full.Raw is not { ValueKind: JsonValueKind.Object } raw)
		{
			return full with
			{
				Raw = null,
				PayloadPreview = storedPayload is null ? null : Truncate(storedPayload),
				PayloadSize = storedPayload is null ? null : Encoding.UTF8.GetByteCount(storedPayload),
			};
		}

		// The payload is taken out wherever it stands, so the member limit can never hide it.
		string? payload = null;
		List<JsonProperty> structure = [];
		foreach (JsonProperty property in raw.EnumerateObject())
		{
			if (IsPayload(property.Name) && property.Value.ValueKind != JsonValueKind.Null)
			{
				// An event carries at most one of these.
				payload ??= property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() : property.Value.GetRawText();
				continue;
			}

			structure.Add(property);
		}

		ArrayBufferWriter<byte> buffer = new();
		using (Utf8JsonWriter writer = new(buffer))
		{
			WriteObject(writer, structure);
		}

		using JsonDocument abridged = JsonDocument.Parse(buffer.WrittenMemory);

		return full with
		{
			Raw = abridged.RootElement.Clone(),
			PayloadPreview = payload is null ? null : Truncate(payload),
			PayloadSize = payload is null ? null : Encoding.UTF8.GetByteCount(payload),
		};
	}

	/// <summary>Determines whether a top-level member of an event holds its payload.</summary>
	private static bool IsPayload(string name)
		=> string.Equals(name, "input", StringComparison.OrdinalIgnoreCase)
			|| string.Equals(name, "result", StringComparison.OrdinalIgnoreCase)
			|| string.Equals(name, "data", StringComparison.OrdinalIgnoreCase);

	/// <summary>Copies a value, cutting every string, member name and container in it short.</summary>
	private static void WriteAbridged(Utf8JsonWriter writer, JsonElement value)
	{
		switch (value.ValueKind)
		{
			case JsonValueKind.Object:
				WriteObject(writer, value.EnumerateObject());
				break;

			case JsonValueKind.Array:
				WriteArray(writer, value);
				break;

			case JsonValueKind.String:
				writer.WriteStringValue(Truncate(value.GetString()!));
				break;

			default:
				value.WriteTo(writer);
				break;
		}
	}

	/// <summary>Writes an object of at most <see cref="CONTAINER_LIMIT"/> members, saying how many were left out.</summary>
	private static void WriteObject(Utf8JsonWriter writer, IEnumerable<JsonProperty> members)
	{
		writer.WriteStartObject();
		int count = 0;
		foreach (JsonProperty member in members)
		{
			if (count < CONTAINER_LIMIT)
			{
				writer.WritePropertyName(AbridgeName(member.Name, count));
				WriteAbridged(writer, member.Value);
			}

			count++;
		}

		if (count > CONTAINER_LIMIT)
		{
			writer.WriteNumber(OMITTED_MEMBER, count - CONTAINER_LIMIT);
		}

		writer.WriteEndObject();
	}

	/// <summary>Writes an array of at most <see cref="CONTAINER_LIMIT"/> items, followed by a marker when any were left out.</summary>
	private static void WriteArray(Utf8JsonWriter writer, JsonElement array)
	{
		writer.WriteStartArray();
		foreach (JsonElement item in array.EnumerateArray().Take(CONTAINER_LIMIT))
		{
			WriteAbridged(writer, item);
		}

		int omitted = array.GetArrayLength() - CONTAINER_LIMIT;
		if (omitted > 0)
		{
			writer.WriteStartObject();
			writer.WriteNumber(OMITTED_MEMBER, omitted);
			writer.WriteEndObject();
		}

		writer.WriteEndArray();
	}

	/// <summary>Cuts a long member name, keeping it distinct from a sibling that starts the same way.</summary>
	private static string AbridgeName(string name, int position)
		=> name.Length <= PREVIEW_LENGTH
			? name
			: string.Create(CultureInfo.InvariantCulture, $"{Truncate(name)}…{position}");

	/// <summary>Takes at most <see cref="PREVIEW_LENGTH"/> characters, without splitting a surrogate pair.</summary>
	private static string Truncate(string text)
	{
		if (text.Length <= PREVIEW_LENGTH)
		{
			return text;
		}

		int length = char.IsHighSurrogate(text[PREVIEW_LENGTH - 1]) ? PREVIEW_LENGTH - 1 : PREVIEW_LENGTH;
		return text[..length];
	}
}
