// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Audit;

/// <summary>
/// Where the SSH libraries, their plug-ins and an application hand audit events.
/// </summary>
/// <remarks>
/// <para>
/// With the audit library this is its trail, which chains the events and queues them for every sink. Without it the
/// events go straight to the sinks that are registered. A recorder gives each event its sequence number.
/// </para>
/// <para>
/// An implementation can be called from several threads at once and does not throw for a sink that fails.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshAuditRecorder
{
	/// <summary>Records an event.</summary>
	/// <param name="auditEvent">The event. The recorder gives it its sequence number.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns <see langword="false"/> when the operation the event belongs to is
	/// to be refused, because the event cannot be taken.
	/// </returns>
	ValueTask<bool> RecordAsync(SshAuditEvent auditEvent, CancellationToken cancellationToken = default);
}
