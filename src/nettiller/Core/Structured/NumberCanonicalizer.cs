// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;

namespace GoldBull.NetTiller.Core.Structured;

/// <summary>
/// The value of a JSON number, independent of how it was written: a sign, the significant digits without leading or trailing zeros, and a power of ten. Zero has no digits.
/// </summary>
/// <param name="IsNegative">Whether the number is below zero.</param>
/// <param name="Digits">The significant digits; the empty text for zero.</param>
/// <param name="Exponent">The power of ten: the value is the digits, read as an integer, times ten to this power.</param>
internal readonly record struct NumberKey(bool IsNegative, string Digits, BigInteger Exponent);

/// <summary>
/// Compares and writes JSON numbers by value. Nothing goes through a floating-point type, so integers beyond 2^53 and long decimals keep every digit, and an exponent is never expanded into zeros.
/// </summary>
internal static class NumberCanonicalizer
{
	private const int MAX_EXPONENT_DIGITS = 64;

	private const int PLAIN_INTEGER_EXPONENT = 20;

	private const int PLAIN_DECIMAL_EXPONENT = -6;

	private const int LONG_DIGITS = 18;

	/// <summary>Determines whether two number literals have the same value.</summary>
	/// <param name="left">The first JSON number literal.</param>
	/// <param name="right">The second JSON number literal.</param>
	/// <returns><see langword="true"/> when the values are equal.</returns>
	/// <exception cref="ArgumentException">A literal is not a JSON number, or its exponent has more than 64 digits.</exception>
	public static bool AreEqual(string left, string right) =>
		string.Equals(left, right, StringComparison.Ordinal) || Normalize(left) == Normalize(right);

	/// <summary>Reads the value of a JSON number literal.</summary>
	/// <param name="literal">The literal.</param>
	/// <returns>The value.</returns>
	/// <exception cref="ArgumentException">The literal is not a JSON number, or its exponent has more than 64 digits.</exception>
	public static NumberKey Normalize(string literal)
	{
		ReadOnlySpan<char> text = literal;
		bool negative = false;
		if (text.Length > 0 && text[0] == '-')
		{
			negative = true;
			text = text[1..];
		}

		int exponentMark = text.IndexOfAny('e', 'E');
		ReadOnlySpan<char> mantissa = exponentMark < 0 ? text : text[..exponentMark];
		ReadOnlySpan<char> exponentText = exponentMark < 0 ? default : text[(exponentMark + 1)..];

		int dot = mantissa.IndexOf('.');
		ReadOnlySpan<char> integerPart = dot < 0 ? mantissa : mantissa[..dot];
		ReadOnlySpan<char> fractionPart = dot < 0 ? default : mantissa[(dot + 1)..];
		if (integerPart.IsEmpty || !IsDigits(integerPart) || (dot >= 0 && (fractionPart.IsEmpty || !IsDigits(fractionPart))))
		{
			throw NotANumber();
		}

		BigInteger exponent = exponentMark < 0 ? BigInteger.Zero : ParseExponent(exponentText);
		exponent -= fractionPart.Length;

		string digits = string.Concat(integerPart, fractionPart).TrimStart('0');
		int trailing = digits.Length - digits.TrimEnd('0').Length;
		if (trailing == digits.Length)
		{
			return new NumberKey(false, string.Empty, BigInteger.Zero);
		}

		return new NumberKey(negative, digits[..^trailing], exponent + trailing);
	}

	/// <summary>Writes the canonical text of a number: plain digits for integers up to 21 digits of magnitude and for decimals down to 0.000001, a short exponent form otherwise, never a plus sign, never trailing zeros.</summary>
	/// <param name="key">The value.</param>
	/// <returns>A valid JSON number that depends on the value alone.</returns>
	public static string ToCanonicalText(NumberKey key)
	{
		if (key.Digits.Length == 0)
		{
			return "0";
		}

		int count = key.Digits.Length;
		BigInteger exponent = key.Exponent;
		BigInteger leading = exponent + (count - 1);
		StringBuilder builder = new();
		if (key.IsNegative)
		{
			builder.Append('-');
		}

		if (exponent >= 0 && exponent <= PLAIN_INTEGER_EXPONENT)
		{
			builder.Append(key.Digits).Append('0', (int)exponent);
		}
		else if (exponent < 0 && leading >= PLAIN_DECIMAL_EXPONENT)
		{
			int position = (int)leading;
			if (position >= 0)
			{
				builder.Append(key.Digits, 0, position + 1).Append('.').Append(key.Digits, position + 1, count - position - 1);
			}
			else
			{
				builder.Append("0.").Append('0', -position - 1).Append(key.Digits);
			}
		}
		else
		{
			builder.Append(key.Digits[0]);
			if (count > 1)
			{
				builder.Append('.').Append(key.Digits, 1, count - 1);
			}

			builder.Append('e').Append(leading.ToString(CultureInfo.InvariantCulture));
		}

		return builder.ToString();
	}

	private static BigInteger ParseExponent(ReadOnlySpan<char> text)
	{
		bool negative = false;
		if (text.Length > 0 && text[0] is '+' or '-')
		{
			negative = text[0] == '-';
			text = text[1..];
		}

		if (text.IsEmpty || !IsDigits(text))
		{
			throw NotANumber();
		}

		text = text.TrimStart('0');
		if (text.Length > MAX_EXPONENT_DIGITS)
		{
			throw new ArgumentException("A number has an exponent of more than 64 digits, which is not a number to compare.");
		}

		BigInteger value = text.IsEmpty ? BigInteger.Zero
			: text.Length <= LONG_DIGITS ? new BigInteger(long.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture))
			: BigInteger.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture);
		return negative ? -value : value;
	}

	private static bool IsDigits(ReadOnlySpan<char> text)
	{
		foreach (char c in text)
		{
			if (c is < '0' or > '9')
			{
				return false;
			}
		}

		return true;
	}

	private static ArgumentException NotANumber() => new("The document holds a number that is not a valid JSON number.");
}
