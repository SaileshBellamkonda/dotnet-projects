// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Typing;

/// <summary>
/// Tests of the reader and writer of the <c>duration</c> type (section 5.1 of the TextExtract specification): the clock form and the unit form, the textual form that
/// format version 3 adds, the order and the case of the units, the boundary of the .NET time span, and the invariant standard <c>c</c> text.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DurationTextTests
{
	/// <summary>Texts with the ticks they read to, beyond the table of the specification: every unit, zero amounts, leading zeros, and the largest span.</summary>
	public static TheoryData<string, long> Durations => new()
	{
		{ "0:00:00", 0 },
		{ "000:00:00", 0 },
		{ "00000000000000000000001:00:00", TimeSpan.TicksPerHour },
		{ "0:59:59", (59 * TimeSpan.TicksPerMinute) + (59 * TimeSpan.TicksPerSecond) },
		{ "256204778:48:05", 9_223_372_036_850_000_000 },
		{ "0s", 0 },
		{ "0w0d0h0m0s0ms", 0 },
		{ "00s", 0 },
		{ "007d", 7 * TimeSpan.TicksPerDay },
		{ "1w1d1h1m1s1ms", (8 * TimeSpan.TicksPerDay) + TimeSpan.TicksPerHour + TimeSpan.TicksPerMinute + TimeSpan.TicksPerSecond + TimeSpan.TicksPerMillisecond },
		{ "1m1ms", TimeSpan.TicksPerMinute + TimeSpan.TicksPerMillisecond },
		{ "1m1s", TimeSpan.TicksPerMinute + TimeSpan.TicksPerSecond },
		{ "1ms", TimeSpan.TicksPerMillisecond },
		{ "999ms", 999 * TimeSpan.TicksPerMillisecond },
		{ "1000ms", TimeSpan.TicksPerSecond },
		{ "120m", 2 * TimeSpan.TicksPerHour },
		{ "922337203685477ms", 9_223_372_036_854_770_000 },
		{ "10675199d", 10_675_199 * TimeSpan.TicksPerDay },
		{ "10675199d2h48m5s477ms", 9_223_372_036_854_770_000 },
	};

	/// <summary>Texts that are not durations of the type, beyond the table of the specification.</summary>
	public static TheoryData<string> Invalid => new()
	{
		"",
		":",
		"::",
		"1::",
		"::00",
		"0::00:00",
		"0:00:0",
		"0:0:00",
		"00:00",
		"0:00:00:",
		"0:00:00.5",
		"0:00:00,5",
		" 0:00:00",
		"0:00:00 ",
		"-0:00:00",
		"+0:00:00",
		"0:-1:00",
		"0:00:\u0660\u0661",
		"\uFF10:00:00",
		"1.0:00:00",
		"0:00:5s",
		"1h:00:00",
		"1w 2d",
		" 1w",
		"1w ",
		"1W",
		"1D",
		"1M",
		"1S",
		"1MS",
		"1Ms",
		"1mS",
		"1us",
		"1ns",
		"1y",
		"1x",
		"1m s",
		"1m0",
		"m1",
		"1,5h",
		"+1h",
		"1\uFF11h",
		"1h1w",
		"1s1m",
		"1ms1s",
		"1m1m",
		"1s1s",
		"1ms1ms",
		"1w1w",
		"1h2h",
		"1d1w",
		"256204778:48:06",
		"256204779:00:00",
		"922337203685478ms",
		"10675200d",
		"10675199d2h48m5s478ms",
		"153722867280912931m",
		"9223372036854775808ms",
		"18446744073709551616s",
	};

	/// <summary>The textual form of version 3 with the canonical text and the time span it reads to.</summary>
	public static TheoryData<string, string, long> TextualDurations => new()
	{
		{ "1 week, 2 days, 3 hours, 5 minutes, 7 seconds", "9.03:05:07", new TimeSpan(9, 3, 5, 7).Ticks },
		{ "2 weeks, 3 days, 4 hours, 5 minutes, 6 seconds", "17.04:05:06", new TimeSpan(17, 4, 5, 6).Ticks },
		{ "161 days, 0 hour, 20 minutes", "161.00:20:00", new TimeSpan(161, 0, 20, 0).Ticks },
		{ "1 hour, 1 minute", "01:01:00", new TimeSpan(1, 1, 0).Ticks },
		{ "90 minutes", "01:30:00", new TimeSpan(1, 30, 0).Ticks },
		{ "007 days", "7.00:00:00", 7 * TimeSpan.TicksPerDay },
		{ "1 weeks", "7.00:00:00", 7 * TimeSpan.TicksPerDay },
		{ "0 seconds", "00:00:00", 0 },
		{ "1525028 weeks", "10675196.00:00:00", 10_675_196 * TimeSpan.TicksPerDay },
		{ "1525028 weeks, 3 days, 2 hours, 48 minutes, 5 seconds", "10675199.02:48:05", new TimeSpan(10_675_199, 2, 48, 5).Ticks },
		{ "2 week", "14.00:00:00", 14 * TimeSpan.TicksPerDay },
		{ "1 day", "1.00:00:00", TimeSpan.TicksPerDay },
		{ "2 hours", "02:00:00", 2 * TimeSpan.TicksPerHour },
		{ "1 hours", "01:00:00", TimeSpan.TicksPerHour },
		{ "1 minutes", "00:01:00", TimeSpan.TicksPerMinute },
		{ "1 second", "00:00:01", TimeSpan.TicksPerSecond },
		{ "5 seconds", "00:00:05", 5 * TimeSpan.TicksPerSecond },
		{ "1 week, 5 seconds", "7.00:00:05", (7 * TimeSpan.TicksPerDay) + (5 * TimeSpan.TicksPerSecond) },
	};

	/// <summary>Texts that no version reads as a duration, textual or other, beyond the textual rows of the specification.</summary>
	public static TheoryData<string> InvalidTextual => new()
	{
		"1525029 weeks",
		"1525028 weeks, 4 days",
		"1525028 weeks, 3 days, 2 hours, 48 minutes, 6 seconds",
		"99999999999999999999 seconds",
		"1 year, 2 weeks",
		"1 week(s), 2 day(s)",
		"10 hours 48 minutes",
		"1 week and 2 days",
		"1 week,2 days",
		"1 week,  2 days",
		"1 week , 2 days",
		"1 week, ",
		"2 days, 1 week",
		"1 day, 1 day",
		"1week",
		"1  week",
		"1 Week",
		"1 wk",
		"5 mins",
		"5 secs",
		"1.5 hours",
		"-1 day",
		"250 milliseconds",
		"1 week, 2d",
		"2 days, 03:04:05",
		" 1 day",
		"1 day ",
		"1 day,",
		"1 day, 2",
		", 1 day",
		"1 ",
		" day",
		"1 day; 2 hours",
		"1 minute, 1 hour",
		"1 second, 2 seconds",
		"1 week, 1 weeks",
		"1 day 2 hours",
		"1 days2 hours",
		"week",
		"1 week,\t2 days",
	};

	/// <summary>The textual form reads in version 3, and is refused by version 2 as before.</summary>
	/// <param name="text">The text.</param>
	/// <param name="canonical">The canonical text.</param>
	/// <param name="expected">The ticks.</param>
	[Theory]
	[MemberData(nameof(TextualDurations))]
	public void TryParse_TextualForm_IsReadByVersion3Only(string text, string canonical, long expected)
	{
		// Arrange
		Span<char> buffer = stackalloc char[DurationText.MAX_LENGTH];

		// Act
		bool older = DurationText.TryParse(text, 2, out long olderTicks);
		bool newer = DurationText.TryParse(text, 3, out long ticks);

		// Assert
		Assert.False(older);
		Assert.Equal(0, olderTicks);
		Assert.True(newer);
		Assert.Equal(expected, ticks);
		Assert.Equal(canonical, new string(buffer[..DurationText.Format(ticks, buffer)]));
	}

	/// <summary>A textual text outside the rules is refused by both versions and the ticks are zero.</summary>
	/// <param name="text">The text.</param>
	[Theory]
	[MemberData(nameof(InvalidTextual))]
	public void TryParse_InvalidTextualText_IsRefusedByBothVersions(string text)
	{
		// Arrange & Act
		bool older = DurationText.TryParse(text, 2, out long olderTicks);
		bool newer = DurationText.TryParse(text, 3, out long ticks);

		// Assert
		Assert.False(older);
		Assert.False(newer);
		Assert.Equal(0, olderTicks);
		Assert.Equal(0, ticks);
	}

	/// <summary>Every clock and unit text of version 2 reads to the same ticks in version 3.</summary>
	/// <param name="text">The text.</param>
	/// <param name="expected">The ticks.</param>
	[Theory]
	[MemberData(nameof(Durations))]
	public void TryParse_ValidTextUnderVersion3_ReturnsTheSameTicks(string text, long expected)
	{
		// Arrange & Act & Assert
		Assert.True(DurationText.TryParse(text, 3, out long ticks));
		Assert.Equal(expected, ticks);
	}

	/// <summary>No invalid clock or unit text of version 2 becomes valid in version 3.</summary>
	/// <param name="text">The text.</param>
	[Theory]
	[MemberData(nameof(Invalid))]
	public void TryParse_InvalidTextUnderVersion3_IsRefused(string text)
	{
		// Arrange & Act & Assert
		Assert.False(DurationText.TryParse(text, 3, out long ticks));
		Assert.Equal(0, ticks);
	}

	/// <summary>A text reads to its number of ticks.</summary>
	/// <param name="text">The text.</param>
	/// <param name="expected">The ticks.</param>
	[Theory]
	[MemberData(nameof(Durations))]
	public void TryParse_ValidText_ReturnsTheTicks(string text, long expected)
	{
		// Arrange & Act
		bool parsed = DurationText.TryParse(text, 2, out long ticks);

		// Assert
		Assert.True(parsed);
		Assert.Equal(expected, ticks);
	}

	/// <summary>A text outside the two forms, or beyond the largest time span, is refused and the ticks are zero.</summary>
	/// <param name="text">The text.</param>
	[Theory]
	[MemberData(nameof(Invalid))]
	public void TryParse_InvalidText_ReturnsFalseAndZero(string text)
	{
		// Arrange & Act
		bool parsed = DurationText.TryParse(text, 2, out long ticks);

		// Assert
		Assert.False(parsed);
		Assert.Equal(0, ticks);
	}

	/// <summary>The canonical text is the invariant standard <c>c</c> form, also for the largest span and for a fraction.</summary>
	/// <param name="ticks">The ticks.</param>
	/// <param name="expected">The canonical text.</param>
	[Theory]
	[InlineData(0L, "00:00:00")]
	[InlineData(1L, "00:00:00.0000001")]
	[InlineData(9_000_000_000L, "00:15:00")]
	[InlineData(864_000_000_000L, "1.00:00:00")]
	[InlineData(long.MaxValue, "10675199.02:48:05.4775807")]
	public void Format_Ticks_WritesTheInvariantStandardForm(long ticks, string expected)
	{
		// Arrange
		Span<char> buffer = stackalloc char[DurationText.MAX_LENGTH];

		// Act
		int length = DurationText.Format(ticks, buffer);

		// Assert
		Assert.Equal(expected, new string(buffer[..length]));
		Assert.Equal(TimeSpan.FromTicks(ticks).ToString("c", CultureInfo.InvariantCulture), expected);
	}

	/// <summary>Whatever the culture of the thread, the same text gives the same ticks and the same canonical text.</summary>
	[Fact]
	public void TryParse_UnderAnotherCulture_GivesTheSameResult()
	{
		// Arrange
		CultureInfo before = CultureInfo.CurrentCulture;
		Span<char> buffer = stackalloc char[DurationText.MAX_LENGTH];
		try
		{
			CultureInfo.CurrentCulture = CultureOrInvariant("ar-SA");

			// Act
			bool parsed = DurationText.TryParse("1m30s500ms", 2, out long ticks);
			string canonical = new(buffer[..DurationText.Format(ticks, buffer)]);

			// Assert
			Assert.True(parsed);
			Assert.Equal("00:01:30.5000000", canonical);
		}
		finally
		{
			CultureInfo.CurrentCulture = before;
		}
	}
}
