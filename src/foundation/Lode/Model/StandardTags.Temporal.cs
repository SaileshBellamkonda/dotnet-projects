// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <content>
/// Durations, dates, times and timestamps.
/// </content>
internal static partial class StandardTags
{
	/// <summary>
	/// The largest number of fraction digits, without trailing zeros, with which a part of a unit can be a whole number
	/// of ticks: a day is 2^14 * 3^3 * 5^9 ticks, so no longer fraction divides it.
	/// </summary>
	private const int DURATION_FRACTION_LIMIT = 14;

	/// <summary>Parses the text of a duration literal.</summary>
	/// <param name="text">The text, such as <c>1h30min</c>.</param>
	/// <param name="value">The duration.</param>
	/// <returns>The outcome; a form error wins over one of the value.</returns>
	internal static LiteralStatus ParseDuration(ReadOnlySpan<char> text, out TimeSpan value)
	{
		value = default;
		bool negative = text.StartsWith('-');
		ReadOnlySpan<char> rest = negative ? text[1..] : text;
		if (rest.IsEmpty)
		{
			return LiteralStatus.Malformed;
		}

		// The largest magnitude is that of the smallest tick count.
		UInt128 limit = (UInt128)long.MaxValue + 1;
		UInt128 total = 0;
		LiteralStatus status = LiteralStatus.Valid;
		int previousRank = -1;
		while (!rest.IsEmpty)
		{
			if (!TryReadNumber(ref rest, limit, out UInt128 whole, out ReadOnlySpan<char> fraction)
				|| !TryReadUnit(ref rest, out long ticks, out int rank)
				|| rank <= previousRank)
			{
				return LiteralStatus.Malformed;
			}

			previousRank = rank;
			if (!TryScaleFraction(fraction, ticks, out UInt128 part))
			{
				status = LiteralStatus.NotWholeTicks;
			}

			// A whole part stops growing above 2^63, so it is below 2^67; a unit is below 2^40 ticks and there are five terms
			// at most, so the sum stays below 2^110.
			total += (whole * (ulong)ticks) + part;
		}

		if (status == LiteralStatus.Valid && total > (negative ? limit : limit - 1))
		{
			status = LiteralStatus.OutOfRange;
		}

		if (status == LiteralStatus.Valid)
		{
			value = TimeSpan.FromTicks(negative ? (long)-(Int128)total : (long)total);
		}

		return status;
	}

	/// <summary>Parses <c>yyyy-MM-dd</c> with a year from 0001 to 9999.</summary>
	/// <param name="text">The text.</param>
	/// <param name="value">The date.</param>
	/// <returns>The outcome.</returns>
	internal static LiteralStatus ParseDate(ReadOnlySpan<char> text, out DateOnly value)
	{
		value = default;
		if (text.Length != 10 || text[4] != '-' || text[7] != '-'
			|| !TryReadField(text[..4], out int year) || !TryReadField(text[5..7], out int month) || !TryReadField(text[8..], out int day))
		{
			return LiteralStatus.Malformed;
		}

		if (year < 1 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month))
		{
			return LiteralStatus.Nonexistent;
		}

