// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>
/// A host-written JSON value with the e-mail addresses and phone numbers in its string values and property names masked,
/// for step inputs that are recorded in workflow history.
/// </summary>
/// <remarks>
/// <para>
/// The value is copied and masked when it is built, so before the engine serializes a step input, and again when it is
/// read from JSON. In JSON it is the plain value. Masking a masked value changes nothing. Property names that become equal
/// are kept apart by a number, such as <c>[email]</c> and <c>[email]#2</c>.
/// </para>
/// <para>
/// Strings and property names are masked as <see cref="MaskedText"/> masks text, and the same gaps apply. Numbers are not
/// masked, so a phone number held as a JSON number is recorded.
/// </para>
/// <para>The patterns are part of version 1 of the step contracts.</para>
/// </remarks>
[JsonConverter(typeof(MaskedJsonConverter))]
public sealed class MaskedJson
{
	/// <summary>The most characters the masked value may have as compact JSON.</summary>
	public const int MaxLength = 262_144;

	private readonly string _json;

	/// <summary>Initializes a new instance of the <see cref="MaskedJson"/> class, masking a copy of <paramref name="value"/>.</summary>
	/// <param name="value">The JSON value to mask; it is not changed.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="value"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// Thrown when the masked value is longer than <see cref="MaxLength"/>, or one of its strings is longer than
	/// <see cref="MaskedText.MaxLength"/>. The message does not quote the value.
	/// </exception>
	public MaskedJson(JsonNode value)
	{
		ArgumentNullException.ThrowIfNull(value);

		// Serializing first turns every kind of JsonValue (a char or an object included) into plain JSON to walk.
		using JsonDocument document = JsonDocument.Parse(value.ToJsonString());
		_json = Mask(document.RootElement);
	}

	internal MaskedJson(JsonElement value) => _json = Mask(value);

	/// <summary>Gets the masked JSON value.</summary>
	/// <value>A new copy of the masked JSON value on every call.</value>
	public JsonNode Value => JsonNode.Parse(_json)!;

	/// <summary>Masks a JSON value.</summary>
	/// <param name="value">The JSON value to mask.</param>
	/// <returns>The masked value, or <see langword="null"/> when <paramref name="value"/> is <see langword="null"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when the value is too long.</exception>
	[return: NotNullIfNotNull(nameof(value))]
	public static implicit operator MaskedJson?(JsonNode? value) => value is null ? null : new MaskedJson(value);

	/// <summary>Masks a JSON value; the named form of the conversion from <see cref="JsonNode"/>.</summary>
	/// <param name="value">The JSON value to mask.</param>
	/// <returns>The masked value, or <see langword="null"/> when <paramref name="value"/> is <see langword="null"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when the value is too long.</exception>
	[return: NotNullIfNotNull(nameof(value))]
	public static MaskedJson? FromJsonNode(JsonNode? value) => value;

	/// <inheritdoc/>
	public override string ToString() => _json;

	private static string Mask(JsonElement element)
	{
		ArrayBufferWriter<byte> buffer = new();

		// The relaxed encoder keeps the length independent of how the source escaped its text.
		using (Utf8JsonWriter writer = new(buffer, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
		{
			Write(writer, element);
		}

		string json = Encoding.UTF8.GetString(buffer.WrittenSpan);

		return json.Length <= MaxLength
			? json
			: throw new ArgumentException($"The masked JSON value is longer than {MaxLength} characters.");
	}

	private static void Write(Utf8JsonWriter writer, JsonElement element)
	{
		switch (element.ValueKind)
		{
			case JsonValueKind.Object:
				WriteObject(writer, element);
				break;
			case JsonValueKind.Array:
				writer.WriteStartArray();

				foreach (JsonElement item in element.EnumerateArray())
				{
					Write(writer, item);
				}

				writer.WriteEndArray();
				break;
			case JsonValueKind.String:
				writer.WriteStringValue(TextMasker.Mask(element.GetString()!));
				break;
			default:
				element.WriteTo(writer);
				break;
		}
	}

	private static void WriteObject(Utf8JsonWriter writer, JsonElement element)
	{
		// The last number used for each name, so many equal names are not searched again and again.
		Dictionary<string, int> numbers = new(StringComparer.Ordinal);
		writer.WriteStartObject();

		foreach (JsonProperty property in element.EnumerateObject())
		{
			string name = TextMasker.Mask(property.Name);
			string unique = name;

			if (numbers.TryGetValue(name, out int number))
			{
				do
				{
					// No space: a space and a digit after "+1234567" would read as a phone number.
					unique = $"{name}#{++number}";
				}
				while (numbers.ContainsKey(unique));

				numbers[name] = number;
			}

			numbers.TryAdd(unique, 1);
			writer.WritePropertyName(unique);
			Write(writer, property.Value);
		}

		writer.WriteEndObject();
	}
}
