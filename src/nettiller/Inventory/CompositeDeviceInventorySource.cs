// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// An inventory source that merges several sources into one list, in the order of priority in which they were given.
/// </summary>
/// <remarks>
/// <para>
/// Entries with the same <see cref="DeviceInventoryEntry.DeviceKey"/> are one device, and so are entries with the same <see cref="DeviceInventoryEntry.Name"/>, ignoring case. The first source that fills a field wins, and the
/// attributes of the entries are combined.
/// </para>
/// </remarks>
public sealed class CompositeDeviceInventorySource : IDeviceInventorySource
{
	/// <summary>
	/// Initializes a new instance of the <see cref="CompositeDeviceInventorySource"/> class.
	/// </summary>
	/// <param name="name">The name of this source.</param>
	/// <param name="sources">The sources to merge, the one with the highest priority first. They are used as instances and need no registration of their own.</param>
	/// <param name="options">The settings.</param>
	/// <exception cref="ArgumentNullException"><paramref name="name"/>, <paramref name="sources"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="name"/> is empty or white space.</exception>
	public CompositeDeviceInventorySource(string name, IEnumerable<IDeviceInventorySource> sources, CompositeInventoryOptions options)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);
		ArgumentNullException.ThrowIfNull(sources);
		ArgumentNullException.ThrowIfNull(options);

		Name = name;
	}

	/// <inheritdoc/>
	public string Name { get; }

	/// <inheritdoc/>
	public IAsyncEnumerable<DeviceInventoryEntry> ListAsync(CancellationToken cancellationToken) => throw new NotImplementedException();
}
