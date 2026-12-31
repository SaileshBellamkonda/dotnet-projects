// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;

using GoldBull.Lode.Model;

namespace GoldBull.Lode.Expressions.Runtime;

/// <summary>
/// A decimal number as a coefficient times a power of ten.
/// </summary>
/// <param name="Coefficient">The digits with their sign.</param>
/// <param name="Exponent">The power of ten, which a literal can make very large.</param>
/// <remarks>
/// <para>
/// No method writes out the digits of an exponent before it has checked that they fit a number of the largest length.
/// </para>
/// </remarks>
internal readonly record struct DecimalValue(BigInteger Coefficient, BigInteger Exponent)
{
	/// <summary>The significant digits of a quotient that does not end.</summary>
	private const int PRECISION = 34;

	/// <summary>Reads the value of a Number or an Integer.</summary>
	/// <param name="node">The value.</param>
	/// <returns>The decimal.</returns>
	public static DecimalValue From(LodeNode node)
	{
		if (node is LodeInteger integer)
		{
			return new(integer.Value, BigInteger.Zero);
		}

		ReadOnlySpan<char> text = ((LodeNumber)node).Text;
		BigInteger exponent = BigInteger.Zero;
		int marker = text.IndexOf('e');
		if (marker >= 0)
		{
			exponent = BigInteger.Parse(text[(marker + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
			text = text[..marker];
		}

		int point = text.IndexOf('.');
		if (point < 0)
		{
			return new(BigInteger.Parse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture), exponent);
		}

		string digits = string.Concat(text[..point], text[(point + 1)..]);
		return new(BigInteger.Parse(digits, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture), exponent - (text.Length - point - 1));
	}

	/// <summary>Gets the number of digits of a value.</summary>
	/// <param name="value">The value.</param>
	/// <returns>The digits of its magnitude; 1 for zero.</returns>
	public static int Digits(BigInteger value)
		=> BigInteger.Abs(value).ToString(CultureInfo.InvariantCulture).Length;

	/// <summary>Adds two decimals, keeping the longer fraction.</summary>
	/// <param name="left">The first.</param>
	/// <param name="right">The second.</param>
	/// <param name="limit">The most characters of a number.</param>
	/// <returns>The sum, or <see langword="null"/> when aligning the digits would pass the limit.</returns>
	public static DecimalValue? Add(DecimalValue left, DecimalValue right, int limit)
		=> Align(left, right, limit, out BigInteger first, out BigInteger second, out BigInteger exponent)
			? new DecimalValue(first + second, exponent)
			: null;

	/// <summary>Takes the remainder of a division truncated towards zero.</summary>
	/// <param name="left">The dividend.</param>
	/// <param name="right">The divisor, which is not zero.</param>
	/// <param name="limit">The most characters of a number.</param>
	/// <returns>The remainder, or <see langword="null"/> when aligning the digits would pass the limit.</returns>
	public static DecimalValue? Remainder(DecimalValue left, DecimalValue right, int limit)
		=> Align(left, right, limit, out BigInteger first, out BigInteger second, out BigInteger exponent)
			? new DecimalValue(BigInteger.Remainder(first, second), exponent)
			: null;

	/// <summary>Compares two decimals by value, without writing out their exponents.</summary>
	/// <param name="left">The first.</param>
	/// <param name="right">The second.</param>
	/// <returns>The sign of the difference.</returns>
	public static int Compare(DecimalValue left, DecimalValue right)
	{
		int sign = left.Coefficient.Sign;
		if (sign != right.Coefficient.Sign || sign == 0)
		{
			return sign.CompareTo(right.Coefficient.Sign);
		}

		int leftDigits = Digits(left.Coefficient);
		int rightDigits = Digits(right.Coefficient);
		int order = (left.Exponent + leftDigits).CompareTo(right.Exponent + rightDigits);
		if (order != 0)
		{
			return order * sign;
		}

		// The leading digits stand at the same place, so the exponents differ by less than the digits.
		int difference = (int)(left.Exponent - right.Exponent);
		return difference >= 0
			? (left.Coefficient * BigInteger.Pow(10, difference)).CompareTo(right.Coefficient)
			: left.Coefficient.CompareTo(right.Coefficient * BigInteger.Pow(10, -difference));
	}

	/// <summary>Divides, rounding a quotient that does not end within 34 digits, half to even.</summary>
	/// <param name="left">The dividend.</param>
	/// <param name="right">The divisor, which is not zero.</param>
	/// <returns>The quotient.</returns>
	public static DecimalValue Divide(DecimalValue left, DecimalValue right)
	{
		BigInteger ideal = left.Exponent - right.Exponent;
		if (left.Coefficient.IsZero)
		{
			return new(BigInteger.Zero, ideal);
		}

		BigInteger dividend = BigInteger.Abs(left.Coefficient);
		BigInteger divisor = BigInteger.Abs(right.Coefficient);
		int scale = Math.Max(0, PRECISION + 1 - (Digits(dividend) - Digits(divisor)));
		BigInteger quotient = BigInteger.DivRem(dividend * BigInteger.Pow(10, scale), divisor, out BigInteger rest);
		BigInteger exponent = ideal - scale;
		int excess = Digits(quotient) - PRECISION;
		if (excess > 0)
		{
			BigInteger unit = BigInteger.Pow(10, excess);
			quotient = BigInteger.DivRem(quotient, unit, out BigInteger dropped);
			int half = (dropped * 2).CompareTo(unit);
			if (half > 0 || (half == 0 && (!rest.IsZero || !quotient.IsEven)))
			{
				quotient++;
			}

			exponent += excess;
		}

		while (exponent < ideal && (quotient % 10).IsZero)
		{
			quotient /= 10;
			exponent++;
		}

		return new(left.Coefficient.Sign == right.Coefficient.Sign ? quotient : -quotient, exponent);
	}

	/// <summary>Writes the digits out, as they stand after arithmetic.</summary>
	/// <param name="limit">The most characters of a number.</param>
	/// <returns>The text, or <see langword="null"/> when it would be longer, which is found before it is made.</returns>
	public string? Format(int limit)
	{
		int digits = Digits(Coefficient);
		BigInteger length = Exponent.Sign >= 0
			? digits + (Coefficient.IsZero ? BigInteger.Zero : Exponent)
			: BigInteger.Max(digits, BigInteger.One - Exponent) + 1;
		if (length + (Coefficient.Sign < 0 ? 1 : 0) > limit)
		{
			// Zero has a short text whatever its exponent.
			return Coefficient.IsZero ? "0" : null;
		}

		string magnitude = BigInteger.Abs(Coefficient).ToString(CultureInfo.InvariantCulture);
		string sign = Coefficient.Sign < 0 ? "-" : string.Empty;
		if (Exponent.Sign >= 0)
		{
			return sign + magnitude + (Coefficient.IsZero ? string.Empty : new string('0', (int)Exponent));
		}

		int fraction = (int)-Exponent;
		string padded = magnitude.PadLeft(fraction + 1, '0');
		return string.Concat(sign, padded.AsSpan(0, padded.Length - fraction), ".", padded.AsSpan(padded.Length - fraction));
	}

	// Gives both coefficients the lower exponent.
	private static bool Align(DecimalValue left, DecimalValue right, int limit, out BigInteger first, out BigInteger second, out BigInteger exponent)
	{
		// A zero whose exponent leaves no room for the other operand adds no digits, so its exponent is dropped.
		if (left.Coefficient.IsZero && !Scale(right, left.Exponent, limit, out _))
		{
			left = new(BigInteger.Zero, right.Exponent);
		}
		else if (right.Coefficient.IsZero && !Scale(left, right.Exponent, limit, out _))
		{
			right = new(BigInteger.Zero, left.Exponent);
		}

		exponent = BigInteger.Min(left.Exponent, right.Exponent);
		bool fits = Scale(left, exponent, limit, out first);
		return Scale(right, exponent, limit, out second) && fits;
	}

	private static bool Scale(DecimalValue value, BigInteger exponent, int limit, out BigInteger coefficient)
	{
		coefficient = value.Coefficient;
		BigInteger shift = value.Exponent - exponent;
		if (coefficient.IsZero || shift.IsZero)
		{
			return true;
		}

		if (shift + Digits(coefficient) > limit)
		{
			return false;
		}

		coefficient *= BigInteger.Pow(10, (int)shift);
		return true;
	}
}
