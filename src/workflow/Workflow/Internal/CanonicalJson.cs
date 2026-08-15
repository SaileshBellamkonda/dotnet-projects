// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json.Serialization.Metadata;

namespace GoldBull.Workflow.Internal;

/// <summary>Writes a value as canonical JSON (RFC 8785), so that equal values are written alike by every host.</summary>
/// <remarks>
/// <para>
/// The value is serialized with fixed options, never with the host's <see cref="IPayloadSerializer"/>: camel case
/// property names, null properties left out, enums as their names and dates in UTC. The result is then written with its
/// properties sorted by UTF-16 code unit, numbers in their ECMAScript form, no white space and no Unicode normalization.
/// Public fields are part of the form, like public properties, so the elements of a tuple and the fields of a class
/// without properties are written.
/// </para>
/// <para>
/// A nested value is written by the declared type of its position (a property, a field, a collection element or a dictionary
/// value), as the serializer does, and by its own type only where the declared type is <see cref="object"/> or is configured
/// for polymorphism. A value of a derived type, or of a type that implements a declared interface, whose own type has members
/// the declared type does not write would lose them, so it is refused instead. A derived value with no such member is accepted.
/// </para>
/// <para>
/// What the form cannot hold exactly is refused rather than rounded or replaced: a number whose value changes on the way
/// through a double and back to the shortest form, a property name given twice, an unpaired surrogate (also inside a
/// <see cref="JsonNode"/>, whose strings the built-in converters would otherwise write with a replacement character) and, as
/// described above, a value that would lose members.
/// </para>
/// <para>
/// The input is read once: every getter is called and every sequence is enumerated by the serializer alone, which runs the
/// checks above on the values as it writes them. A sequence that can be read only once is written like its list.
/// </para>
/// <para>
/// A refusal says what kind of problem the input has and quotes nothing from it: no value, no property name and no message
/// of the serializer, the parser or a member of the input, which can carry both. It is always an
/// <see cref="ArgumentException"/> without an inner exception.
/// </para>
/// </remarks>
internal static class CanonicalJson
{
	// The depth at which the serializer gives up, so a walk deeper than that is its error to report.
	private const int MAX_DEPTH = 64;

	private const string UNPAIRED_SURROGATE = "The input holds a string with an unpaired surrogate.";

