// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Typing;

/// <summary>
/// Reads and writes the time span texts of the <c>duration</c> type.
/// </summary>
/// <remarks>
/// <para>
/// Two forms are accepted. The clock form <c>H:MM:SS</c> has hours of one or more digits and minutes and seconds of two digits from
/// 00 to 59. The unit form is one or more <c>&lt;digits&gt;&lt;unit&gt;</c> pairs with the units <c>w</c>, <c>d</c>, <c>h</c>,
/// <c>m</c>, <c>s</c> and <c>ms</c> in lower case only, each at most once and in that order, without spaces (<c>1w2d</c>,
/// <c>5m30s</c>, <c>250ms</c>). Format version 3 also accepts the textual form: parts of digits, one space and a unit word, separated
/// by a comma and one space (<c>1 week, 2 days, 5 seconds</c>), the words <c>week</c>, <c>day</c>, <c>hour</c>, <c>minute</c> and
/// <c>second</c> in lower case, singular or plural whatever the number, each at most once and in that order. There is no sign, and
/// the total must fit a .NET time span. The value is a count of ticks of 100
/// nanoseconds; the canonical text is the invariant standard <c>c</c> form of a time span, <c>[d.]hh:mm:ss[.fffffff]</c>.
/// </para>
/// </remarks>
internal static class DurationText
{
	/// <summary>
	/// The longest canonical text: <c>10675199.02:48:05.4775807</c>.
	/// </summary>
	internal const int MAX_LENGTH = 25;

	/// <summary>
	/// The length of the part of the clock form that follows the hours: a colon, two digits, a colon and two digits.
	/// </summary>
	private const int CLOCK_TAIL_LENGTH = 6;

	/// <summary>
	/// The highest value of a minute or a second of the clock form.
	/// </summary>
	private const int MAX_CLOCK_PART = 59;

	/// <summary>
	/// Reads a duration.
	/// </summary>
	/// <param name="text">The text to read, in full.</param>
	/// <param name="formatVersion">The format version of the template; from version 3 the textual form is accepted too.</param>
	/// <param name="ticks">Receives the number of ticks, or zero when the text is not valid.</param>
	/// <returns><see langword="true"/> when the text is one of the forms of the version and the total fits a time span.</returns>
	internal static bool TryParse(ReadOnlySpan<char> text, int formatVersion, out long ticks)
	{
		ticks = 0;
		if (text.IsEmpty)
		{
			return false;
		}

		int colon = text.IndexOf(':');
		ulong total;
		if (formatVersion >= 3 && text.Contains(' '))
		{
			if (!TryParseWords(text, out total))
			{
				return false;
			}
		}
		else if (colon >= 0)
		{
			if (!TryParseClock(text, colon, out total))
			{
				return false;
			}
		}
		else if (!TryParseUnits(text, out total))
		{
			return false;
		}

		ticks = (long)total;
		return true;
	}

	/// <summary>
	/// Writes the canonical text of a duration.
	/// </summary>
	/// <param name="ticks">The number of ticks; not negative.</param>
	/// <param name="destination">The buffer; at least <see cref="MAX_LENGTH"/> characters.</param>
	/// <returns>The number of characters written.</returns>
	internal static int Format(long ticks, Span<char> destination)
	{
		_ = TimeSpan.FromTicks(ticks).TryFormat(destination, out int written, "c", CultureInfo.InvariantCulture);
		return written;
	}

	/// <summary>
	/// Reads the clock form <c>H:MM:SS</c>.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="colon">The position of the first colon.</param>
	/// <param name="total">Receives the number of ticks.</param>
	/// <returns><see langword="true"/> when the text is the clock form and fits a time span.</returns>
	private static bool TryParseClock(ReadOnlySpan<char> text, int colon, out ulong total)
	{
		total = 0;
		if (text.Length != colon + CLOCK_TAIL_LENGTH
			|| text[colon + 3] != ':'
			|| !IntegerText.TryParseDigits(text[..colon], out ulong hours)
			|| !TryParseClockPart(text.Slice(colon + 1, 2), out ulong minutes)
			|| !TryParseClockPart(text.Slice(colon + 4, 2), out ulong seconds))
		{
			return false;
		}

		return TryAdd(0, hours, TimeSpan.TicksPerHour, out total)
			&& TryAdd(total, minutes, TimeSpan.TicksPerMinute, out total)
			&& TryAdd(total, seconds, TimeSpan.TicksPerSecond, out total);
	}

	/// <summary>
	/// Reads two digits from 00 to 59.
	/// </summary>
	/// <param name="text">The two characters.</param>
	/// <param name="value">Receives the value.</param>
	/// <returns><see langword="true"/> when both characters are digits and the value is not above 59.</returns>
	private static bool TryParseClockPart(ReadOnlySpan<char> text, out ulong value) =>
		IntegerText.TryParseDigits(text, out value) && value <= MAX_CLOCK_PART;

