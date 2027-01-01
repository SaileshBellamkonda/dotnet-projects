// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Numerics;

using GoldBull.Lode.Model;

namespace GoldBull.Lode.Serialization.Converters;

/// <summary>
/// Converts between the number kinds and <see cref="decimal"/>, <see cref="double"/> and <see cref="float"/>.
/// </summary>
internal static class NumberConversions
{
	/// <summary>Reads a decimal that holds the value exactly.</summary>
	/// <param name="node">A Number or Integer.</param>
	/// <param name="value">The decimal.</param>
	/// <returns><see langword="false"/> when the value is of another kind or cannot be held.</returns>
	public static bool TryReadDecimal(LodeNode node, out decimal value)
	{
		value = 0;
		if (node is LodeInteger integer)
		{
			bool fits = integer.Value >= new BigInteger(decimal.MinValue) && integer.Value <= new BigInteger(decimal.MaxValue);
			value = fits ? (decimal)integer.Value : 0;
			return fits;
		}

		return node is LodeNumber number
			&& decimal.TryParse(number.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
			&& Digits(number.Text) == Digits(value.ToString(CultureInfo.InvariantCulture));
	}

	/// <summary>Reads a double.</summary>
	/// <param name="node">A Number, Float or Integer.</param>
	/// <param name="value">The double.</param>
	/// <returns><see langword="false"/> when the value is of another kind or cannot be held.</returns>
	public static bool TryReadDouble(LodeNode node, out double value)
		=> TryReadBinary(node, out value);

	/// <summary>Reads a float.</summary>
	/// <param name="node">A Number, Float or Integer.</param>
	/// <param name="value">The float.</param>
	/// <returns><see langword="false"/> when the value is of another kind or cannot be held.</returns>
	public static bool TryReadSingle(LodeNode node, out float value)
		=> TryReadBinary(node, out value);

	/// <summary>Writes a decimal as a Number.</summary>
	/// <param name="value">The decimal.</param>
	/// <returns>The Number.</returns>
	public static LodeNode Write(decimal value)
		=> new LodeNumber(value.ToString(CultureInfo.InvariantCulture));

	/// <summary>Writes a double as a Number, or a Float when it is not finite.</summary>
	/// <param name="value">The double.</param>
	/// <returns>The value.</returns>
	public static LodeNode Write(double value)
		=> double.IsFinite(value) ? new LodeNumber(value.ToString("R", CultureInfo.InvariantCulture)) : new LodeFloat(value);

	/// <summary>Writes a float as a Number, or a Float when it is not finite.</summary>
	/// <param name="value">The float.</param>
	/// <returns>The value.</returns>
	public static LodeNode Write(float value)
		=> float.IsFinite(value) ? new LodeNumber(value.ToString("R", CultureInfo.InvariantCulture)) : new LodeFloat(value);

	// A Number is rounded to the nearest value; an Integer has to be held exactly.
	private static bool TryReadBinary<T>(LodeNode node, out T value)
		where T : IBinaryFloatingPointIeee754<T>
	{
		value = T.Zero;
		switch (node)
		{
			case LodeFloat special:
				value = T.CreateSaturating(special.Value);
				return true;
			case LodeInteger integer:
				value = T.CreateSaturating(integer.Value);
				return T.IsFinite(value) && new BigInteger(double.CreateSaturating(value)) == integer.Value;
			case LodeNumber number:
				value = T.Parse(number.Text, NumberStyles.Float, CultureInfo.InvariantCulture);
				return T.IsFinite(value) && (!T.IsZero(value) || Digits(number.Text).Significant.Length == 0);
			default:
				return false;
		}
	}

	// The sign, the digits without outer zeros and the power of ten of the last of them; zero has no digits.
	private static (bool Negative, string Significant, long Exponent) Digits(string text)
	{
		ReadOnlySpan<char> mantissa = text;
		long exponent = 0;
		int marker = mantissa.IndexOfAny('e', 'E');
		if (marker >= 0)
		{
			if (!long.TryParse(mantissa[(marker + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out exponent))
			{
				exponent = mantissa[marker + 1] == '-' ? int.MinValue : int.MaxValue;
			}

			mantissa = mantissa[..marker];
		}

		bool negative = mantissa.Length > 0 && mantissa[0] == '-';
		mantissa = mantissa.TrimStart("+-");
		int point = mantissa.IndexOf('.');
		string digits = point < 0 ? mantissa.ToString() : string.Concat(mantissa[..point], mantissa[(point + 1)..]);
		exponent -= point < 0 ? 0 : mantissa.Length - point - 1;
		string leading = digits.TrimStart('0');
		string significant = leading.TrimEnd('0');
		return significant.Length == 0 ? (false, string.Empty, 0) : (negative, significant, exponent + leading.Length - significant.Length);
	}
}
