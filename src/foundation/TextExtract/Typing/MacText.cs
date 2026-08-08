// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Typing;

/// <summary>
/// Reads and writes the hardware address texts of the <c>mac</c> type.
/// </summary>
/// <remarks>
/// <para>
/// A text is accepted when it holds 48 bits as six pairs of hexadecimal digits separated by <c>:</c> or by <c>-</c>, or as three
/// groups of four hexadecimal digits separated by <c>.</c>, and in format version 3 also by <c>-</c>. One kind of separator is used
/// in a text, and the digits may be in either case. The canonical text is <c>aa:bb:cc:dd:ee:ff</c>: lower case, colons.
/// </para>
/// </remarks>
internal static class MacText
{
	/// <summary>
	/// The length of the canonical text, and of the text with six pairs.
	/// </summary>
	internal const int CANONICAL_LENGTH = 17;

	/// <summary>
	/// The length of the text with three groups of four digits.
	/// </summary>
	private const int GROUPED_LENGTH = 14;

	/// <summary>
	/// The number of bytes of an address.
	/// </summary>
	private const int BYTE_COUNT = 6;

	/// <summary>
	/// Reads an address.
	/// </summary>
	/// <param name="text">The text to read, in full.</param>
	/// <param name="formatVersion">The format version of the template; from version 3 the groups of four may be separated by <c>-</c>.</param>
	/// <param name="value">Receives the 48 bits with the first byte in the highest position, or zero when the text is not valid.</param>
	/// <returns><see langword="true"/> when the text is one of the forms of the version.</returns>
	internal static bool TryParse(ReadOnlySpan<char> text, int formatVersion, out ulong value)
	{
		value = 0;
		ulong result = 0;
		if (text.Length == CANONICAL_LENGTH)
		{
			char separator = text[2];
			if (separator is not (':' or '-'))
			{
				return false;
			}

			for (int i = 0; i < BYTE_COUNT; i++)
			{
				int position = i * 3;
				if ((i > 0 && text[position - 1] != separator)
					|| !Ipv6Text.TryGetHexValue(text[position], out int high)
					|| !Ipv6Text.TryGetHexValue(text[position + 1], out int low))
				{
					return false;
				}

				result = (result << 8) | (uint)((high << 4) | low);
			}
		}
		else if (text.Length == GROUPED_LENGTH && (text[4] == '.' || (formatVersion >= 3 && text[4] == '-')) && text[9] == text[4])
		{
			for (int i = 0; i < 3; i++)
			{
				int position = i * 5;
				for (int j = 0; j < 4; j++)
				{
					if (!Ipv6Text.TryGetHexValue(text[position + j], out int digit))
					{
						return false;
					}

					result = (result << 4) | (uint)digit;
				}
			}
		}
		else
		{
			return false;
		}

		value = result;
		return true;
	}

	/// <summary>
	/// Writes the canonical text of an address.
	/// </summary>
	/// <param name="value">The 48 bits with the first byte in the highest position.</param>
	/// <param name="destination">The buffer; at least <see cref="CANONICAL_LENGTH"/> characters.</param>
	/// <returns>The number of characters written.</returns>
	internal static int Format(ulong value, Span<char> destination)
	{
		const string DIGITS = "0123456789abcdef";
		int length = 0;
		for (int i = 0; i < BYTE_COUNT; i++)
		{
			if (i > 0)
			{
				destination[length++] = ':';
			}

			int octet = (int)((value >> (8 * (BYTE_COUNT - 1 - i))) & 0xFF);
			destination[length++] = DIGITS[octet >> 4];
			destination[length++] = DIGITS[octet & 0xF];
		}

		return length;
	}
}