	/// <summary>
	/// Reads the unit form: pairs of digits and a unit, in the order week, day, hour, minute, second, millisecond.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="total">Receives the number of ticks.</param>
	/// <returns><see langword="true"/> when the text is the unit form and fits a time span.</returns>
	private static bool TryParseUnits(ReadOnlySpan<char> text, out ulong total)
	{
		total = 0;
		int position = 0;
		int previousRank = -1;
		while (position < text.Length)
		{
			int start = position;
			while (position < text.Length && (uint)(text[position] - '0') <= 9)
			{
				position++;
			}

			if (position == start || position == text.Length || !IntegerText.TryParseDigits(text[start..position], out ulong amount))
			{
				return false;
			}

			int rank;
			long unitTicks;
			switch (text[position])
			{
				case 'w':
					rank = 0;
					unitTicks = 7 * TimeSpan.TicksPerDay;
					break;
				case 'd':
					rank = 1;
					unitTicks = TimeSpan.TicksPerDay;
					break;
				case 'h':
					rank = 2;
					unitTicks = TimeSpan.TicksPerHour;
					break;
				case 'm' when position + 1 < text.Length && text[position + 1] == 's':
					rank = 5;
					unitTicks = TimeSpan.TicksPerMillisecond;
					position++;
					break;
				case 'm':
					rank = 3;
					unitTicks = TimeSpan.TicksPerMinute;
					break;
				case 's':
					rank = 4;
					unitTicks = TimeSpan.TicksPerSecond;
					break;
				default:
					return false;
			}

			position++;
			if (rank <= previousRank || !TryAdd(total, amount, unitTicks, out total))
			{
				return false;
			}

			previousRank = rank;
		}

		return true;
	}

	/// <summary>
	/// Reads the textual form: parts of digits, a space and a unit word, separated by a comma and a space, in the order week, day,
	/// hour, minute, second.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="total">Receives the number of ticks.</param>
	/// <returns><see langword="true"/> when the text is the textual form and fits a time span.</returns>
	private static bool TryParseWords(ReadOnlySpan<char> text, out ulong total)
	{
		total = 0;
		int position = 0;
		int previousRank = -1;
		while (true)
		{
			int start = position;
			while (position < text.Length && (uint)(text[position] - '0') <= 9)
			{
				position++;
			}

			if (position == text.Length || text[position] != ' ' || !IntegerText.TryParseDigits(text[start..position], out ulong amount))
			{
				return false;
			}

			int wordStart = ++position;
			while (position < text.Length && char.IsAsciiLetterLower(text[position]))
			{
				position++;
			}

			if (!TryGetUnit(text[wordStart..position], out int rank, out long unitTicks) || rank <= previousRank || !TryAdd(total, amount, unitTicks, out total))
			{
				return false;
			}

			if (position == text.Length)
			{
				return true;
			}

			if (position + 1 >= text.Length || text[position] != ',' || text[position + 1] != ' ')
			{
				return false;
			}

			previousRank = rank;
			position += 2;
		}
	}

	/// <summary>
	/// Gets the rank and the length of a unit word of the textual form.
	/// </summary>
	/// <param name="word">The word, in exactly the case of the form.</param>
	/// <param name="rank">Receives the position of the unit in the order of the form.</param>
	/// <param name="ticks">Receives the ticks of one unit.</param>
	/// <returns><see langword="true"/> when the word is a unit word, singular or plural.</returns>
	private static bool TryGetUnit(ReadOnlySpan<char> word, out int rank, out long ticks)
	{
		switch (word)
		{
			case "week" or "weeks":
				(rank, ticks) = (0, 7 * TimeSpan.TicksPerDay);
				return true;
			case "day" or "days":
				(rank, ticks) = (1, TimeSpan.TicksPerDay);
				return true;
			case "hour" or "hours":
				(rank, ticks) = (2, TimeSpan.TicksPerHour);
				return true;
			case "minute" or "minutes":
				(rank, ticks) = (3, TimeSpan.TicksPerMinute);
				return true;
			case "second" or "seconds":
				(rank, ticks) = (4, TimeSpan.TicksPerSecond);
				return true;
			default:
				(rank, ticks) = (0, 0);
				return false;
		}
	}

	/// <summary>
	/// Adds <c>amount</c> units of <c>unitTicks</c> ticks to a total, if the result still fits a time span.
	/// </summary>
	/// <param name="total">The total so far.</param>
	/// <param name="amount">The number of units.</param>
	/// <param name="unitTicks">The ticks of one unit.</param>
	/// <param name="result">Receives the new total.</param>
	/// <returns><see langword="false"/> when the new total would exceed the greatest time span.</returns>
	private static bool TryAdd(ulong total, ulong amount, long unitTicks, out ulong result)
	{
		result = total;
		ulong overflow = Math.BigMul(amount, (ulong)unitTicks, out ulong product);
		if (overflow != 0 || product > (ulong)long.MaxValue - total)
		{
			return false;
		}

		result = total + product;
		return true;
	}
}
