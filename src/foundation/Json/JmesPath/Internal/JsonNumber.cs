// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.Json.JmesPath.Internal;

/// <summary>
/// Numbers as JSON text: compared and rounded exactly, computed with in <see cref="double"/>.
/// </summary>
internal static class JsonNumber
{
	/// <summary>The largest magnitude up to which every integer is a <see cref="double"/>.</summary>
	private const double EXACT_LIMIT = 9_007_199_254_740_992;

	/// <summary>The largest exponent, in magnitude, that a number may have to be compared; a larger one is refused.</summary>
	private const long EXPONENT_LIMIT = 1_000_000_000_000_000;

	/// <summary>
	/// Orders two numbers by their mathematical value.
	/// </summary>
	/// <param name="left">A JSON number.</param>
	/// <param name="right">A JSON number.</param>
	/// <returns>A negative number, zero or a positive number as <paramref name="left"/> is less, equal or greater.</returns>
	public static int Compare(string left, string right)
	{
		if (string.Equals(left, right, StringComparison.Ordinal))
		{
			return 0;
		}

		Parts a = Split(left);
		Parts b = Split(right);
		if (a.Sign != b.Sign)
		{
			return a.Sign.CompareTo(b.Sign);
		}

		// Neither digit string ends in zero, so at the same scale ordinal order is numeric order.
		int magnitude = a.Scale != b.Scale ? a.Scale.CompareTo(b.Scale) : string.CompareOrdinal(a.Digits, b.Digits);
		return a.Sign * Math.Sign(magnitude);
	}

	/// <summary>
	/// Rounds a number up to an integer.
	/// </summary>
	/// <param name="number">A JSON number.</param>
	/// <returns>The integer as JSON text; <paramref name="number"/> itself when it is integral.</returns>
	public static string Ceiling(string number)
		=> Round(number, up: true);

	/// <summary>
	/// Rounds a number down to an integer.
	/// </summary>
	/// <param name="number">A JSON number.</param>
	/// <returns>The integer as JSON text; <paramref name="number"/> itself when it is integral.</returns>
	public static string Floor(string number)
		=> Round(number, up: false);

	/// <summary>
	/// Reads a number that has no fraction.
	/// </summary>
	/// <param name="number">A JSON number.</param>
	/// <param name="value">
	/// The integer, held within the range whose negation is also an <see cref="int"/>; zero when the number has a fraction.
	/// </param>
	/// <returns><see langword="true"/> when the number is integral.</returns>
	public static bool TryGetInteger(string number, out int value)
	{
		Parts parts = Split(number);
		value = 0;
		if (parts.Digits.Length > parts.Scale)
		{
			return false;
		}

		long magnitude = parts.Sign == 0 ? 0 : parts.Scale > 10
			? int.MaxValue
			: long.Parse(parts.Digits.PadRight((int)parts.Scale, '0'), CultureInfo.InvariantCulture);
		value = parts.Sign * (int)Math.Min(magnitude, int.MaxValue);
		return true;
	}

	/// <summary>
	/// Reads a number for arithmetic.
	/// </summary>
	/// <param name="number">A JSON number.</param>
	/// <returns>The nearest <see cref="double"/>, infinite when the number is out of its range.</returns>
	public static double ToDouble(string number)
		=> double.Parse(number, NumberStyles.Float, CultureInfo.InvariantCulture);

	/// <summary>
	/// Writes a computed number.
	/// </summary>
	/// <param name="number">A finite number.</param>
	/// <returns>
	/// An integer without a decimal point when it is exact as a <see cref="double"/>, otherwise the shortest text that reads
	/// back as the same number.
	/// </returns>
	public static string Format(double number)
		=> number == Math.Truncate(number) && Math.Abs(number) <= EXACT_LIMIT
			? ((long)number).ToString(CultureInfo.InvariantCulture)
			: number.ToString("R", CultureInfo.InvariantCulture);

	private static string Round(string number, bool up)
	{
		Parts parts = Split(number);
		if (parts.Digits.Length <= parts.Scale)
		{
			return number;
		}

		// The number has a fraction, so the integer further from zero is one more than its integer digits.
		string magnitude = parts.Scale > 0 ? parts.Digits[..(int)parts.Scale] : "0";
		if (up == (parts.Sign > 0))
		{
			magnitude = Increment(magnitude);
		}

		return parts.Sign < 0 && magnitude != "0" ? "-" + magnitude : magnitude;
	}

	private static string Increment(string digits)
	{
		int last = digits.AsSpan().LastIndexOfAnyExcept('9');
		string zeros = new('0', digits.Length - last - 1);
		return last < 0
			? "1" + zeros
			: string.Concat(digits.AsSpan(0, last), [(char)(digits[last] + 1)], zeros);
	}

	/// <summary>
	/// Writes a number so that two of them give the same text exactly when <see cref="Compare"/> finds them equal.
	/// </summary>
	/// <param name="number">A JSON number.</param>
	/// <returns>A key, which is not itself a number.</returns>
	/// <exception cref="JmesPathException">Thrown when the exponent is too large.</exception>
	public static string Key(string number)
	{
		Parts parts = Split(number);
		return parts.Sign == 0
			? "0"
			: string.Create(CultureInfo.InvariantCulture, $"{(parts.Sign < 0 ? "-" : "+")}{parts.Digits}@{parts.Scale}");
	}

	/// <summary>
	/// Takes a number apart without computing with it.
	/// </summary>
	/// <param name="number">A JSON number.</param>
	/// <returns>The parts.</returns>
	/// <exception cref="JmesPathException">Thrown when the exponent is too large.</exception>
	public static Parts Split(string number)
	{
		int start = number.StartsWith('-') ? 1 : 0;
		int end = number.AsSpan().IndexOfAny('e', 'E');
		long exponent = 0;
		if (end < 0)
		{
			end = number.Length;
		}
		else
		{
			int index = end + 1;
			bool negative = number[index] == '-';
			if (number[index] is '-' or '+')
			{
				index++;
			}

			for (; index < number.Length; index++)
			{
				exponent = (exponent * 10) + (number[index] - '0');
				if (exponent > EXPONENT_LIMIT)
				{
					throw JmesPathErrors.InvalidValue("The exponent of a number is beyond 1,000,000,000,000,000 in magnitude.");
				}
			}

			exponent = negative ? -exponent : exponent;
		}

		string mantissa = number[start..end];
		int point = mantissa.IndexOf('.', StringComparison.Ordinal);
		int integerLength = point < 0 ? mantissa.Length : point;
		string digits = point < 0 ? mantissa : mantissa.Remove(point, 1);
		string significant = digits.TrimStart('0');
		int leadingZeros = digits.Length - significant.Length;
		significant = significant.TrimEnd('0');
		return significant.Length == 0
			? new(0, string.Empty, 0)
			: new(start == 0 ? 1 : -1, significant, integerLength - leadingZeros + exponent);
	}

	/// <summary>
	/// A number as <c>sign × 0.digits × 10^scale</c>.
	/// </summary>
	internal readonly record struct Parts(int Sign, string Digits, long Scale);
}
