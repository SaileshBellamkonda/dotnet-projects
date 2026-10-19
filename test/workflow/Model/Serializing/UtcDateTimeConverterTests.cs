// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Serializing;

/// <summary>
/// Proves <see cref="UtcDateTimeConverter"/> normalizes non-UTC-kind <see cref="DateTime"/> values before
/// writing — the one place STJ's default <see cref="DateTime"/> converter would silently diverge, since it
/// serializes whatever offset/kind it's given rather than normalizing to UTC — and, on the read
/// side, preserves the instant of every offset-carrying string rather than relabelling a host-local value as UTC.
/// </summary>
/// <remarks>
/// The read assertions are written to hold on any host time zone: STJ hands back a
/// <see cref="DateTimeKind.Local"/> value for an offset string, so a converter that merely relabelled it would
/// only be caught on a host that is not at UTC. Expectations are therefore fixed UTC literals or
/// <see cref="DateTimeOffset"/>-derived, never anything involving <see cref="TimeZoneInfo.Local"/>, and the
/// sweep below covers the repeated hour of every daylight-saving fall-back on whatever zone the host has.
/// </remarks>
public sealed class UtcDateTimeConverterTests
{
	private static readonly JsonSerializerOptions _options = new() { Converters = { new UtcDateTimeConverter() } };

	private sealed record Wrapper(DateTime Value);

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Constructed by the deserializer while binding the nullable-path JSON to a property.")]
	private sealed record NullableWrapper(DateTime? Value);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Write_LocalKind_ConvertsToUtcBeforeSerializing()
	{
		DateTime local = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc).ToLocalTime();

		string json = JsonSerializer.Serialize(new Wrapper(local), _options);

		Assert.Equal("""{"Value":"2026-01-02T03:04:05Z"}""", json);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Write_UnspecifiedKind_IsAssumedAlreadyUtc()
	{
		DateTime unspecified = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Unspecified);

		string json = JsonSerializer.Serialize(new Wrapper(unspecified), _options);

		Assert.Equal("""{"Value":"2026-01-02T03:04:05Z"}""", json);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Write_UtcKind_PassesThroughUnchanged()
	{
		DateTime utc = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc).AddTicks(1234567);

		string json = JsonSerializer.Serialize(new Wrapper(utc), _options);

