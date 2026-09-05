// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace GoldBull.ServiceNow.Api.Client.Internal;

/// <summary>
/// Reads a value typed as <see cref="object"/> as the .NET value its JSON token stands for, and writes it as its run-time type, without reflection.
/// </summary>
/// <remarks>
/// <para>
/// Reading gives a <see cref="bool"/>, a <see cref="long"/> or else a <see cref="double"/> for a number, a <see cref="DateTime"/> for text in ISO 8601 form,
/// a <see cref="string"/> for other text, and a <see cref="JsonElement"/> for an object or an array. Without a converter every value would be a
/// <see cref="JsonElement"/>.
/// </para>
/// <para>
/// Writing needs the run-time type to be described by the options; <see cref="JsonSerializerOptions.GetTypeInfo(Type)"/> throws
/// <see cref="NotSupportedException"/> for one that is not.
/// </para>
/// </remarks>
internal sealed class ServiceNowObjectConverter : JsonConverter<object>
{
	/// <inheritdoc/>
	public override object? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => reader.TokenType switch
	{
		JsonTokenType.True => true,
		JsonTokenType.False => false,
		JsonTokenType.Number when reader.TryGetInt64(out long integer) => integer,
		JsonTokenType.Number => reader.GetDouble(),
		JsonTokenType.String when reader.TryGetDateTime(out DateTime dateTime) => dateTime,
		JsonTokenType.String => reader.GetString(),
		_ => JsonElement.ParseValue(ref reader),
	};

	/// <inheritdoc/>
	public override void Write(Utf8JsonWriter writer, object value, JsonSerializerOptions options)
	{
		ArgumentNullException.ThrowIfNull(writer);
		ArgumentNullException.ThrowIfNull(value);
		ArgumentNullException.ThrowIfNull(options);

		if (value is JsonNode node)
		{
			// The run-time type of a single JSON value is internal to System.Text.Json, so no context can describe it
			node.WriteTo(writer, options);
		}
		else if (value.GetType() == typeof(object))
		{
			writer.WriteStartObject();
			writer.WriteEndObject();
		}
		else
		{
			JsonSerializer.Serialize(writer, value, options.GetTypeInfo(value.GetType()));
		}
	}
}
