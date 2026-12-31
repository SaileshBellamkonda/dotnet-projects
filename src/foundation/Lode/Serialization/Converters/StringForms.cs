// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

using GoldBull.Lode.Model;

namespace GoldBull.Lode.Serialization.Converters;

/// <summary>
/// Reads the types that are written as one String.
/// </summary>
internal static class StringForms
{
	/// <summary>Refuses an address with a zone identifier, which no text of a document reads back.</summary>
	/// <param name="address">The address.</param>
	/// <returns>The address.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the address has a zone identifier.</exception>
	public static IPAddress Unscoped(IPAddress address)
		=> address.AddressFamily == AddressFamily.InterNetworkV6 && address.ScopeId != 0
			? throw new InvalidOperationException("An address with a zone identifier cannot be written.")
			: address;

	/// <summary>Reads a version of two to four parts.</summary>
	/// <param name="text">The text.</param>
	/// <param name="value">The version.</param>
	/// <returns><see langword="false"/> for any other text.</returns>
	public static bool TryReadVersion(string text, [MaybeNullWhen(false)] out Version value)
	{
		value = null;
		return text.All(c => char.IsAsciiDigit(c) || c == '.') && Version.TryParse(text, out value);
	}

	/// <summary>Reads an address with a port; an IPv6 address stands in brackets.</summary>
	/// <param name="text">The text.</param>
	/// <param name="value">The end point.</param>
	/// <returns><see langword="false"/> for any other text.</returns>
	public static bool TryReadEndPoint(string text, [MaybeNullWhen(false)] out IPEndPoint value)
	{
		value = null;
		int colon = text.LastIndexOf(':');
		if (colon < 1 || !ushort.TryParse(text.AsSpan(colon + 1), NumberStyles.None, CultureInfo.InvariantCulture, out ushort port))
		{
			return false;
		}

		bool bracketed = text[0] == '[' && text[colon - 1] == ']';
		ReadOnlySpan<char> host = bracketed ? text.AsSpan(1, colon - 2) : text.AsSpan(0, colon);

		// A colon outside brackets belongs to an IPv6 address, which would then have no port.
		if (bracketed != host.Contains(':') || !StandardTags.TryParseIpAddress(host, out IPAddress? address))
		{
			return false;
		}

		value = new IPEndPoint(address, port);
		return true;
	}

	/// <summary>Reads an address with a prefix length.</summary>
	/// <param name="text">The text.</param>
	/// <param name="value">The network.</param>
	/// <returns><see langword="false"/> for any other text, or when a bit beyond the prefix is set.</returns>
	public static bool TryReadNetwork(string text, out IPNetwork value)
	{
		value = default;
		int slash = text.IndexOf('/', StringComparison.Ordinal);
		return slash > 0
			&& int.TryParse(text.AsSpan(slash + 1), NumberStyles.None, CultureInfo.InvariantCulture, out _)
			&& StandardTags.TryParseIpAddress(text.AsSpan(0, slash), out _)
			&& IPNetwork.TryParse(text, out value);
	}
}
