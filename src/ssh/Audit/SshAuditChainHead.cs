// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Audit;

/// <summary>
/// The newest point of a chain.
/// </summary>
/// <remarks>
/// <para>
/// Keeping it apart from the stored events is the only way to see that the newest of them are gone.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed record SshAuditChainHead
{
	/// <summary>Gets the sequence number of the newest event.</summary>
	/// <value>1 or more.</value>
	public required long Sequence { get; init; }

	/// <summary>Gets the digest of the newest event.</summary>
	/// <value>32 bytes.</value>
	public required ReadOnlyMemory<byte> Digest { get; init; }
}
