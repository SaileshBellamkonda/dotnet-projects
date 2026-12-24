// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Audit;

/// <summary>
/// The settings of the audit trail.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshAuditOptions
{
	/// <summary>Gets or sets how many events one sink can be behind.</summary>
	/// <value>
	/// 10000 by default. It counts the events a sink was handed and has not yet taken, the one being written included.
	/// </value>
	// Gap OPS-G11.
	public int QueueCapacity { get; set; } = 10_000;

	/// <summary>Gets or sets what happens when a sink fails or its queue is full.</summary>
	/// <value><see cref="SshAuditFailurePolicy.Refuse"/> by default. The loss is counted either way.</value>
	public SshAuditFailurePolicy FailurePolicy { get; set; }

	/// <summary>Gets the kinds of event that are not recorded.</summary>
	/// <value>
	/// Empty by default. Values of <see cref="SshAuditEventTypes"/> or <c>name@domain</c>, compared ordinally. An event
	/// left out takes no sequence number and is not part of the chain.
	/// <see cref="SshAuditEventTypes.ADMINISTRATION"/> and <see cref="SshAuditEventTypes.AUTHENTICATION"/> cannot be left
	/// out: the trail refuses them, and so does the start of a client or a server.
	/// </value>
	public ICollection<string> ExcludedEventTypes { get; } = new HashSet<string>(StringComparer.Ordinal);

	/// <summary>Gets or sets the head the chain goes on from, as kept from an earlier run.</summary>
	/// <value>
	/// <see langword="null"/> starts a new chain at sequence number 1. Give the newest point the store holds: going on
	/// from an older one numbers two events alike, which a check of the chain reports.
	/// </value>
	public SshAuditChainHead? ResumeFrom { get; set; }
}
