// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// What a <see cref="CompositeDeviceInventorySource"/> does when one of its sources cannot list.
/// </summary>
public enum InventorySourceFailureMode
{
	/// <summary>The whole listing fails, so a consumer never holds a list that is short without saying so.</summary>
	Fail = 0,

	/// <summary>The devices of the other sources are listed. The listing fails only when every source fails.</summary>
	Skip = 1,
}
