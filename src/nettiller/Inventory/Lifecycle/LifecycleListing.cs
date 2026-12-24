// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// One listing of an <see cref="IDetailedDeviceLifecycleSource"/>: the records and the rows that did not become one.
/// </summary>
/// <remarks>
/// <para>
/// A listing is a snapshot, so each list is copied when it is assigned and cannot be changed afterwards.
/// </para>
/// </remarks>
public sealed record LifecycleListing
{
	private readonly IReadOnlyList<DeviceLifecycleRecord> _records = [];

	private readonly IReadOnlyList<SkippedLifecycleRow> _skippedRows = [];

	/// <summary>Gets the records.</summary>
	/// <value>The records, in the order of the source.</value>
	/// <exception cref="ArgumentNullException">A <see langword="null"/> list is assigned.</exception>
	public required IReadOnlyList<DeviceLifecycleRecord> Records
	{
		get => _records;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			_records = [.. value];
		}
	}

	/// <summary>Gets the rows that were read but not listed.</summary>
	/// <value>Empty by default.</value>
	/// <exception cref="ArgumentNullException">A <see langword="null"/> list is assigned.</exception>
	public IReadOnlyList<SkippedLifecycleRow> SkippedRows
	{
		get => _skippedRows;
		init
		{
			ArgumentNullException.ThrowIfNull(value);

			_skippedRows = [.. value];
		}
	}
}
