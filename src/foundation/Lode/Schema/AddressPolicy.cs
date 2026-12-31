// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

namespace GoldBull.Lode.Schema;

/// <summary>
/// Tells the addresses of the public internet from all others.
/// </summary>
internal static class AddressPolicy
{
	/// <summary>Gets the address that another one stands for.</summary>
	/// <param name="address">The address.</param>
	/// <returns>The IPv4 address of a mapped one, and else the address itself.</returns>
	public static IPAddress Normalize(IPAddress address)
		=> address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address;

	/// <summary>Says whether an address is one of the public internet.</summary>
	/// <param name="address">A normalized address.</param>
	/// <returns>
	/// <see langword="false"/> for loopback, private, link-local, shared, documentation, multicast and reserved addresses,
	/// and for IPv6 addresses that carry an IPv4 address.
	/// </returns>
	public static bool IsPublic(IPAddress address)
	{
		byte[] bytes = address.GetAddressBytes();
		if (address.AddressFamily == AddressFamily.InterNetwork)
		{
			return bytes switch
			{
				[0 or 10 or 127, ..] or [>= 224, ..] => false,
				[100, >= 64 and <= 127, ..] => false,
				[169, 254, ..] => false,
				[172, >= 16 and <= 31, ..] => false,
				[192, 0, 0 or 2, _] or [192, 88, 99, _] or [192, 168, ..] => false,
				[198, 18 or 19, ..] or [198, 51, 100, _] => false,
				[203, 0, 113, _] => false,
				_ => true,
			};
		}

		// Only global unicast, 2000::/3, and in it not the ranges for protocols, documentation and 6to4.
		return bytes switch
		{
			[0x20, 0x01, 0x00 or 0x01, ..] => false,
			[0x20, 0x01, 0x0d, 0xb8, ..] => false,
			[0x20, 0x02, ..] => false,
			[0x3f, 0xff, <= 0x0f, ..] => false,
			[>= 0x20 and <= 0x3f, ..] => true,
			_ => false,
		};
	}
}
