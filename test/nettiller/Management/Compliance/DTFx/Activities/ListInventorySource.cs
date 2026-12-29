// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.DTFx.Activities;

/// <summary>
/// An inventory source over a list, which counts how often it is read.
/// </summary>
internal sealed class ListInventorySource(string name, params IEnumerable<DeviceInventoryEntry> entries) : IDeviceInventorySource
{
	private readonly List<DeviceInventoryEntry> _entries = [.. entries];

	private int _reads;

	/// <inheritdoc/>
	public string Name => name;

	/// <summary>Gets how often the source was listed.</summary>
	public int Reads => _reads;

	/// <inheritdoc/>
	public async IAsyncEnumerable<DeviceInventoryEntry> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
	{
		_ = Interlocked.Increment(ref _reads);
		await Task.Yield();
		foreach (DeviceInventoryEntry entry in _entries)
		{
			cancellationToken.ThrowIfCancellationRequested();
			yield return entry;
		}
	}
}
