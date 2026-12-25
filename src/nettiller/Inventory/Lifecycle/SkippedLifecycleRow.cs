// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// A row or record that a lifecycle source read but did not list. It says where to look and why, and repeats nothing of what the row holds.
/// </summary>
public sealed record SkippedLifecycleRow
{
	/// <summary>Gets the name of the source that skipped the row.</summary>
	/// <value>An <see cref="IDeviceLifecycleSource.Name"/>.</value>
	public required string Source { get; init; }

	/// <summary>Gets where the row is in the source.</summary>
	/// <value>The number of a row in a file, or the id of a record on a server. Never a field value of the row and never the message of an exception, because it reaches a report.</value>
	/// <remarks>This is not the <see cref="DeviceLifecycleRecord.Reference"/> of a record, which names a notice of a manufacturer.</remarks>
	public required string Reference { get; init; }

	/// <summary>Gets why the row was skipped.</summary>
	/// <value>One of the reasons of <see cref="SkippedLifecycleRowReason"/>.</value>
	public required SkippedLifecycleRowReason Reason { get; init; }
}
