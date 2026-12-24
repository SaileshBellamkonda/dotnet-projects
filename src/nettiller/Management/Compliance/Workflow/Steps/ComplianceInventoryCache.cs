// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Workflow.Steps;

/// <summary>
/// Keeps one listing of each inventory source for at most a minute, so that the scans of a fleet do not read the
/// inventory once per device.
/// </summary>
internal sealed class ComplianceInventoryCache(TimeProvider time) : IDisposable
{
	private static readonly TimeSpan _maxAge = TimeSpan.FromMinutes(1);

	private readonly ConcurrentDictionary<IDeviceInventorySource, Listing> _listings = new(ReferenceEqualityComparer.Instance);

	/// <summary>Gets the entries of a source, from the kept listing when it is recent enough.</summary>
	/// <param name="source">The source.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the entries in the order of the source.</returns>
	public async Task<IReadOnlyList<DeviceInventoryEntry>> ListAsync(IDeviceInventorySource source, CancellationToken cancellationToken)
	{
		Listing listing = _listings.GetOrAdd(source, static _ => new Listing());

		// Callers that arrive together wait for one read instead of each starting their own.
		await listing.Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			if (listing.Entries is null || time.GetElapsedTime(listing.ReadAt) >= _maxAge)
			{
				long started = time.GetTimestamp();
				List<DeviceInventoryEntry> entries = [];
				await foreach (DeviceInventoryEntry entry in source.ListAsync(cancellationToken).ConfigureAwait(false))
				{
					entries.Add(entry);
				}

				listing.Entries = entries;
				listing.ReadAt = started;
			}

			return listing.Entries;
		}
		finally
		{
			_ = listing.Gate.Release();
		}
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (Listing listing in _listings.Values)
		{
			listing.Dispose();
		}
	}

	private sealed class Listing : IDisposable
	{
		public SemaphoreSlim Gate { get; } = new(1, 1);

		public IReadOnlyList<DeviceInventoryEntry>? Entries { get; set; }

		public long ReadAt { get; set; }

		public void Dispose() => Gate.Dispose();
	}
}
