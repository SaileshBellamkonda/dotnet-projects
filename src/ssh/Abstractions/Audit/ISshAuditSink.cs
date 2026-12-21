// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Audit;

/// <summary>
/// Takes audit events, for a log, a collector or a store of its own.
/// </summary>
/// <remarks>
/// <para>
/// The caller awaits <see cref="WriteAsync"/> before it carries out what the event reports, where that can still be
/// refused. A sink that throws makes the caller refuse it. A sink that is slow holds that caller up, so one that does
/// input or output queues the event and returns. The audit library puts a bounded queue in front of each sink added to
/// it, so that a slow sink delays no session while its queue has room, and its configured policy turns a sink that
/// fails, or a full queue, into a refusal or into a counted loss.
/// </para>
/// <para>
/// <see cref="WriteAsync"/> can be called from several threads at once. The audit library calls each sink added to it
/// one event at a time, in the order of the sequence numbers.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshAuditSink
{
	/// <summary>Takes one event.</summary>
	/// <param name="auditEvent">The event. It does not change and can be kept.</param>
	/// <param name="chain">
	/// The place of the event in a tamper-evident chain, which a sink that stores or sends events keeps with it.
	/// <see langword="null"/> when no chain is kept.
	/// </param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the sink has taken responsibility for the event.</returns>
	ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default);
}
