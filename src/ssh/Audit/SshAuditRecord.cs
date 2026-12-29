// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Audit;

/// <summary>
/// An event with its place in the chain, as a sink that stores events keeps it.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
/// <param name="Event">The event, its sequence number set.</param>
/// <param name="Chain">The digests of the event and of the one before it.</param>
public sealed record SshAuditRecord(SshAuditEvent Event, SshAuditChainLink Chain);
