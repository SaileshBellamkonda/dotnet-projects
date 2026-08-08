// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Typing;

/// <summary>
/// Reads and writes the number texts of the <c>decimal</c> type.
/// </summary>
/// <remarks>
/// <para>
/// A text is an optional <c>+</c> or <c>-</c>, one or more ASCII digits and, optionally, a point with one or more digits. There is no
/// exponent, group separator, decimal comma, percent sign or point without a digit on each side. The number is never rounded: after
/// the leading zeros of the integer part and the trailing zeros of the fraction are dropped, at most 28 digits of fraction remain and
/// the digits read as one integer are at most 2<sup>96</sup> - 1, the largest coefficient of a <see cref="decimal"/>.
/// </para>
/// <para>
/// The value has the smallest scale that holds it, and zero is never negative. The canonical text is that number written with the
/// invariant culture: no <c>+</c>, no leading zero but the one before the point, no trailing zero in the fraction and no bare point.
/// The parser is written by hand, so what it accepts does not depend on the rules of a general number parser.
/// </para>
/// </remarks>
internal static class DecimalText
{
	/// <summary>
	/// The longest canonical text: a sign, 29 digits and a point.
	/// </summary>
	internal const int MAX_LENGTH = 31;

	/// <summary>
	/// The largest number of digits after the point that a <see cref="decimal"/> holds.
	/// </summary>
	private const int MAX_SCALE = 28;

	/// <summary>
	/// The largest coefficient of a <see cref="decimal"/>, 2<sup>96</sup> - 1.
	/// </summary>
	private static readonly UInt128 _maxCoefficient = (UInt128.One << 96) - 1;

	/// <summary>
	/// Reads a number.
	/// </summary>
	/// <param name="text">The text to read, in full.</param>
	/// <param name="value">Receives the number with its smallest scale, or zero when the text is not valid.</param>
	/// <returns><see langword="true"/> when the text is a number that a <see cref="decimal"/> holds exactly.</returns>
	internal static bool TryParse(ReadOnlySpan<char> text, out decimal value)
	{
		value = 0;
		bool negative = false;
		int position = 0;
		if (!text.IsEmpty && text[0] is '+' or '-')
		{
			negative = text[0] == '-';
			position = 1;
		}

		int integerStart = position;
		position = SkipDigits(text, position);
		if (position == integerStart)
		{
			return false;
		}

		ReadOnlySpan<char> integer = text[integerStart..position];
		ReadOnlySpan<char> fraction = default;
		if (position < text.Length)
		{
			if (text[position] != '.')
			{
				return false;
			}

			int fractionStart = position + 1;
			position = SkipDigits(text, fractionStart);
			if (position == fractionStart || position != text.Length)
			{
				return false;
			}

			fraction = text[fractionStart..position].TrimEnd('0');
		}

		UInt128 coefficient = 0;
		if (fraction.Length > MAX_SCALE || !TryAppend(integer, ref coefficient) || !TryAppend(fraction, ref coefficient))
		{
			return false;
		}

		ulong low = unchecked((ulong)coefficient);
		value = new decimal(
			unchecked((int)low),
			unchecked((int)(low >> 32)),
			unchecked((int)(ulong)(coefficient >> 64)),
			negative && coefficient != 0,
			(byte)fraction.Length);
		return true;
	}

	/// <summary>
	/// Writes the canonical text of a number that <see cref="TryParse"/> gave.
	/// </summary>
	/// <param name="value">The number, with its smallest scale.</param>
	/// <param name="destination">The buffer; at least <see cref="MAX_LENGTH"/> characters.</param>
	/// <returns>The number of characters written.</returns>
	internal static int Format(decimal value, Span<char> destination)
	{
		_ = value.TryFormat(destination, out int written, default, CultureInfo.InvariantCulture);
		return written;
	}

	private static int SkipDigits(ReadOnlySpan<char> text, int position)
	{
		while (position < text.Length && (uint)(text[position] - '0') <= 9)
		{
			position++;
		}

		return position;
	}

	// Adds the digits at the end of the coefficient; false when it no longer fits a decimal. The coefficient never exceeds the limit
	// before the next digit is added, so the product cannot overflow.
	private static bool TryAppend(ReadOnlySpan<char> digits, ref UInt128 coefficient)
	{
		foreach (char digit in digits)
		{
			coefficient = (coefficient * 10) + (uint)(digit - '0');
			if (coefficient > _maxCoefficient)
			{
				return false;
			}
		}

		return true;
	}
}
