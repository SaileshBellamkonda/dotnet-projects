// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// Reads a whole listing, for the tests.
/// </summary>
internal static class InventoryListings
{
	public static async Task<List<DeviceInventoryEntry>> ReadAsync(IDeviceInventorySource source, CancellationToken cancellationToken)
	{
		List<DeviceInventoryEntry> entries = [];
		await foreach (DeviceInventoryEntry entry in source.ListAsync(cancellationToken).ConfigureAwait(false))
		{
			entries.Add(entry);
		}

		return entries;
	}
}
