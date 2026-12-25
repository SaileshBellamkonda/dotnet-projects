// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// An inventory source that also says what it left out of its listing.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ListDetailedAsync"/> answers the entries together with the devices that were skipped, the merge conflicts, the sources that could not be read and whether the listing is stale. The rules of
/// <see cref="IDeviceInventorySource"/> apply to it: a listing is a snapshot, a source that cannot give a consistent one throws instead of answering part of it, and the message of that exception names no device, no
/// address, no path and no credential. <see cref="IDeviceInventorySource.ListAsync"/> of such a source lists the <see cref="InventoryListing.Entries"/> of the same listing.
/// </para>
/// </remarks>
public interface IDetailedDeviceInventorySource : IDeviceInventorySource
{
	/// <summary>Gets the server the devices come from.</summary>
	/// <value>The kind and address of the server, or <see langword="null"/> when the source does not read from one server.</value>
	/// <remarks>Two sources that report the same server share its device ids, so two ids of that server are two devices even when the names are equal.</remarks>
	InventoryServerIdentity? ServerIdentity { get; }

	/// <summary>Lists the devices of the source with what was left out.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the listing.</returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
	Task<InventoryListing> ListDetailedAsync(CancellationToken cancellationToken);
}
