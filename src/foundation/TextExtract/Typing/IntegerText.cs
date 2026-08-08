// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Typing;

/// <summary>
/// Reads and writes the decimal integer texts of the <c>int</c> and <c>uint</c> types (and the digits of the other types).
/// </summary>
/// <remarks>
/// <para>
/// A text is accepted only when it is made of ASCII digits, with an optional <c>+</c> or <c>-</c> in front for the signed
/// type, and the value fits the 64-bit type. The text is never trimmed and no culture is consulted: the digits are read one
/// by one, so no other shape that a general number parser accepts (white space, a separator, an exponent, a trailing null
/// character) can get in.
/// </para>
/// </remarks>
internal static class IntegerText
{
	/// <summary>
	/// The magnitude of the smallest signed 64-bit integer.
	/// </summary>
	private const ulong MIN_INT64_MAGNITUDE = 9_223_372_036_854_775_808UL;

	/// <summary>
	/// Reads a signed integer: an optional sign, then one or more ASCII digits, leading zeros allowed.
	/// </summary>
	/// <param name="text">The text to read, in full.</param>
	/// <param name="value">Receives the value, or zero when the text is not valid.</param>
	/// <returns><see langword="true"/> when the text is valid and fits a signed 64-bit integer.</returns>
	internal static bool TryParseInt64(ReadOnlySpan<char> text, out long value)
	{
		value = 0;
		bool negative = false;
		ReadOnlySpan<char> digits = text;
		if (!digits.IsEmpty && digits[0] is '+' or '-')
		{
			negative = digits[0] == '-';
			digits = digits[1..];
		}

		if (!TryParseDigits(digits, out ulong magnitude))
		{
			return false;
		}

		if (negative)
		{
			if (magnitude > MIN_INT64_MAGNITUDE)
			{
				return false;
			}

			value = unchecked((long)(0UL - magnitude));
			return true;
		}

		if (magnitude > long.MaxValue)
		{
			return false;
		}

		value = (long)magnitude;
		return true;
	}

	/// <summary>
	/// Reads an unsigned integer: one or more ASCII digits, leading zeros allowed, no sign.
	/// </summary>
	/// <param name="text">The text to read, in full.</param>
	/// <param name="value">Receives the value, or zero when the text is not valid.</param>
	/// <returns><see langword="true"/> when the text is valid and fits an unsigned 64-bit integer.</returns>
	internal static bool TryParseUInt64(ReadOnlySpan<char> text, out ulong value) => TryParseDigits(text, out value);

	/// <summary>
	/// Reads one or more ASCII digits as an unsigned integer.
	/// </summary>
	/// <param name="digits">The digits; nothing else is allowed.</param>
	/// <param name="value">Receives the value, or zero when the text is not valid.</param>
	/// <returns><see langword="true"/> when the text is not empty, holds digits only, and the value fits an unsigned 64-bit integer.</returns>
	internal static bool TryParseDigits(ReadOnlySpan<char> digits, out ulong value)
	{
		value = 0;
		if (digits.IsEmpty)
		{
			return false;
		}

		ulong result = 0;
		foreach (char c in digits)
		{
			uint digit = (uint)(c - '0');
			if (digit > 9 || result > (ulong.MaxValue - digit) / 10)
			{
				return false;
			}

			result = (result * 10) + digit;
		}

		value = result;
		return true;
	}

	/// <summary>
	/// Writes a signed integer in decimal, with a minus sign only for a negative value.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <param name="destination">The buffer; at least 20 characters.</param>
	/// <returns>The number of characters written.</returns>
	internal static int Format(long value, Span<char> destination)
	{
		_ = value.TryFormat(destination, out int written, default, CultureInfo.InvariantCulture);
		return written;
	}

	/// <summary>
	/// Writes an unsigned integer in decimal.
	/// </summary>
	/// <param name="value">The value.</param>
	/// <param name="destination">The buffer; at least 20 characters.</param>
	/// <returns>The number of characters written.</returns>
	internal static int Format(ulong value, Span<char> destination)
	{
		_ = value.TryFormat(destination, out int written, default, CultureInfo.InvariantCulture);
		return written;
	}
}
