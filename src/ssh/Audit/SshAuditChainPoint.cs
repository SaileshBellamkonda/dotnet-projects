// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Audit;

/// <summary>
/// The place of one event in a chain without the event, as an export carries it.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
/// <param name="Sequence">The sequence number.</param>
/// <param name="PreviousDigest">The digest of the event before; empty for the first.</param>
/// <param name="Digest">The digest of the event.</param>
public sealed record SshAuditChainPoint(long Sequence, ReadOnlyMemory<byte> PreviousDigest, ReadOnlyMemory<byte> Digest);
