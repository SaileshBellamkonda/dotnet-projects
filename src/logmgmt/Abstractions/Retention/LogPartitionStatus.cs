// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Retention;

/// <summary>The state of one monthly partition of the stored logs.</summary>
public sealed record LogPartitionStatus
{
	/// <summary>Gets the table name.</summary>
	/// <value>The name, <c>logs_yyyy_mm</c>.</value>
	public required string Name { get; init; }

	/// <summary>Gets the start of the month.</summary>
	/// <value>The start in UTC, inclusive.</value>
	public required DateTimeOffset From { get; init; }

	/// <summary>Gets the end of the month.</summary>
	/// <value>The end in UTC, exclusive.</value>
	public required DateTimeOffset To { get; init; }

	/// <summary>Gets the size.</summary>
	/// <value>The bytes of the table with its indexes.</value>
	public required long SizeBytes { get; init; }

	/// <summary>Gets whether a hold in force overlaps the month.</summary>
	/// <value><see langword="true"/> when retention keeps the month.</value>
	public required bool IsHeld { get; init; }

	/// <summary>Gets whether the table is detached.</summary>
	/// <value><see langword="true"/> when its entries are not searchable.</value>
	public required bool IsDetached { get; init; }

	/// <summary>Gets whether a detach was started and not finished.</summary>
	/// <value><see langword="true"/> while the detach is pending.</value>
	public required bool IsDetachPending { get; init; }

	/// <summary>Gets whether the partition has both full-text search indexes.</summary>
	/// <value><see langword="false"/> for a detached table and until the indexes are built.</value>
	public required bool IsIndexed { get; init; }
}
