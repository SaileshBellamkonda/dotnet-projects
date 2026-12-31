// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Api.Contracts;

/// <summary>The state of one monthly partition.</summary>
public sealed record LogPartitionResponse
{
	/// <summary>Gets the table name.</summary>
	public required string Name { get; init; }

	/// <summary>Gets the start of the month, inclusive.</summary>
	public required DateTimeOffset From { get; init; }

	/// <summary>Gets the end of the month, exclusive.</summary>
	public required DateTimeOffset To { get; init; }

	/// <summary>Gets the bytes of the table with its indexes.</summary>
	public required long SizeBytes { get; init; }

	/// <summary>Gets whether a hold in force overlaps the month.</summary>
	public required bool Held { get; init; }

	/// <summary>Gets whether the table is detached.</summary>
	public required bool Detached { get; init; }

	/// <summary>Gets whether a detach was started and not finished.</summary>
	public required bool DetachPending { get; init; }

	/// <summary>Gets whether the partition has both search indexes.</summary>
	public required bool Indexed { get; init; }
}
