// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json.Serialization.Metadata;

namespace GoldBull.Workflow.Internal;

internal static partial class CanonicalJson
{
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
