// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// A detailed inventory source that answers a listing the test gives it, as a server source or a cache would.
/// </summary>
internal sealed class StubDetailedInventorySource(string name, params IReadOnlyList<DeviceInventoryEntry> entries) : IDetailedDeviceInventorySource
{
	public string Name { get; } = name;

	public InventoryServerIdentity? ServerIdentity { get; set; }

	public InventoryListing Listing { get; set; } = new() { Entries = entries };

	/// <summary>Gets or sets what a listing throws instead of answering.</summary>
	public Exception? Failure { get; set; }

	public Task<InventoryListing> ListDetailedAsync(CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		return Failure is null ? Task.FromResult(Listing) : Task.FromException<InventoryListing>(Failure);
	}

	/// <summary>Fails: a consumer that wants the details has to ask for them.</summary>
	public IAsyncEnumerable<DeviceInventoryEntry> ListAsync(CancellationToken cancellationToken) => throw new NotSupportedException("Ask this stub for its detailed listing.");
}