		value = new DateOnly(year, month, day);
		return LiteralStatus.Valid;
	}

	/// <summary>Parses <c>HH:mm:ss</c> with an optional fraction of at most 7 digits.</summary>
	/// <param name="text">The text.</param>
	/// <param name="value">The time.</param>
	/// <returns>The outcome; a second of 60 does not exist.</returns>
	internal static LiteralStatus ParseTime(ReadOnlySpan<char> text, out TimeOnly value)
	{
		value = default;
		if (text.Length is < 8 or > 16 || text[2] != ':' || text[5] != ':'
			|| !TryReadField(text[..2], out int hour) || !TryReadField(text[3..5], out int minute) || !TryReadField(text[6..8], out int second))
		{
			return LiteralStatus.Malformed;
		}

		int fraction = 0;
		if (text.Length > 8 && (text[8] != '.' || text.Length == 9 || !TryReadField(text[9..], out fraction)))
		{
			return LiteralStatus.Malformed;
		}

		if (hour > 23 || minute > 59 || second > 59)
		{
			return LiteralStatus.Nonexistent;
		}

		for (int length = text.Length; length is > 8 and < 16; length++)
		{
			fraction *= 10;
		}

		value = new TimeOnly(new TimeSpan(hour, minute, second).Ticks + fraction);
		return LiteralStatus.Valid;
	}

	/// <summary>Parses a date, <c>T</c>, a time and <c>Z</c> or an offset from <c>-14:00</c> to <c>+14:00</c>.</summary>
	/// <param name="text">The text.</param>
	/// <param name="value">The timestamp.</param>
	/// <returns>
	/// The outcome. A timestamp whose instant lies before year 1 or after year 9999 cannot be held and counts as not
	/// existing.
	/// </returns>
	internal static LiteralStatus ParseTimestamp(ReadOnlySpan<char> text, out DateTimeOffset value)
	{
		value = default;
		if (text.Length is < 20 or > 33 || text[10] != 'T')
		{
			return LiteralStatus.Malformed;
		}

		int offsetLength = text[^1] == 'Z' ? 1 : 6;
		if (!TryReadOffset(text[^offsetLength..], out TimeSpan offset))
		{
			return LiteralStatus.Malformed;
		}

		LiteralStatus date = ParseDate(text[..10], out DateOnly day);
		LiteralStatus time = ParseTime(text[11..^offsetLength], out TimeOnly clock);
		if (date == LiteralStatus.Malformed || time == LiteralStatus.Malformed)
		{
			return LiteralStatus.Malformed;
		}

		if (date != LiteralStatus.Valid || time != LiteralStatus.Valid)
		{
			return LiteralStatus.Nonexistent;
		}

		long local = day.ToDateTime(clock).Ticks;
		long instant = local - offset.Ticks;
		if (instant < 0 || instant > DateTime.MaxValue.Ticks)
		{
			return LiteralStatus.Nonexistent;
		}

		value = new DateTimeOffset(local, offset);
		return LiteralStatus.Valid;
	}

	private static bool TryReadOffset(ReadOnlySpan<char> text, out TimeSpan value)
	{
		value = default;
		if (text is "Z")
		{
			return true;
		}

		if (text[0] is not ('+' or '-') || text[3] != ':' || !TryReadField(text[1..3], out int hours) || !TryReadField(text[4..], out int minutes))
		{
			return false;
		}

		int total = (hours * 60) + minutes;
		if (minutes > 59 || total > 14 * 60)
		{
			return false;
		}

		value = TimeSpan.FromMinutes(text[0] == '-' ? -total : total);
		return true;
	}

	// Nine digits fit an int; a longer field is refused.
	private static bool TryReadField(ReadOnlySpan<char> digits, out int value)
	{
		value = 0;
		if (digits.Length > 9)
		{
			return false;
		}

		foreach (char digit in digits)
		{
			if (!char.IsAsciiDigit(digit))
			{
				return false;
			}

			value = (value * 10) + (digit - '0');
		}

		return true;
	}

	// The number of a duration follows the rule of number literals: no leading zero, and _ between two digits. The whole
	// part stops growing above the limit, which the caller then finds exceeded.
	private static bool TryReadNumber(ref ReadOnlySpan<char> rest, UInt128 limit, out UInt128 whole, out ReadOnlySpan<char> fraction)
	{
		whole = 0;
		fraction = default;
		int index = SkipDigits(rest, 0);
		if (index == 0 || (rest[0] == '0' && index > 1))
		{
			return false;
		}

		foreach (char digit in rest[..index])
		{
			if (digit != '_' && whole <= limit)
			{
				whole = (whole * 10) + (uint)(digit - '0');
			}
		}

		if (index < rest.Length && rest[index] == '.')
		{
			int start = index + 1;
			index = SkipDigits(rest, start);
			if (index == start)
			{
				return false;
			}

			fraction = rest[start..index];
		}

		rest = rest[index..];
		return true;
	}

	// Returns the end of the digits that start at the index, with single underscores between them.
	private static int SkipDigits(ReadOnlySpan<char> text, int start)
	{
		int index = start;
		while (index < text.Length
			&& (char.IsAsciiDigit(text[index])
				|| (text[index] == '_' && index > start && index + 1 < text.Length && char.IsAsciiDigit(text[index - 1]) && char.IsAsciiDigit(text[index + 1]))))
		{
			index++;
		}

		return index;
	}

	private static bool TryReadUnit(ref ReadOnlySpan<char> rest, out long ticks, out int rank)
	{
		(string unit, ticks, rank) = rest switch
		{
			['m', 'i', 'n', ..] => ("min", TimeSpan.TicksPerMinute, 2),
			['m', 's', ..] => ("ms", TimeSpan.TicksPerMillisecond, 4),
			['d', ..] => ("d", TimeSpan.TicksPerDay, 0),
			['h', ..] => ("h", TimeSpan.TicksPerHour, 1),
			['s', ..] => ("s", TimeSpan.TicksPerSecond, 3),
			_ => (string.Empty, 0L, -1),
		};
		rest = rest[unit.Length..];
		return unit.Length > 0;
	}

	private static bool TryScaleFraction(ReadOnlySpan<char> fraction, long unitTicks, out UInt128 ticks)
	{
		ticks = 0;
		ReadOnlySpan<char> digits = fraction.TrimEnd("0_");
		if (digits.Length - digits.Count('_') > DURATION_FRACTION_LIMIT)
		{
			return false;
		}

		UInt128 numerator = 0;
		UInt128 denominator = 1;
		foreach (char digit in digits)
		{
			if (digit != '_')
			{
				numerator = (numerator * 10) + (uint)(digit - '0');
				denominator *= 10;
			}
		}

		numerator *= (ulong)unitTicks;
		ticks = numerator / denominator;
		return numerator % denominator == 0;
	}
}
