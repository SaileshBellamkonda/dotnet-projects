// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// Reads the whole listing of a source, with its details where it has them.
/// </summary>
internal static class InventoryReading
{
	/// <summary>Reads a source to the end.</summary>
	/// <param name="source">The source.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the detailed listing of the source, or a listing that holds its entries only when it has no details.</returns>
	public static async Task<InventoryListing> ReadListingAsync(this IDeviceInventorySource source, CancellationToken cancellationToken)
	{
		if (source is IDetailedDeviceInventorySource detailed)
		{
			return await detailed.ListDetailedAsync(cancellationToken).ConfigureAwait(false);
		}

		List<DeviceInventoryEntry> entries = [];
		await foreach (DeviceInventoryEntry entry in source.ListAsync(cancellationToken).ConfigureAwait(false))
		{
			entries.Add(entry);
		}

		return new InventoryListing { Entries = entries };
	}
}
