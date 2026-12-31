// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Retention;

/// <summary>One step that retention took with a monthly partition. A stored entry cannot be changed.</summary>
public sealed record LogPartitionHistoryEntry
{
	/// <summary>Gets the table name.</summary>
	/// <value>The name, <c>logs_yyyy_mm</c>.</value>
	public required string PartitionName { get; init; }

	/// <summary>Gets the start of the month.</summary>
	/// <value>The start in UTC, inclusive.</value>
	public required DateTimeOffset From { get; init; }

	/// <summary>Gets the end of the month.</summary>
	/// <value>The end in UTC, exclusive.</value>
	public required DateTimeOffset To { get; init; }

	/// <summary>Gets the step.</summary>
	/// <value>What was done.</value>
	public required LogPartitionAction Action { get; init; }

	/// <summary>Gets when it was done.</summary>
	/// <value>The time.</value>
	public required DateTimeOffset At { get; init; }

	/// <summary>Gets who did it.</summary>
	/// <value>The actor.</value>
	public required string Actor { get; init; }
}
