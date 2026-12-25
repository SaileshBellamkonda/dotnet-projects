// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// The settings of a <see cref="CachedDeviceInventorySource"/>.
/// </summary>
public sealed class InventoryCacheOptions
{
	/// <summary>Gets or sets how long a listing is served before the inner source is read again.</summary>
	/// <value>Five minutes by default.</value>
	public TimeSpan TimeToLive { get; set; } = TimeSpan.FromMinutes(5);

	/// <summary>Gets or sets how long after <see cref="TimeToLive"/> the last listing is still served when a refresh fails.</summary>
	/// <value>One hour by default. Zero never serves a stale listing.</value>
	public TimeSpan MaxStale { get; set; } = TimeSpan.FromHours(1);
}
