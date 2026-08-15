// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Serializing;

/// <summary>
/// Normalizes every <see cref="DateTime"/> to UTC before writing it, and normalizes every value read back to
/// <see cref="DateTimeKind.Utc"/> without moving the instant it denotes.
/// </summary>
/// <remarks>
/// STJ's default <see cref="DateTime"/> converter already reproduces the wire format this engine needs for
/// values that are already <see cref="DateTimeKind.Utc"/> — verified empirically against the wire goldens' three
/// fractional-second precision cases, with no custom converter involved. What STJ's default
/// does <em>not</em> do is normalize a non-UTC-kind value before writing it, so a caller-supplied
/// <see cref="DateTimeKind.Local"/> or <see cref="DateTimeKind.Unspecified"/> value would silently serialize with
/// the wrong instant or no correction at all. This converter closes that one gap.
/// <para>
/// The read side has the mirror-image hazard. STJ's <see cref="Utf8JsonReader.GetDateTime"/> returns a
/// <see cref="DateTimeKind.Utc"/> value for a <c>Z</c>-suffixed string, a <see cref="DateTimeKind.Local"/> value —
/// already shifted into the host's time zone — for a string carrying any other offset (<c>+05:30</c>, say), and a
/// <see cref="DateTimeKind.Unspecified"/> value for a string with no offset at all. Relabelling all three as
/// <see cref="DateTimeKind.Utc"/> would leave the offset case holding a host-local wall clock labelled as UTC, a
/// different instant on every host whose time zone is not UTC. So the kind decides the conversion, exactly as on
/// the write side: <see cref="DateTimeKind.Utc"/> is returned unchanged (the case every engine-written value takes,
/// which keeps the checked-in goldens byte-stable), <see cref="DateTimeKind.Local"/> is converted with
/// <see cref="DateTime.ToUniversalTime"/> so the instant is preserved, and <see cref="DateTimeKind.Unspecified"/> is
/// taken to be UTC already, keeping its wall clock.
/// </para>
/// </remarks>
public sealed class UtcDateTimeConverter : JsonConverter<DateTime>
{
	/// <inheritdoc/>
	public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
	{
		DateTime value = reader.GetDateTime();

		return value.Kind switch
		{
			DateTimeKind.Local => value.ToUniversalTime(),
			DateTimeKind.Unspecified => DateTime.SpecifyKind(value, DateTimeKind.Utc),
			_ => value,
		};
	}

	/// <inheritdoc/>
	public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
	{
		ArgumentNullException.ThrowIfNull(writer);

		DateTime utc = value.Kind switch
		{
			DateTimeKind.Local => value.ToUniversalTime(),
			DateTimeKind.Unspecified => DateTime.SpecifyKind(value, DateTimeKind.Utc),
			_ => value,
		};

		writer.WriteStringValue(utc);
	}
}
