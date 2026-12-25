// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// A lifecycle source that also says which rows it skipped.
/// </summary>
internal sealed class StubDetailedLifecycleSource(string name, IReadOnlyList<DeviceLifecycleRecord> records, params IReadOnlyList<SkippedLifecycleRow> skippedRows) : IDetailedDeviceLifecycleSource
{
	public string Name { get; } = name;

	public Task<LifecycleListing> ListDetailedAsync(CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		return Task.FromResult(new LifecycleListing { Records = [.. records.Select(record => record with { Source = Name })], SkippedRows = skippedRows });
	}

	/// <summary>Fails: a consumer that wants the skipped rows has to ask for them.</summary>
	public IAsyncEnumerable<DeviceLifecycleRecord> ListAsync(CancellationToken cancellationToken) => throw new NotSupportedException("Ask this stub for its detailed listing.");
}
