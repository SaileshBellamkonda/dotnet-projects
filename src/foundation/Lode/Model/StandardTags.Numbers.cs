// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Lode.Model;

/// <content>
/// Decimal numbers.
/// </content>
internal static partial class StandardTags
{
	/// <summary>
	/// Checks a decimal integer, fraction or exponent form and normalizes it: separators, a leading plus sign, the case
	/// of the exponent marker, a plus sign of the exponent and leading zeros of the exponent are dropped.
	/// </summary>
	/// <param name="text">The text.</param>
	/// <param name="normalized">The normalized text.</param>
	/// <returns><see langword="true"/> when the text has the form.</returns>
	internal static bool TryNormalizeNumber(ReadOnlySpan<char> text, [NotNullWhen(true)] out string? normalized)
	{
		normalized = null;
		char[] output = new char[text.Length];
		int length = 0;
		int index = 0;

		if (index < text.Length && text[index] is '+' or '-')
		{
			if (text[index] == '-')
			{
				output[length++] = '-';
			}

			index++;
		}

		int integerStart = length;
		if (!TryCopyDigits(text, ref index, output, ref length) || (output[integerStart] == '0' && length - integerStart > 1))
		{
			return false;
		}

		if (index < text.Length && text[index] == '.')
		{
			output[length++] = text[index++];
			if (!TryCopyDigits(text, ref index, output, ref length))
			{
				return false;
			}
		}

		if (index < text.Length && text[index] is 'e' or 'E')
		{
			output[length++] = 'e';
			index++;
			if (!TryCopyExponent(text, ref index, output, ref length))
			{
				return false;
			}
		}

		if (index != text.Length)
		{
			return false;
		}

		normalized = new string(output, 0, length);
		return true;
	}

	private static bool TryCopyExponent(ReadOnlySpan<char> text, ref int index, char[] output, ref int length)
	{
		if (index < text.Length && text[index] is '+' or '-')
		{
			if (text[index] == '-')
			{
				output[length++] = '-';
			}

			index++;
		}

		int start = length;
		if (!TryCopyDigits(text, ref index, output, ref length))
		{
			return false;
		}

		int zeros = 0;
		while (start + zeros < length - 1 && output[start + zeros] == '0')
		{
			zeros++;
		}

		output.AsSpan(start + zeros, length - start - zeros).CopyTo(output.AsSpan(start));
		length -= zeros;

		// A zero exponent has no sign.
		if (output[start] == '0' && output[start - 1] == '-')
		{
			output[start - 1] = '0';
			length--;
		}

		return true;
	}

	// One digit or more, with single underscores between digits, which are not copied.
	private static bool TryCopyDigits(ReadOnlySpan<char> text, ref int index, char[] output, ref int length)
	{
		int first = index;
		while (index < text.Length)
		{
			if (char.IsAsciiDigit(text[index]))
			{
				output[length++] = text[index++];
			}
			else if (text[index] == '_' && index > first && index + 1 < text.Length && char.IsAsciiDigit(text[index - 1]) && char.IsAsciiDigit(text[index + 1]))
			{
				index++;
			}
			else
			{
				break;
			}
		}

		return index > first;
	}
}
