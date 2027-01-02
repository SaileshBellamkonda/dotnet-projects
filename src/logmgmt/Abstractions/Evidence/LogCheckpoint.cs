// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt.Evidence;

/// <summary>A signed record in the chain of checkpoints.</summary>
public sealed record LogCheckpoint
{
	/// <summary>Gets the position in the chain.</summary>
	/// <value>1 for the first checkpoint, without gaps.</value>
	public required long Sequence { get; init; }

	/// <summary>Gets what the checkpoint records.</summary>
	/// <value>The kind.</value>
	public required LogCheckpointKind Kind { get; init; }

	/// <summary>Gets the start of the window.</summary>
	/// <value>Inclusive; <see langword="null"/> for the first window and for a retirement.</value>
	public DateTimeOffset? From { get; init; }

	/// <summary>Gets the end of the window.</summary>
	/// <value>Exclusive; for a retirement the time it was made.</value>
	public required DateTimeOffset To { get; init; }

	/// <summary>Gets the partitions.</summary>
	/// <value>Those with rows, ordered by name.</value>
	public required IReadOnlyList<LogCheckpointPartition> Partitions { get; init; }

	/// <summary>Gets the hash of the previous checkpoint.</summary>
	/// <value>Lower case hexadecimal, or <see langword="null"/> for the first.</value>
	public string? PreviousHash { get; init; }

	/// <summary>Gets the version of the signed form.</summary>
	/// <value>The version.</value>
	public required int FormatVersion { get; init; }

	/// <summary>Gets the key that signed.</summary>
	/// <value>The SHA-256 of the public key, lower case hexadecimal.</value>
	public required string KeyId { get; init; }

	/// <summary>Gets the signature over the signed form.</summary>
	/// <value>Base 64.</value>
	public required string Signature { get; init; }
}
