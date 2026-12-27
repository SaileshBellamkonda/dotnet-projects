// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;

namespace GoldBull.Workflow.Testing.Internal;

/// <summary>Masks the values of named properties in JSON, and in JSON that a string of it holds.</summary>
/// <param name="names">The property names whose values are masked. The set decides how names compare.</param>
internal sealed class SecretMask(ISet<string> names)
{
	private const string MASKED_TEXT = "***";

	/// <summary>Masks a JSON document.</summary>
	/// <param name="json">The document.</param>
	/// <returns>The masked document, or <see langword="null"/> when there is nothing to mask and the text can stay.</returns>
	/// <exception cref="JsonException">Thrown when <paramref name="json"/> is not JSON.</exception>
	internal string? Apply(string json)
	{
		using JsonDocument document = JsonDocument.Parse(json);
		using MemoryStream target = new();
		bool changed;
		using (Utf8JsonWriter writer = new(target))
		{
			changed = Write(writer, document.RootElement);
		}

		return changed ? Encoding.UTF8.GetString(target.ToArray()) : null;
	}

	private bool Write(Utf8JsonWriter writer, JsonElement value)
	{
		bool changed = false;
		switch (value.ValueKind)
		{
			case JsonValueKind.Object:
				writer.WriteStartObject();
				foreach (JsonProperty member in value.EnumerateObject())
				{
					writer.WritePropertyName(member.Name);
					if (names.Contains(member.Name) && member.Value.ValueKind != JsonValueKind.Null)
					{
						WriteMasked(writer, member.Value.ValueKind);
						changed = true;
					}
					else
					{
						changed |= Write(writer, member.Value);
					}
				}

				writer.WriteEndObject();
				break;
			case JsonValueKind.Array:
				writer.WriteStartArray();
				foreach (JsonElement item in value.EnumerateArray())
				{
					changed |= Write(writer, item);
				}

				writer.WriteEndArray();
				break;
			case JsonValueKind.String when MaskEmbedded(value.GetString()!) is { } masked:
				writer.WriteStringValue(masked);
				changed = true;
				break;
			default:
				value.WriteTo(writer);
				break;
		}

		return changed;
	}

	// Payloads are stored as strings that hold JSON.
	private string? MaskEmbedded(string text)
	{
		ReadOnlySpan<char> start = text.AsSpan().TrimStart();
		if (start.IsEmpty || start[0] is not ('{' or '[' or '"'))
		{
			return null;
		}

		try
		{
			return Apply(text);
		}
		catch (JsonException)
		{
			return null;
		}
	}

	// Of the same JSON type, so that code reading the payload still can.
	private static void WriteMasked(Utf8JsonWriter writer, JsonValueKind kind)
	{
		switch (kind)
		{
			case JsonValueKind.Object:
				writer.WriteStartObject();
				writer.WriteEndObject();
				break;
			case JsonValueKind.Array:
				writer.WriteStartArray();
				writer.WriteEndArray();
				break;
			case JsonValueKind.Number:
				writer.WriteNumberValue(0);
				break;
			case JsonValueKind.True or JsonValueKind.False:
				writer.WriteBooleanValue(false);
				break;
			default:
				writer.WriteStringValue(MASKED_TEXT);
				break;
		}
	}
}
