// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Receives the <see cref="AuditEvent"/> of every operation of the client: the plug-in point for an audit trail in a log, a database or a message queue.
/// </summary>
/// <remarks>
/// <para>
/// Register a sink with <c>AddAuditSink</c> on the builder (<see cref="GovernanceBuilderExtensions"/>). A sink is a singleton shared by every credential domain and by all callers, so it must be safe for concurrent calls;
/// the domain of an event is in <see cref="AuditEvent.CredentialDomain"/>. Every sink gets every event, in registration order.
/// </para>
/// <para>
/// <b>What the event holds.</b> The event has no free text: no command, no output, no message of an exception, no secret (see <see cref="AuditEvent"/>), so a sink needs no scrubbing and a consumer's sink cannot leak what it
/// was never given.
/// </para>
/// <para>
/// <b>Which events.</b> An operation writes one event when it ends (<see cref="AuditOutcome.Succeeded"/> or <see cref="AuditOutcome.Failed"/>). A call that governance refused (a command policy, an approval hook or a session write gate)
/// writes one <see cref="AuditOutcome.Denied"/> event with the reason code, and a request that a command policy refuses never enters the pipeline but is still written. A domain whose audit fails closed
/// (<see cref="AuditFailureMode.FailClosed"/>) writes an <see cref="AuditOutcome.Started"/> event for each operation first, and does not start the operation when a sink cannot record it. <see cref="AuditEvent.Sequence"/> numbers the events of a container;
/// the sinks are called concurrently, so a sink that needs the order sorts by it.
/// </para>
/// <para>
/// <b>Contract.</b> An audit record is best effort and never part of the result of an operation: <see cref="WriteAsync"/> is called after the operation has ended, on every path, and whatever it does (it throws, it is cancelled,
/// it never returns) changes neither the result nor the exception of the operation. The one exception is the <see cref="AuditOutcome.Started"/> event of a domain that fails closed, which is written before the operation: when a sink
/// cannot record it, the operation is refused (see <see cref="AuditFailureMode"/>). A sink that throws or is canceled is logged once as a Warning (event 11000, the type of the exception, never its text) and its event is
/// dropped; the other sinks still get theirs. A sink that has not returned its task when <see cref="NetTillerOptions.SessionCloseTimeout"/> has passed is not waited for any more, and the token it was given is canceled at that
/// moment. The bound counts from the moment the sink has returned its task: a sink that blocks its calling thread before it returns it (a blocking call, sync-over-async) cannot be interrupted, and holds the operation for as long
/// as it blocks. A sink that cannot keep up must queue the event and return, or drop it, instead of making the operation wait.
/// </para>
/// </remarks>
public interface IAuditSink
{
	/// <summary>Writes the audit event of one operation.</summary>
	/// <param name="auditEvent">The event.</param>
	/// <param name="cancellationToken">A token that is canceled when the sink has used up its time. It is not the token of the caller of the operation: an operation that the caller canceled is audited too.</param>
	/// <returns>A task that completes when the event was accepted (or dropped).</returns>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	ValueTask WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default);
}
