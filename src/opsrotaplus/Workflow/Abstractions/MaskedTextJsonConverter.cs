// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>Reads and writes a <see cref="MaskedText"/> as a JSON string. A string that is read is masked.</summary>
public sealed class MaskedTextJsonConverter : JsonConverter<MaskedText>
{
	/// <inheritdoc/>
	public override MaskedText Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
		=> reader.TokenType == JsonTokenType.String
			? new MaskedText(reader.GetString()!)
			: throw new JsonException("A masked text is a JSON string.");

	/// <inheritdoc/>
	public override void Write(Utf8JsonWriter writer, MaskedText value, JsonSerializerOptions options)
	{
		ArgumentNullException.ThrowIfNull(writer);
		ArgumentNullException.ThrowIfNull(value);
		writer.WriteStringValue(value.Value);
	}
}
