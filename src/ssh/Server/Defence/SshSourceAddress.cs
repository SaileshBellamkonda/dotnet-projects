// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

namespace GoldBull.Ssh.Server.Defence;

/// <summary>What the address of a client is for lists and limits.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal static class SshSourceAddress
{
	/// <summary>Gives an IPv4-mapped IPv6 end point as its IPv4 one, so that a client is one source in either form.</summary>
	public static EndPoint? Unmapped(EndPoint? remoteEndPoint) =>
		remoteEndPoint is IPEndPoint { Address.IsIPv4MappedToIPv6: true } end ? new IPEndPoint(end.Address.MapToIPv4(), end.Port) : remoteEndPoint;

	/// <summary>Gets what counts as one source: the IPv4 address, or the prefix of the IPv6 one; null without an IP address.</summary>
	// Gap OPS-G15.
	public static IPAddress? Of(EndPoint? remoteEndPoint, int prefixLength)
	{
		if (Unmapped(remoteEndPoint) is not IPEndPoint { Address: IPAddress address })
		{
			return null;
		}

		if (address.AddressFamily != AddressFamily.InterNetworkV6)
		{
			return address;
		}

		byte[] bytes = address.GetAddressBytes();

		for (int i = 0; i < bytes.Length; i++)
		{
			int kept = Math.Clamp(prefixLength - (i * 8), 0, 8);
			bytes[i] &= (byte)(0xff00 >> kept);
		}

		return new IPAddress(bytes);
	}
}
