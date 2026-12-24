// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// One listing of an <see cref="IDetailedDeviceInventorySource"/>: the entries and everything that explains why a device may be missing or old.
/// </summary>
/// <remarks>
/// <para>
/// A listing is a snapshot that may be cached and handed to several callers, so each list is copied when it is assigned and cannot be changed afterwards.
/// </para>
/// </remarks>
public sealed record InventoryListing
{
	private readonly IReadOnlyList<DeviceInventoryEntry> _entries = [];

	private readonly IReadOnlyList<SkippedDevice> _skippedDevices = [];

	private readonly IReadOnlyList<InventoryMergeConflict> _mergeConflicts = [];

	private readonly IReadOnlyList<FailedInventorySource> _failedSources = [];

	private readonly IReadOnlyList<InventoryServerFilter> _serverFilters = [];

	/// <summary>Gets the devices.</summary>
	/// <value>The entries, in the order of the source.</value>
	/// <exception cref="ArgumentNullException">A <see langword="null"/> list is assigned.</exception>
	public required IReadOnlyList<DeviceInventoryEntry> Entries
	{
		get => _entries;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			_entries = [.. value];
		}
	}

	/// <summary>Gets the devices that were read but not listed.</summary>
	/// <value>Empty by default.</value>
	/// <exception cref="ArgumentNullException">A <see langword="null"/> list is assigned.</exception>
	public IReadOnlyList<SkippedDevice> SkippedDevices
	{
		get => _skippedDevices;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			_skippedDevices = [.. value];
		}
	}

	/// <summary>Gets the merges of entries with different hosts.</summary>
	/// <value>Empty by default.</value>
	/// <exception cref="ArgumentNullException">A <see langword="null"/> list is assigned.</exception>
	public IReadOnlyList<InventoryMergeConflict> MergeConflicts
	{
		get => _mergeConflicts;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			_mergeConflicts = [.. value];
		}
	}

	/// <summary>Gets the sources that could not be read.</summary>
	/// <value>Empty by default.</value>
	/// <exception cref="ArgumentNullException">A <see langword="null"/> list is assigned.</exception>
	public IReadOnlyList<FailedInventorySource> FailedSources
	{
		get => _failedSources;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			_failedSources = [.. value];
		}
	}

	/// <summary>Gets the filters that servers applied.</summary>
	/// <value>Empty by default.</value>
	/// <exception cref="ArgumentNullException">A <see langword="null"/> list is assigned.</exception>
	public IReadOnlyList<InventoryServerFilter> ServerFilters
	{
		get => _serverFilters;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			_serverFilters = [.. value];
		}
	}

	/// <summary>Gets whether the listing is older than it should be because it could not be read again.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool IsStale { get; init; }
}
