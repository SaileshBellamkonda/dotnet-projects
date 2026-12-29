// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Net;
using System.Net.Sockets;

namespace GoldBull.Ssh.Carriers.Proxy;

/// <summary>The server as a proxy is to be told of it: an address, or a name that the proxy resolves.</summary>
/// <remarks>Specification: RFC 1928 sections 4 and 5; RFC 9112 section 3.2.3.</remarks>
/// <param name="Host">The name, or the text of the address. Nothing has resolved a name.</param>
/// <param name="Port">The port, 1 to 65535.</param>
/// <param name="Address">The address, when the target was given as one.</param>
internal sealed record SshProxyTarget(string Host, int Port, IPAddress? Address)
{
	// The longest name a SOCKS5 request can carry, and no name of DNS is longer.
	private const int LONGEST_NAME = 255;

	// A host name in its ASCII form. A wider set would let a target change the request that names it.
	private static readonly SearchValues<char> NameCharacters =
		SearchValues.Create("-._0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz");

	/// <summary>Gets the target as the request line and <c>Host</c> write it.</summary>
	public string Authority => Address?.AddressFamily == AddressFamily.InterNetworkV6 ? $"[{Host}]:{Port}" : $"{Host}:{Port}";

	/// <summary>Reads a target; <see langword="null"/> when no proxy can be told of it.</summary>
	public static SshProxyTarget? Of(EndPoint target)
	{
		switch (target)
		{
			case IPEndPoint { Port: > 0 } endpoint:
				return OfAddress(endpoint.Address, endpoint.Port);
			case DnsEndPoint { Port: > 0, Host.Length: > 0 and <= LONGEST_NAME } name:
				// Only the usual spellings of an address are one: anything else is a name, which the proxy resolves.
				if (IPAddress.TryParse(name.Host, out IPAddress? literal)
					&& (literal.AddressFamily == AddressFamily.InterNetworkV6
						? name.Host.Contains(':', StringComparison.Ordinal)
						: literal.ToString() == name.Host))
				{
					return OfAddress(literal, name.Port);
				}

				return name.Host.AsSpan().ContainsAnyExcept(NameCharacters) ? null : new SshProxyTarget(name.Host, name.Port, null);
			default:
				return null;
		}
	}

	// A scope names an interface of this machine, which means nothing to the proxy, so it is left off.
	private static SshProxyTarget OfAddress(IPAddress address, int port)
	{
		IPAddress plain = address.AddressFamily == AddressFamily.InterNetworkV6 ? new IPAddress(address.GetAddressBytes()) : address;

		return new SshProxyTarget(plain.ToString(), port, plain);
	}
}
