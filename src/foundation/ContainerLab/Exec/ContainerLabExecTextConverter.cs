// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Exec;

/// <summary>
/// Reads a <c>stdout</c> or <c>stderr</c> value of a <c>containerlab exec --format json</c> result as text, whatever JSON token containerlab wrote for it.
/// </summary>
/// <remarks>
/// <para>
/// containerlab does not always write the captured output as a JSON string: observed live (2026-10-09), a command that prints only a number, for example
/// <c>cat /proc/sys/net/ipv4/ip_forward</c>, is emitted as <c>"stdout": 0</c> (a JSON number, without the trailing newline) instead of <c>"stdout": "0\n"</c>. A
/// string-typed property would fail deserialization and surface as <see cref="Exceptions.ContainerLabErrorCodes.UNKNOWN"/> for a perfectly successful command.
/// </para>
/// <para>
/// A string token is returned as is. Any other token (number, <see langword="true"/>/<see langword="false"/>, object, array) is returned as its raw JSON text, and
/// <see langword="null"/> as an empty string. Whether containerlab also turns object-like or array-like output into JSON objects or arrays has not been
/// verified; this converter keeps their raw text rather than failing.
/// </para>
/// </remarks>
/// <seealso cref="ContainerLabExecCommandResult"/>
internal sealed class ContainerLabExecTextConverter : JsonConverter<string>
{
	/// <inheritdoc />
	public override bool HandleNull => true;

	/// <inheritdoc />
	public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		switch (reader.TokenType)
		{
			case JsonTokenType.String:
				return reader.GetString() ?? string.Empty;
			case JsonTokenType.Null:
				return string.Empty;
			default:
				using (JsonDocument document = JsonDocument.ParseValue(ref reader))
				{
					return document.RootElement.GetRawText();
				}
		}
	}

	/// <inheritdoc />
	public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options)
	{
		ArgumentNullException.ThrowIfNull(writer);
		writer.WriteStringValue(value);
	}
}
