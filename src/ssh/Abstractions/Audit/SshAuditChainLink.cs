// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Audit;

/// <summary>
/// The place of an event in a chain in which each event holds the digest of the one before it.
/// </summary>
/// <remarks>
/// <para>
/// The link of the newest event is the head of the chain; a head that was copied elsewhere shows that events after an
/// older state were removed. An instance is immutable and holds no secret.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshAuditChainLink
{
	/// <summary>Gets the sequence number.</summary>
	/// <value>Rises by 1 from one event of the chain to the next.</value>
	public required long Sequence { get; init; }

	/// <summary>Gets the digest of the event before this one.</summary>
	/// <value>Empty for the first event of a chain.</value>
	public required ReadOnlyMemory<byte> PreviousDigest { get; init; }

	/// <summary>Gets the digest of this event.</summary>
	/// <value>Taken over the event, its sequence number and <see cref="PreviousDigest"/>.</value>
	public required ReadOnlyMemory<byte> Digest { get; init; }
}
