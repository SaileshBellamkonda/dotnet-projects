// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Audit;

/// <summary>
/// A point of a chain, by the number and the digest of one event: the newest, or one a check starts after.
/// </summary>
/// <remarks>
/// <para>
/// Keeping the newest one apart from the stored events is the only way to see that the newest of them are gone. It
/// carries no signature: whoever relies on it has to keep it, or sign it, where the store's writers cannot.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed record SshAuditChainHead
{
	/// <summary>Gets the sequence number of the event.</summary>
	/// <value>1 or more.</value>
	public required long Sequence { get; init; }

	/// <summary>Gets the digest of the event.</summary>
	/// <value>32 bytes.</value>
	public required ReadOnlyMemory<byte> Digest { get; init; }
}
