// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Typing;

/// <summary>
/// Reads the byte count texts of the <c>bytes</c> type.
/// </summary>
/// <remarks>
/// <para>
/// A text is one or more ASCII digits, optionally followed by one unit, which may be separated from the digits by one space: <c>B</c>,
/// <c>K</c>, <c>KB</c>, <c>KiB</c>, <c>M</c>, <c>MB</c>, <c>MiB</c>, <c>G</c>, <c>GB</c>, <c>GiB</c>, <c>T</c>, <c>TB</c> or <c>TiB</c>,
/// written in exactly this case. Every unit other than <c>B</c> multiplies by a power of 1024, and the product must fit an unsigned
/// 64-bit integer. There is no sign. Format version 3 also accepts a point and one to three digits after the digits, only before a
/// multiplying unit (<c>1.5G</c>); the fraction of the unit is rounded down to whole bytes. Older versions accept no fraction. The
/// canonical text is the decimal count of bytes, written by <see cref="IntegerText"/>.
/// </para>
/// </remarks>
internal static class ByteCountText
{
	/// <summary>
	/// The most digits of the fraction of a byte count.
	/// </summary>
	private const int MAX_FRACTION_DIGITS = 3;

	/// <summary>
	/// Reads a byte count.
	/// </summary>
	/// <param name="text">The text to read, in full.</param>
	/// <param name="formatVersion">The format version of the template; from version 3 a fraction is accepted before a multiplying unit.</param>
	/// <param name="value">Receives the number of bytes, or zero when the text is not valid.</param>
	/// <returns><see langword="true"/> when the text is valid and the count fits an unsigned 64-bit integer.</returns>
	internal static bool TryParse(ReadOnlySpan<char> text, int formatVersion, out ulong value)
	{
		value = 0;
		int digits = 0;
		while (digits < text.Length && (uint)(text[digits] - '0') <= 9)
		{
			digits++;
		}

		if (!IntegerText.TryParseDigits(text[..digits], out ulong count))
		{
			return false;
		}

		ulong fraction = 0;
		int places = 0;
		int end = digits;
		if (formatVersion >= 3 && end < text.Length && text[end] == '.')
		{
			end++;
			while (end < text.Length && (uint)(text[end] - '0') <= 9)
			{
				end++;
			}

			places = end - digits - 1;
			if (places is 0 or > MAX_FRACTION_DIGITS || !IntegerText.TryParseDigits(text[(digits + 1)..end], out fraction))
			{
				return false;
			}
		}

		ReadOnlySpan<char> unit = text[end..];
		if (!unit.IsEmpty && unit[0] == ' ')
		{
			unit = unit[1..];
			if (unit.IsEmpty)
			{
				return false;
			}
		}

		int shift = 0;
		if (!unit.IsEmpty && (!TryGetShift(unit, out shift) || count > (ulong.MaxValue >> shift)))
		{
			return false;
		}

		// A fraction needs a unit that multiplies: without one, or with B, there are no bytes to take a part of.
		if (places > 0 && shift == 0)
		{
			return false;
		}

		count <<= shift;
		if (places > 0)
		{
			// The fraction is below one unit, 2^shift bytes, which the room left by the check above holds.
			count += (fraction << shift) / (places switch { 1 => 10UL, 2 => 100UL, _ => 1000UL });
		}

		value = count;
		return true;
	}

	/// <summary>
	/// Gets the power of two that a unit multiplies by.
	/// </summary>
	/// <param name="unit">The unit, in exactly the case of the type.</param>
	/// <param name="shift">Receives 0 for <c>B</c>, 10 for the kilo units, 20, 30 and 40 for the others.</param>
	/// <returns><see langword="true"/> when the text is one of the thirteen units.</returns>
	private static bool TryGetShift(ReadOnlySpan<char> unit, out int shift)
	{
		switch (unit)
		{
			case "B":
				shift = 0;
				return true;
			case "K" or "KB" or "KiB":
				shift = 10;
				return true;
			case "M" or "MB" or "MiB":
				shift = 20;
				return true;
			case "G" or "GB" or "GiB":
				shift = 30;
				return true;
			case "T" or "TB" or "TiB":
				shift = 40;
				return true;
			default:
				shift = 0;
				return false;
		}
	}
}
