// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization;

namespace GoldBull.OpsRotaPlus.Workflow;

/// <summary>Reads and writes a <see cref="MaskedJson"/> as the plain JSON value. A value that is read is masked.</summary>
public sealed class MaskedJsonConverter : JsonConverter<MaskedJson>
{
	/// <inheritdoc/>
	public override MaskedJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
		=> new(JsonElement.ParseValue(ref reader));

	/// <inheritdoc/>
	public override void Write(Utf8JsonWriter writer, MaskedJson value, JsonSerializerOptions options)
	{
		ArgumentNullException.ThrowIfNull(writer);
		ArgumentNullException.ThrowIfNull(value);

		using JsonDocument document = JsonDocument.Parse(value.ToString());
		document.RootElement.WriteTo(writer);
	}
}
