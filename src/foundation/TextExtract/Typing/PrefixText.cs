// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Typing;

/// <summary>
/// Reads and writes the address prefix texts of the <c>cidr4</c> and <c>cidr6</c> types.
/// </summary>
/// <remarks>
/// <para>
/// A text is an address of the type <c>ipv4</c> or <c>ipv6</c>, a <c>/</c> and a prefix length without a leading zero, from 0 to 32 or
/// from 0 to 128. There is no zone, netmask, space or bare address. The bits of the host part are allowed and kept, which a type that
/// holds a network only (<c>System.Net.IPNetwork</c>) would refuse.
/// </para>
/// <para>
/// The canonical text is the canonical address, a <c>/</c> and the length. The text of an IPv4 prefix is its own canonical text.
/// </para>
/// </remarks>
internal static class PrefixText
{
	/// <summary>
	/// The longest canonical text: the longest IPv6 address, a <c>/</c> and three digits.
	/// </summary>
	internal const int MAX_LENGTH = Ipv6Text.MAX_LENGTH + 4;

	/// <summary>
	/// The longest prefix length of an IPv4 address.
	/// </summary>
	private const int IPV4_BITS = 32;

	/// <summary>
	/// The longest prefix length of an IPv6 address.
	/// </summary>
	private const int IPV6_BITS = 128;

	/// <summary>
	/// Reads an IPv4 prefix.
	/// </summary>
	/// <param name="text">The text to read, in full.</param>
	/// <param name="address">Receives the address with the first octet in the high byte, or zero when the text is not valid.</param>
	/// <param name="length">Receives the prefix length, or zero when the text is not valid.</param>
	/// <returns><see langword="true"/> when the text is an IPv4 address, a <c>/</c> and a length from 0 to 32.</returns>
	internal static bool TryParseIPv4(ReadOnlySpan<char> text, out uint address, out int length)
	{
		address = 0;
		length = 0;
		int slash = text.IndexOf('/');
		if (slash < 0 || !TryParseLength(text[(slash + 1)..], IPV4_BITS, out int bits) || !Ipv4Text.TryParse(text[..slash], out address))
		{
			return false;
		}

		length = bits;
		return true;
	}

	/// <summary>
	/// Reads an IPv6 prefix.
	/// </summary>
	/// <param name="text">The text to read, in full.</param>
	/// <param name="high">Receives the first 64 bits of the address, or zero when the text is not valid.</param>
	/// <param name="low">Receives the last 64 bits of the address, or zero when the text is not valid.</param>
	/// <param name="length">Receives the prefix length, or zero when the text is not valid.</param>
	/// <returns><see langword="true"/> when the text is an IPv6 address, a <c>/</c> and a length from 0 to 128.</returns>
	internal static bool TryParseIPv6(ReadOnlySpan<char> text, out ulong high, out ulong low, out int length)
	{
		high = 0;
		low = 0;
		length = 0;
		int slash = text.IndexOf('/');
		if (slash < 0 || !TryParseLength(text[(slash + 1)..], IPV6_BITS, out int bits) || !Ipv6Text.TryParse(text[..slash], out high, out low))
		{
			return false;
		}

		length = bits;
		return true;
	}

	/// <summary>
	/// Writes the canonical text of an IPv6 prefix.
	/// </summary>
	/// <param name="high">The first 64 bits of the address.</param>
	/// <param name="low">The last 64 bits of the address.</param>
	/// <param name="length">The prefix length.</param>
	/// <param name="destination">The buffer; at least <see cref="MAX_LENGTH"/> characters.</param>
	/// <returns>The number of characters written.</returns>
	internal static int Format(ulong high, ulong low, int length, Span<char> destination)
	{
		int written = Ipv6Text.Format(high, low, destination);
		destination[written++] = '/';
		return written + IntegerText.Format((ulong)length, destination[written..]);
	}

	// The length is "0", or digits that start with another digit than zero.
	private static bool TryParseLength(ReadOnlySpan<char> text, int maximum, out int length)
	{
		length = 0;
		if (text.IsEmpty || (text.Length > 1 && text[0] == '0'))
		{
			return false;
		}

		int value = 0;
		foreach (char digit in text)
		{
			if ((uint)(digit - '0') > 9)
			{
				return false;
			}

			value = (value * 10) + (digit - '0');
			if (value > maximum)
			{
				return false;
			}
		}

		length = value;
		return true;
	}
}