	private static readonly JsonSerializerOptions _options = new()
	{
		PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
		DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
		IncludeFields = true,
		TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { CheckDeclaredContract } },
		Converters =
		{
			new UtcDateTimeConverter(),
			new UtcDateTimeOffsetConverter(),
			new JsonStringEnumConverter(),
			new WellFormedStringConverter(),
			new WellFormedCharConverter(),
			new WellFormedNodeConverter(),
		},
	};

	/// <summary>Writes <paramref name="value"/> as canonical JSON.</summary>
	/// <param name="value">The value to write. A <see cref="PreSerializedPayload"/> stands for the JSON it holds.</param>
	/// <returns>The canonical text; <c>null</c> when there is no value.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="value"/> holds a number a double cannot hold exactly, a property name twice, an unpaired surrogate or a
	/// derived value that its position would write without its own members, an object cycle, a nesting deeper than the serializer
	/// allows, a type it cannot write, a member that throws when it is read, or a <see cref="PreSerializedPayload"/> that is not valid
	/// JSON. The message quotes nothing from <paramref name="value"/> and there is no inner exception.
	/// </exception>
	public static string Serialize(object? value)
	{
		JsonElement element;
		if (value is PreSerializedPayload raw)
		{
			try
			{
				using JsonDocument document = JsonDocument.Parse(raw.Text ?? "null");
				element = document.RootElement.Clone();
			}
			catch (JsonException)
			{
				// The parser's message quotes the text and names where it went wrong.
				throw new ArgumentException("The pre-serialized payload does not hold valid JSON.", nameof(value));
			}
		}
		else
		{
			try
			{
				element = value is null
					? JsonSerializer.SerializeToElement<object?>(null, _options)
					: JsonSerializer.SerializeToElement(value, value.GetType(), _options);
			}
			catch (Refusal refusal)
			{
				throw new ArgumentException(refusal.Message, nameof(value));
			}
			catch (JsonException exception) when (exception.InnerException is InvalidOperationException)
			{
				// A parsed document the value holds names half of a surrogate pair, which cannot be written again. The
				// serializer's own message carries the path of the member, which holds the names of the input.
				throw new ArgumentException("The input holds JSON with an unpaired surrogate.", nameof(value));
			}
			catch (Exception exception) when (!exception.IsFatal())
			{
				// The serializer's messages carry the names of the input, and what a getter or a sequence of it throws can
				// carry anything.
				throw new ArgumentException(
					"The input cannot be written as JSON: it holds an object cycle, nests too deeply, holds a type that cannot be written or has a member that failed when it was read.",
					nameof(value));
			}
		}

		StringBuilder text = new();
		Write(text, element);
		return text.ToString();
	}

	/// <summary>Makes a contract of the serializer refuse a value that it would write with fewer members than the value has.</summary>
	/// <param name="contract">The contract of one type.</param>
	/// <remarks>
	/// The serializer writes a nested value by the declared type of its position (a property, a field, a collection element or a
	/// dictionary value) and by its runtime type only where that is <see cref="object"/> or the type is configured for
	/// polymorphism, so a derived value would silently lose its own members, and two values that differ only in them would be
	/// written alike. The serializer calls the check with each object it is about to write by this contract.
	/// </remarks>
	private static void CheckDeclaredContract(JsonTypeInfo contract)
	{
		if (contract.Kind != JsonTypeInfoKind.Object)
		{
			return;
		}

		// A type that implements IJsonOnSerializing has its own callback here already.
		Action<object>? own = contract.OnSerializing;
		contract.OnSerializing = value =>
		{
			own?.Invoke(value);

			Type runtime = value.GetType();
			if (runtime != contract.Type)
			{
				RequireNoMembersBeyond(contract, TryGetTypeInfo(runtime));
			}
		};
	}

	/// <summary>Refuses a node that holds an unpaired surrogate in a string, a char or a property name, wherever it sits in the node.</summary>
	/// <param name="node">The node.</param>
	/// <param name="depth">The depth of the node in the input.</param>
	/// <exception cref="Refusal">The node holds an unpaired surrogate.</exception>
	/// <exception cref="InvalidOperationException">A node of a parsed document holds escapes that name half of a surrogate pair.</exception>
	private static void RequireWellFormedNode(JsonNode node, int depth)
	{
		if (depth > MAX_DEPTH)
		{
			return;
		}

		switch (node)
		{
			case JsonObject members:
				foreach (KeyValuePair<string, JsonNode?> member in members)
				{
					_ = Checked(member.Key);
					if (member.Value is not null)
					{
						RequireWellFormedNode(member.Value, depth + 1);
					}
				}

				break;

			case JsonArray items:
				foreach (JsonNode? item in items)
				{
					if (item is not null)
					{
						RequireWellFormedNode(item, depth + 1);
					}
				}

				break;

			case JsonValue leaf:
				if (leaf.TryGetValue(out string? text))
				{
					_ = Checked(text);
				}
				else if (leaf.TryGetValue(out char character))
				{
					_ = Checked(character.ToString());
				}

				break;

			default:
				break;
		}
	}

	private static void RequireNoMembersBeyond(JsonTypeInfo declaredInfo, JsonTypeInfo? runtimeInfo)
	{
		if (runtimeInfo is not { Kind: JsonTypeInfoKind.Object })
		{
			return;
		}

		HashSet<string> written = declaredInfo.Properties.Where(static property => property.Get is not null).Select(static property => property.Name).ToHashSet(StringComparer.Ordinal);
		if (runtimeInfo.Properties.Any(property => property.Get is not null && !written.Contains(property.Name)))
		{
			throw new Refusal(
				"The input holds a value whose type has members that the declared type of its position does not write. Declare the position as object, or hold the declared type.");
		}
	}

	private static JsonTypeInfo? TryGetTypeInfo(Type type)
	{
		try
		{
			return _options.GetTypeInfo(type);
		}
		catch (NotSupportedException)
		{
			// A type the serializer cannot write: it says so itself when it writes the value.
			return null;
		}
		catch (InvalidOperationException)
		{
			return null;
		}
	}

	private static void Write(StringBuilder text, JsonElement element)
	{
		switch (element.ValueKind)
		{
			case JsonValueKind.Object:
				WriteObject(text, element);
				break;

			case JsonValueKind.Array:
				text.Append('[');
				string separator = string.Empty;
				foreach (JsonElement item in element.EnumerateArray())
				{
					text.Append(separator);
					Write(text, item);
					separator = ",";
				}

				text.Append(']');
				break;

			case JsonValueKind.String:
				WriteString(text, Decode(element.GetString));
				break;

			case JsonValueKind.Number:
				WriteNumber(text, element.GetRawText());
				break;

			default:
				text.Append(element.GetRawText());
				break;
		}
	}

	private static void WriteObject(StringBuilder text, JsonElement element)
	{
		List<(string Name, JsonElement Value)> properties = [];
		foreach (JsonProperty property in element.EnumerateObject())
		{
			properties.Add((Decode(() => property.Name), property.Value));
		}

		properties.Sort(static (left, right) => string.CompareOrdinal(left.Name, right.Name));

		text.Append('{');
		for (int index = 0; index < properties.Count; index++)
		{
			(string name, JsonElement value) = properties[index];
			if (index > 0)
			{
				if (string.Equals(name, properties[index - 1].Name, StringComparison.Ordinal))
				{
					throw new ArgumentException("The JSON names a property twice in one object.");
				}

				text.Append(',');
			}

			WriteString(text, name);
			text.Append(':');
			Write(text, value);
		}

		text.Append('}');
	}

	/// <summary>Reads a string of a parsed document, whose escapes may name half of a surrogate pair.</summary>
	private static string Decode(Func<string?> read)
	{
		try
		{
			return read()!;
		}
		catch (InvalidOperationException)
		{
			throw new ArgumentException("The JSON holds a string with an unpaired surrogate.");
		}
	}

	private static void WriteString(StringBuilder text, string value)
	{
		text.Append('"');
		foreach (char character in value)
		{
			_ = character switch
			{
				'"' => text.Append("\\\""),
				'\\' => text.Append(@"\\"),
				'\b' => text.Append(@"\b"),
				'\t' => text.Append(@"\t"),
				'\n' => text.Append(@"\n"),
				'\f' => text.Append(@"\f"),
				'\r' => text.Append(@"\r"),
				< ' ' => text.Append(CultureInfo.InvariantCulture, $"\\u{(int)character:x4}"),
				_ => text.Append(character),
			};
		}

		text.Append('"');
	}

	/// <summary>Writes a number as ECMAScript writes the double that holds it, refusing one no double holds.</summary>
	private static void WriteNumber(StringBuilder text, string raw)
	{
		double value = double.Parse(raw, NumberStyles.Float, CultureInfo.InvariantCulture);
		string shortest = value.ToString("R", CultureInfo.InvariantCulture);
		(bool Negative, string Digits, long Exponent) number = Decompose(shortest);
		if (!double.IsFinite(value) || Decompose(raw) != number)
		{
			throw new ArgumentException("A number of the input cannot be held exactly by a JSON double. Pass it as a string.");
		}

		(bool negative, string digits, long exponent) = number;
		if (digits.Length == 0)
		{
			text.Append('0');
			return;
		}

		if (negative)
		{
			text.Append('-');
		}

		// The notation of ECMAScript's Number::toString, where point is the position of the decimal point in the digits.
		int count = digits.Length;
		int point = count + (int)exponent;
		if (point >= count && point <= 21)
		{
			text.Append(digits).Append('0', point - count);
		}
		else if (point is > 0 and <= 21)
		{
			text.Append(digits, 0, point).Append('.').Append(digits, point, count - point);
		}
		else if (point is > -6 and <= 0)
		{
			text.Append("0.").Append('0', -point).Append(digits);
		}
		else
		{
			text.Append(digits[0]);
			if (count > 1)
			{
				text.Append('.').Append(digits, 1, count - 1);
			}

			text.Append('e').Append(point > 0 ? "+" : string.Empty).Append(CultureInfo.InvariantCulture, $"{point - 1}");
		}
	}

	/// <summary>Splits a number's text into its sign, significant digits and power of ten, so that two texts of one value compare equal.</summary>
	private static (bool Negative, string Digits, long Exponent) Decompose(string number)
	{
		bool negative = number.StartsWith('-');
		ReadOnlySpan<char> rest = number.AsSpan(negative ? 1 : 0);

		long exponent = 0;
		int marker = rest.IndexOfAny('e', 'E');
		if (marker >= 0)
		{
			// An exponent too long to read belongs to a number no double holds, unless every digit is zero.
			if (!long.TryParse(rest[(marker + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out exponent))
			{
				exponent = long.MaxValue;
			}

			rest = rest[..marker];
		}

		int dot = rest.IndexOf('.');
		string digits = dot < 0 ? rest.ToString() : string.Concat(rest[..dot], rest[(dot + 1)..]);
		if (dot >= 0)
		{
			exponent -= rest.Length - dot - 1;
		}

		string significant = digits.TrimStart('0').TrimEnd('0');
		if (significant.Length == 0)
		{
			return (false, string.Empty, 0);
		}

		exponent += digits.Length - digits.TrimEnd('0').Length;
		return (negative, significant, exponent);
	}

	/// <summary>Refuses a string that is not well formed, which the serializer would otherwise write with replacement characters.</summary>
	/// <param name="value">The string.</param>
	/// <returns><paramref name="value"/>.</returns>
	/// <exception cref="ArgumentException"><paramref name="value"/> holds an unpaired surrogate.</exception>
	public static string RequireWellFormed(string value)
		=> IsWellFormed(value) ? value : throw new ArgumentException(UNPAIRED_SURROGATE, nameof(value));

	/// <summary>Refuses a string of the input, while it is being written, that is not well formed.</summary>
	private static string Checked(string value)
		=> IsWellFormed(value) ? value : throw new Refusal(UNPAIRED_SURROGATE);

	private static bool IsWellFormed(string value)
	{
		for (int index = 0; index < value.Length; index++)
		{
			if (char.IsHighSurrogate(value[index]) && index + 1 < value.Length && char.IsLowSurrogate(value[index + 1]))
			{
				index++;
			}
			else if (char.IsSurrogate(value[index]))
			{
				return false;
			}
		}

		return true;
	}

	/// <summary>A refusal of this form, whose message is fixed text. Anything else thrown while writing is the input's own.</summary>
	[SuppressMessage("Design", "CA1032:Implement standard exception constructors", Justification = "Thrown and caught in this class only, always with a fixed message.")]
	private sealed class Refusal(string message) : ArgumentException(message);

	private sealed class UtcDateTimeOffsetConverter : JsonConverter<DateTimeOffset>
	{
		public override DateTimeOffset Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
			=> reader.GetDateTimeOffset();

		public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options)
			=> writer.WriteStringValue(value.UtcDateTime);
	}

	private sealed class WellFormedStringConverter : JsonConverter<string>
	{
		public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
			=> reader.GetString();

		public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
			=> writer.WriteStringValue(Checked(value));

		public override void WriteAsPropertyName(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
			=> writer.WritePropertyName(Checked(value));
	}

	private sealed class WellFormedCharConverter : JsonConverter<char>
	{
		public override char Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
			=> reader.GetString()![0];

		public override void Write(Utf8JsonWriter writer, char value, JsonSerializerOptions options)
			=> writer.WriteStringValue(Checked(value.ToString()));

		public override void WriteAsPropertyName(Utf8JsonWriter writer, char value, JsonSerializerOptions options)
			=> writer.WritePropertyName(Checked(value.ToString()));
	}

	// A node built from a string or a char is written by the built-in converters, which replace half of a surrogate pair.
	private sealed class WellFormedNodeConverter : JsonConverter<JsonNode>
	{
		public override bool CanConvert(Type typeToConvert) => typeof(JsonNode).IsAssignableFrom(typeToConvert);

		public override JsonNode? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
			=> JsonNode.Parse(ref reader);

		public override void Write(Utf8JsonWriter writer, JsonNode value, JsonSerializerOptions options)
		{
			try
			{
				RequireWellFormedNode(value, writer.CurrentDepth);
			}
			catch (InvalidOperationException)
			{
				// A node of a parsed document, whose escapes name half of a surrogate pair, cannot be read as a string.
				throw new Refusal(UNPAIRED_SURROGATE);
			}

			value.WriteTo(writer, options);
		}
	}
}
