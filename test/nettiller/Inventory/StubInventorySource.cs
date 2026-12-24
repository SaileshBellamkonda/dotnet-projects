// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// An inventory source over a list in memory that counts its listings, can be made to fail and can be held until a test releases it.
/// </summary>
internal sealed class StubInventorySource(string name, params IReadOnlyList<DeviceInventoryEntry> entries) : IDeviceInventorySource
{
	private int _listings;

	public string Name { get; } = name;

	/// <summary>Gets the number of listings that were started.</summary>
	public int Listings => Volatile.Read(ref _listings);

	public IReadOnlyList<DeviceInventoryEntry> Entries { get; set; } = entries;

	/// <summary>Gets or sets whether a listing fails before its first entry.</summary>
	public bool Fails { get; set; }

	/// <summary>Gets or sets the task a listing waits for before it answers. The wait observes the token of the listing.</summary>
	public Task Gate { get; set; } = Task.CompletedTask;

	/// <summary>Gets the signal of the first listing that started, with the token it was given.</summary>
	public TaskCompletionSource<CancellationToken> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

	public async IAsyncEnumerable<DeviceInventoryEntry> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
	{
		_ = Interlocked.Increment(ref _listings);
		_ = Started.TrySetResult(cancellationToken);
		await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		if (Fails)
		{
			throw new InvalidOperationException("The stub source cannot list.");
		}

		foreach (DeviceInventoryEntry entry in Entries)
		{
			yield return entry;
		}
	}
}
