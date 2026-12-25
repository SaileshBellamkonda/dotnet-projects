// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// A lifecycle source that also says which of its rows it left out.
/// </summary>
/// <remarks>
/// <para>
/// A broken row does not fail a listing: the source skips it, and <see cref="ListDetailedAsync"/> answers it next to the records, so that a report can list it. The rules of <see cref="IDeviceLifecycleSource"/> apply: a
/// listing is a snapshot, a source that cannot give a consistent one throws instead of answering part of it, and the message of that exception is fixed text. <see cref="IDeviceLifecycleSource.ListAsync"/> of such a source
/// lists the <see cref="LifecycleListing.Records"/> of the same listing.
/// </para>
/// </remarks>
public interface IDetailedDeviceLifecycleSource : IDeviceLifecycleSource
{
	/// <summary>Lists the records of the source with the rows that were skipped.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the listing.</returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
	Task<LifecycleListing> ListDetailedAsync(CancellationToken cancellationToken);
}
