// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Typing;

/// <summary>
/// Reads and writes the dotted-quad texts of the <c>ipv4</c> type (and the IPv4 tail of an <c>ipv6</c> text).
/// </summary>
/// <remarks>
/// <para>
/// A text is accepted only when it is four decimal octets from 0 to 255 separated by single dots, with no sign, no space and no
/// leading zero except the single digit <c>0</c>. The shape is checked here, character by character, and nothing is handed to a
/// general address parser: such a parser accepts shorthand forms (<c>192.0.2</c>, <c>1</c>, hexadecimal or octal octets) that the
/// type does not.
/// </para>
/// </remarks>
internal static class Ipv4Text
{
	/// <summary>
	/// The longest dotted quad: four octets of three digits and three dots.
	/// </summary>
	internal const int MAX_LENGTH = 15;

	/// <summary>
	/// The number of octets of an address.
	/// </summary>
	private const int OCTET_COUNT = 4;

	/// <summary>
	/// The greatest value of an octet.
	/// </summary>
	private const int MAX_OCTET = 255;

	/// <summary>
	/// The longest decimal text of an octet.
	/// </summary>
	private const int MAX_OCTET_DIGITS = 3;

	/// <summary>
	/// Reads a dotted quad.
	/// </summary>
	/// <param name="text">The text to read, in full.</param>
	/// <param name="value">Receives the address as a 32-bit number with the first octet in the high byte, or zero when the text is not valid.</param>
	/// <returns><see langword="true"/> when the text is four valid octets separated by dots and nothing else.</returns>
	internal static bool TryParse(ReadOnlySpan<char> text, out uint value)
	{
		value = 0;
		uint result = 0;
		int position = 0;
		for (int octet = 0; octet < OCTET_COUNT; octet++)
		{
			if (octet > 0)
			{
				if (position >= text.Length || text[position] != '.')
				{
					return false;
				}

				position++;
			}

			int start = position;
			int number = 0;
			while (position < text.Length && (uint)(text[position] - '0') <= 9)
			{
				number = (number * 10) + (text[position] - '0');
				position++;
				if (position - start > MAX_OCTET_DIGITS)
				{
					return false;
				}
			}

			int digits = position - start;
			if (digits == 0 || number > MAX_OCTET || (digits > 1 && text[start] == '0'))
			{
				return false;
			}

			result = (result << 8) | (uint)number;
		}

		if (position != text.Length)
		{
			return false;
		}

		value = result;
		return true;
	}

	/// <summary>
	/// Writes an address as a dotted quad.
	/// </summary>
	/// <param name="value">The address as a 32-bit number with the first octet in the high byte.</param>
	/// <param name="destination">The buffer; at least <see cref="MAX_LENGTH"/> characters.</param>
	/// <returns>The number of characters written.</returns>
	internal static int Format(uint value, Span<char> destination)
	{
		int length = 0;
		for (int shift = 24; shift >= 0; shift -= 8)
		{
			if (shift < 24)
			{
				destination[length++] = '.';
			}

			uint octet = (value >> shift) & 0xFF;
			if (octet >= 100)
			{
				destination[length++] = (char)('0' + (octet / 100));
			}

			if (octet >= 10)
			{
				destination[length++] = (char)('0' + ((octet / 10) % 10));
			}

			destination[length++] = (char)('0' + (octet % 10));
		}

		return length;
	}
}
