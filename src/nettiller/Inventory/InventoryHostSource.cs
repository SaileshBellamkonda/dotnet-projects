// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// Which field of a device of an inventory server gives the host of its entry.
/// </summary>
public enum InventoryHostSource
{
	/// <summary>The primary IPv4 address, without its prefix length.</summary>
	PrimaryIPv4 = 0,

	/// <summary>The primary IPv6 address, without its prefix length.</summary>
	PrimaryIPv6 = 1,

	/// <summary>The name of the device, for a host that resolves it.</summary>
	Name = 2,
}
