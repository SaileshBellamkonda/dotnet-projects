// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Utils.TestFixtures;

namespace GoldBull.Utils;

/// <summary>
/// Tests of the daylight-saving handling of <see cref="IDateTimeConverter"/>: the converted clock, the offset and the printed zone name must agree.
/// </summary>
public class DefaultDateTimeConverterDaylightTests(DateTimeConverterTestFixture fixture) : IClassFixture<DateTimeConverterTestFixture>
{
	private const string ZONE_KEY = "Central Standard Time";

	private readonly IDateTimeConverter _converter = (fixture ?? throw new ArgumentNullException(nameof(fixture))).ServiceProvider.GetRequiredKeyedService<IDateTimeConverter>(ZONE_KEY);

	/// <summary>
	/// A summer instant converts to the daylight-saving offset of the zone, not to its standard offset.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Convert_DateTimeOffset_UsesTheDaylightOffset_InSummer()
	{
		DateTimeOffset utc = new(2025, 7, 15, 12, 0, 0, TimeSpan.Zero);

		DateTimeOffset result = _converter.Convert(utc);

		Assert.Equal(TimeSpan.FromHours(-5), result.Offset);
		Assert.Equal(7, result.Hour);
		Assert.Equal(utc, result);
	}

	/// <summary>
	/// A winter instant converts to the standard offset of the zone.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Convert_DateTimeOffset_UsesTheStandardOffset_InWinter()
	{
		DateTimeOffset utc = new(2025, 1, 15, 12, 0, 0, TimeSpan.Zero);

		DateTimeOffset result = _converter.Convert(utc);

		Assert.Equal(TimeSpan.FromHours(-6), result.Offset);
		Assert.Equal(6, result.Hour);
	}

	/// <summary>
	/// The clock printed for a summer instant is the daylight-saving clock, next to the daylight-saving abbreviation.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Format_DateTimeOffset_PrintsTheDaylightClockWithTheDaylightName_InSummer()
	{
		DateTimeOffset utc = new(2025, 7, 15, 12, 0, 0, TimeSpan.Zero);

		string text = _converter.Format(utc, "yyyy-MM-dd HH:mm");

		Assert.Equal("2025-07-15 07:00 CDT", text);
	}

	/// <summary>
	/// The clock printed for a winter instant is the standard clock, next to the standard abbreviation.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Format_DateTimeOffset_PrintsTheStandardClockWithTheStandardName_InWinter()
	{
		DateTimeOffset utc = new(2025, 1, 15, 12, 0, 0, TimeSpan.Zero);

		string text = _converter.Format(utc, "yyyy-MM-dd HH:mm");

		Assert.Equal("2025-01-15 06:00 CST", text);
	}

	/// <summary>
	/// A UTC <see cref="DateTime"/> in summer prints the daylight-saving clock and name.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Format_DateTime_PrintsTheDaylightClockWithTheDaylightName_ForAUtcValueInSummer()
	{
		DateTime utc = new(2025, 7, 15, 12, 0, 0, DateTimeKind.Utc);

		string text = _converter.Format(utc, "yyyy-MM-dd HH:mm");

		Assert.Equal("2025-07-15 07:00 CDT", text);
	}

	/// <summary>
	/// For a value of unspecified or local kind, which is read as local time, the printed name follows the instant that is printed, around the
	/// spring-forward transition of the zone.
	/// </summary>
	/// <param name="kind">The kind of the value.</param>
	[Theory]
	[InlineData(DateTimeKind.Unspecified)]
	[InlineData(DateTimeKind.Local)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Format_DateTime_NamesTheZoneOfThePrintedInstant_ForAValueReadAsLocalTime(DateTimeKind kind)
	{
		TimeZoneInfo zone = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");

		// Spring forward 2025-03-09 at 02:00 local time (08:00 UTC): sweep the two days around it.
		for (DateTime value = new(2025, 3, 8, 0, 0, 0, kind); value < new DateTime(2025, 3, 10, 0, 0, 0, kind); value = value.AddMinutes(30))
		{
			string expectedName = zone.IsDaylightSavingTime(value.ToUniversalTime()) ? "CDT" : "CST";

			string text = _converter.Format(value, "yyyy-MM-dd HH:mm");

			Assert.EndsWith(" " + expectedName, text, StringComparison.Ordinal);
		}
	}
}
