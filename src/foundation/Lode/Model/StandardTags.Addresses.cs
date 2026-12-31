// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

namespace GoldBull.Lode.Model;

/// <content>
/// IP addresses and URI references.
/// </content>
internal static partial class StandardTags
{
	/// <summary>The length of the longest IPv6 text, which ends in an IPv4 address.</summary>
	private const int IP_TEXT_LIMIT = 45;

	/// <summary>Parses dotted IPv4 without leading zeros or RFC 4291 IPv6 text, without zone or prefix length.</summary>
	/// <param name="text">The text.</param>
	/// <param name="value">The address.</param>
	/// <returns><see langword="true"/> when the text has the form.</returns>
	internal static bool TryParseIpAddress(ReadOnlySpan<char> text, [NotNullWhen(true)] out IPAddress? value)
	{
		value = null;
		if (text.Length > IP_TEXT_LIMIT)
		{
			return false;
		}

		if (!text.Contains(':'))
		{
			Span<byte> octets = stackalloc byte[4];
			value = TryReadIpv4(text, octets) ? new IPAddress(octets) : null;
			return value is not null;
		}

		return IsIpv6Text(text) && IPAddress.TryParse(text, out value) && value.AddressFamily == AddressFamily.InterNetworkV6;
	}

	/// <summary>Says whether a text is a URI reference of RFC 3986.</summary>
	/// <param name="text">The text.</param>
	/// <returns><see langword="true"/> for an absolute or relative reference, the empty text included.</returns>
	internal static bool IsUriReference(ReadOnlySpan<char> text)
	{
		int fragment = text.IndexOf('#');
		if (fragment >= 0)
		{
			if (!IsUriPart(text[(fragment + 1)..], ":@/?"))
			{
				return false;
			}

			text = text[..fragment];
		}

		int query = text.IndexOf('?');
		if (query >= 0)
		{
			if (!IsUriPart(text[(query + 1)..], ":@/?"))
			{
				return false;
			}

			text = text[..query];
		}

		// A colon in the first segment ends a scheme: a relative reference cannot have one there.
		int colon = text.IndexOf(':');
		if (colon >= 0 && !text[..colon].Contains('/'))
		{
			if (!IsScheme(text[..colon]))
			{
				return false;
			}

			text = text[(colon + 1)..];
		}

		if (text.StartsWith("//"))
		{
			text = text[2..];
			int slash = text.IndexOf('/');
			if (!IsAuthority(slash < 0 ? text : text[..slash]))
			{
				return false;
			}

			text = slash < 0 ? [] : text[slash..];
		}

		return IsUriPart(text, ":@/");
	}

	private static bool IsScheme(ReadOnlySpan<char> text)
	{
		if (text.IsEmpty || !char.IsAsciiLetter(text[0]))
		{
			return false;
		}

		foreach (char value in text)
		{
			if (!char.IsAsciiLetterOrDigit(value) && value is not ('+' or '-' or '.'))
			{
				return false;
			}
		}

		return true;
	}

	private static bool IsAuthority(ReadOnlySpan<char> text)
	{
		int at = text.IndexOf('@');
		if (at >= 0)
		{
			if (!IsUriPart(text[..at], ":"))
			{
				return false;
			}

			text = text[(at + 1)..];
		}

		ReadOnlySpan<char> port = [];
		if (text.StartsWith('['))
		{
			int close = text.IndexOf(']');
			if (close < 0 || !IsIpLiteral(text[1..close]))
			{
				return false;
			}

			ReadOnlySpan<char> after = text[(close + 1)..];
			if (!after.IsEmpty && after[0] != ':')
			{
				return false;
			}

			port = after.IsEmpty ? [] : after[1..];
		}
		else
		{
			int colon = text.IndexOf(':');
			if (colon >= 0)
			{
				port = text[(colon + 1)..];
				text = text[..colon];
			}

			if (!IsUriPart(text, string.Empty))
			{
				return false;
			}
		}

		return port.IndexOfAnyExceptInRange('0', '9') < 0;
	}

	private static bool IsIpLiteral(ReadOnlySpan<char> text)
	{
		if (text.IsEmpty || text[0] is not ('v' or 'V'))
		{
			return text.Length <= IP_TEXT_LIMIT && IsIpv6Text(text) && IPAddress.TryParse(text, out _);
		}

		int dot = text.IndexOf('.');
		if (dot < 2 || dot == text.Length - 1 || text[(dot + 1)..].Contains('%'))
		{
			return false;
		}

		foreach (char value in text[1..dot])
		{
			if (!char.IsAsciiHexDigit(value))
			{
				return false;
			}
		}

		return IsUriPart(text[(dot + 1)..], ":");
	}

	// Unreserved characters, sub-delimiters, percent-encoded octets and the further characters given.
	private static bool IsUriPart(ReadOnlySpan<char> text, string further)
	{
		for (int index = 0; index < text.Length; index++)
		{
			char value = text[index];
			if (value == '%')
			{
				if (index + 2 >= text.Length || !char.IsAsciiHexDigit(text[index + 1]) || !char.IsAsciiHexDigit(text[index + 2]))
				{
					return false;
				}

				index += 2;
			}
			else if (!char.IsAsciiLetterOrDigit(value) && !"-._~!$&'()*+,;=".Contains(value, StringComparison.Ordinal) && !further.Contains(value, StringComparison.Ordinal))
			{
				return false;
			}
		}

		return true;
	}

	// The characters, the group length and a strict IPv4 ending; IPAddress checks the rest but is lenient about these.
	private static bool IsIpv6Text(ReadOnlySpan<char> text)
	{
		int lastColon = text.LastIndexOf(':');
		if (lastColon < 0)
		{
			return false;
		}

		ReadOnlySpan<char> tail = text[(lastColon + 1)..];
		if (tail.Contains('.'))
		{
			Span<byte> octets = stackalloc byte[4];
			if (!TryReadIpv4(tail, octets))
			{
				return false;
			}

			text = text[..(lastColon + 1)];
		}

		int group = 0;
		foreach (char value in text)
		{
			group = value == ':' ? 0 : group + 1;
			if (group > 4 || (value != ':' && !char.IsAsciiHexDigit(value)))
			{
				return false;
			}
		}

		return true;
	}

	private static bool TryReadIpv4(ReadOnlySpan<char> text, Span<byte> octets)
	{
		int index = 0;
		for (int field = 0; field < 4; field++)
		{
			if (field > 0 && (index >= text.Length || text[index++] != '.'))
			{
				return false;
			}

			int start = index;
			int value = 0;
			while (index < text.Length && index - start < 3 && char.IsAsciiDigit(text[index]))
			{
				value = (value * 10) + (text[index++] - '0');
			}

			if (index == start || value > 255 || (text[start] == '0' && index - start > 1))
			{
				return false;
			}

			octets[field] = (byte)value;
		}

		return index == text.Length;
	}
}
