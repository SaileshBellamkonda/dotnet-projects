// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Audit;

/// <summary>
/// What a check of a chain found.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed record SshAuditVerification
{
	/// <summary>Gets the first fault.</summary>
	/// <value><see cref="SshAuditChainFault.None"/> when the chain holds.</value>
	public required SshAuditChainFault Fault { get; init; }

	/// <summary>Gets where the first broken event is among the ones checked.</summary>
	/// <value>
	/// Counted from 1 among those; <see langword="null"/> without a fault, when the fault is a missing tail and when the
	/// head names the link the check started after.
	/// </value>
	public int? Position { get; init; }

	/// <summary>Gets the sequence number the first broken event carries.</summary>
	/// <value><see langword="null"/> without a fault or when the fault is a missing tail.</value>
	public long? Sequence { get; init; }

	/// <summary>Gets the sequence number of the last event before the fault.</summary>
	/// <value>
	/// That of the last event when nothing is wrong. That of the link started after, or 0 without one, when the first
	/// event is broken, when none was given and when the events do not lead to the head, which leaves none of them vouched
	/// for.
	/// </value>
	public required long LastIntactSequence { get; init; }
}
