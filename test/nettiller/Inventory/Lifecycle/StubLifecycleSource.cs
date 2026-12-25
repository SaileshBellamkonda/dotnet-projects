// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// A lifecycle source without details over records in memory. Each record it gives carries its name as the source.
/// </summary>
internal sealed class StubLifecycleSource(string name, params IReadOnlyList<DeviceLifecycleRecord> records) : IDeviceLifecycleSource
{
	public string Name { get; } = name;

	/// <summary>Gets or sets what a listing throws instead of answering.</summary>
	public Exception? Failure { get; set; }

	public async IAsyncEnumerable<DeviceLifecycleRecord> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
	{
		await Task.Yield();
		cancellationToken.ThrowIfCancellationRequested();
		if (Failure is not null)
		{
			throw Failure;
		}

		foreach (DeviceLifecycleRecord record in records)
		{
			yield return record with { Source = Name };
		}
	}
}
