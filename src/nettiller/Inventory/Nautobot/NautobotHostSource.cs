// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Nautobot;

/// <summary>
/// Which field of a Nautobot device gives the host of its inventory entry.
/// </summary>
public enum NautobotHostSource
{
	/// <summary>The primary IPv4 address, without its mask length.</summary>
	PrimaryIPv4 = 0,

	/// <summary>The primary IPv6 address, without its mask length.</summary>
	PrimaryIPv6 = 1,

	/// <summary>The name of the device, for a host that resolves it.</summary>
	Name = 2,
}
