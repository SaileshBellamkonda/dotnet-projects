// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Evidence;

/// <summary>What a checkpoint says about one monthly partition.</summary>
public sealed record LogCheckpointPartition
{
	/// <summary>Gets the table name.</summary>
	/// <value>The name, <c>logs_yyyy_mm</c>.</value>
	public required string Name { get; init; }

	/// <summary>Gets the number of rows.</summary>
	/// <value>For a window the rows that arrived in it; for a retirement all rows of the month.</value>
	public required long Rows { get; init; }

	/// <summary>Gets the SHA-256 of the rows.</summary>
	/// <value>Lower case hexadecimal, or <see langword="null"/> for a retirement.</value>
	public string? Hash { get; init; }

	/// <summary>Gets the rows that checkpoints covered at a retirement.</summary>
	/// <value>0 for a window.</value>
	public long CoveredRows { get; init; }

	/// <summary>Gets the checkpoints whose rows differed at a retirement.</summary>
	/// <value>Sequence numbers; empty for a window.</value>
	public IReadOnlyList<long> DifferingWindows { get; init; } = [];
}