		Assert.Equal("""{"Value":"2026-01-02T03:04:05.1234567Z"}""", json);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Read_ZSuffixedString_ProducesUtcKind()
	{
		Wrapper wrapper = JsonSerializer.Deserialize<Wrapper>("""{"Value":"2026-01-02T03:04:05Z"}""", _options)!;

		Assert.Equal(DateTimeKind.Utc, wrapper.Value.Kind);
		Assert.Equal(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc), wrapper.Value);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Read_ZSuffixedStringWithFractionalSeconds_KeepsEveryTick()
	{
		Wrapper wrapper = JsonSerializer.Deserialize<Wrapper>("""{"Value":"2026-01-02T03:04:05.1234567Z"}""", _options)!;

		Assert.Equal(DateTimeKind.Utc, wrapper.Value.Kind);
		Assert.Equal(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc).AddTicks(1234567), wrapper.Value);
	}

	/// <summary>
	/// An offset string is the case the old relabelling got wrong: STJ returns it as <see cref="DateTimeKind.Local"/>,
	/// already shifted into the host's zone, and stamping that wall clock as UTC moved the instant by the host's
	/// own offset.
	/// </summary>
	[Theory]
	[InlineData("2026-01-01T10:00:00+05:30", 2026, 1, 1, 4, 30, 0)]
	[InlineData("2026-07-01T10:00:00-08:00", 2026, 7, 1, 18, 0, 0)]
	[InlineData("2026-01-01T00:30:00+14:00", 2025, 12, 31, 10, 30, 0)]
	[InlineData("2026-03-08T02:30:00-05:00", 2026, 3, 8, 7, 30, 0)]
	[InlineData("2026-01-02T03:04:05+00:00", 2026, 1, 2, 3, 4, 5)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Read_OffsetString_PreservesTheInstantAndProducesUtcKind(string value, int year, int month, int day, int hour, int minute, int second)
	{
		DateTime expected = new(year, month, day, hour, minute, second, DateTimeKind.Utc);

		Wrapper wrapper = JsonSerializer.Deserialize<Wrapper>($$$"""{"Value":"{{{value}}}"}""", _options)!;

		Assert.Equal(DateTimeKind.Utc, wrapper.Value.Kind);
		Assert.Equal(expected, wrapper.Value);
		Assert.Equal(DateTimeOffset.Parse(value, CultureInfo.InvariantCulture).UtcDateTime, wrapper.Value);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Read_OffsetStringWithFractionalSeconds_KeepsEveryTick()
	{
		Wrapper wrapper = JsonSerializer.Deserialize<Wrapper>("""{"Value":"2026-01-01T10:00:00.1234567+05:30"}""", _options)!;

		Assert.Equal(DateTimeKind.Utc, wrapper.Value.Kind);
		Assert.Equal(new DateTime(2026, 1, 1, 4, 30, 0, DateTimeKind.Utc).AddTicks(1234567), wrapper.Value);
	}

	/// <summary>
	/// A string with no offset carries no zone to convert from, so it is taken as UTC already — the same
	/// assumption the write side makes for an <see cref="DateTimeKind.Unspecified"/> value.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Read_StringWithNoOffset_KeepsTheWallClockAndProducesUtcKind()
	{
		Wrapper wrapper = JsonSerializer.Deserialize<Wrapper>("""{"Value":"2026-01-02T03:04:05"}""", _options)!;

		Assert.Equal(DateTimeKind.Utc, wrapper.Value.Kind);
		Assert.Equal(new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc), wrapper.Value);
	}

	/// <summary>
	/// Converts every quarter hour of two years, written with a fixed offset, and requires the exact instant back.
	/// </summary>
	/// <remarks>
	/// On a host zone with daylight saving this walks through the repeated hour of each fall-back, where a
	/// <see cref="DateTimeKind.Local"/> value no longer identifies a unique instant — the case a
	/// <see cref="DateTime.ToUniversalTime"/> on STJ's already-localized value would resolve to the wrong one. On a
	/// host at UTC it is simply a wide round-trip check.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Read_OffsetStringAtEveryQuarterHourOfTwoYears_AlwaysRecoversTheExactInstant()
	{
		TimeSpan offset = TimeSpan.FromHours(5.5);
		DateTime end = new(2028, 1, 1, 0, 0, 0, DateTimeKind.Utc);

		for (DateTime expected = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc); expected < end; expected = expected.AddMinutes(15))
		{
			string text = new DateTimeOffset(expected).ToOffset(offset).ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);

			Wrapper wrapper = JsonSerializer.Deserialize<Wrapper>($$$"""{"Value":"{{{text}}}"}""", _options)!;

			Assert.Equal(DateTimeKind.Utc, wrapper.Value.Kind);
			Assert.True(expected == wrapper.Value, $"'{text}' read as {wrapper.Value:O}, expected {expected:O}.");
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Read_NullableOffsetString_PreservesTheInstantAndProducesUtcKind()
	{
		NullableWrapper wrapper = JsonSerializer.Deserialize<NullableWrapper>("""{"Value":"2026-01-01T10:00:00+05:30"}""", _options)!;

		Assert.NotNull(wrapper.Value);
		Assert.Equal(DateTimeKind.Utc, wrapper.Value.Value.Kind);
		Assert.Equal(new DateTime(2026, 1, 1, 4, 30, 0, DateTimeKind.Utc), wrapper.Value.Value);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Read_NullableNull_StaysNull()
	{
		NullableWrapper wrapper = JsonSerializer.Deserialize<NullableWrapper>("""{"Value":null}""", _options)!;

		Assert.Null(wrapper.Value);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void RoundTrip_LocalKind_ReadsBackTheSameInstantAsUtc()
	{
		DateTime local = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc).AddTicks(1234567).ToLocalTime();

		string json = JsonSerializer.Serialize(new Wrapper(local), _options);
		Wrapper wrapper = JsonSerializer.Deserialize<Wrapper>(json, _options)!;

		Assert.Equal(DateTimeKind.Utc, wrapper.Value.Kind);
		Assert.Equal(local.ToUniversalTime(), wrapper.Value);
	}
}
