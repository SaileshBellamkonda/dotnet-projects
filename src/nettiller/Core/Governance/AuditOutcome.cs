// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// How an operation that an <see cref="AuditEvent"/> records ended, or, for <see cref="Started"/>, that it is about to begin.
/// </summary>
/// <remarks>
/// A consumer treats a value it does not know as it would an unknown value: the members of this enumeration are added to over time.
/// </remarks>
public enum AuditOutcome
{
	/// <summary>The operation returned a result.</summary>
	Succeeded = 0,

	/// <summary>
	/// The operation ended with an exception: a failure of NetTiller (see <see cref="AuditEvent.FailureKind"/>), a refusal by a filter of a plugin, an exception of the operation, or a cancellation. A probe that finds the device
	/// unreachable is reported to its caller as data, but it is a failure of the operation and is recorded as one. A refusal by governance (a command policy, an approval hook or a session write gate) is <see cref="Denied"/>, not this.
	/// </summary>
	Failed = 1,

	/// <summary>
	/// Governance refused the operation: a command policy (<see cref="ICommandPolicy"/>), an approval hook (<see cref="IApprovalHook"/>) or a session write gate (<see cref="ISessionWriteGate"/>) said no, failed, or did not answer in time.
	/// </summary>
	/// <remarks>
	/// <para>
	/// One bucket for the three, so that a trail is read for refusals in one place; <see cref="AuditEvent.ReasonCode"/> says which control refused and why, and the event carries no command text and no free text. The refusals that are
	/// not decisions stay <see cref="Failed"/> with their classification: a connection guard that refuses a connect (an availability control), a failure of the device, a cancellation, and a refusal by a filter of a plugin.
	/// </para>
	/// <para>
	/// The event is written once for each denied call, whatever came of the call afterwards: a step of the product that catches the refusal of one write and goes on still leaves a <see cref="Denied"/> event, because a refusal
	/// happened. A refusal by a session write gate after a lease from <see cref="INetTillerDeviceClient.OpenAsync"/> was handed out is not audited: the event of the opening was written when the lease was returned.
	/// </para>
	/// </remarks>
	Denied = 2,

	/// <summary>
	/// The operation is about to begin. It is written when the audit fails closed (<see cref="AuditFailureMode.FailClosed"/>), once for each operation, before anything is opened or asked, and then the operation does not begin when it cannot be written.
	/// It is written for a stream in either mode; when the audit fails open, a stream goes on without it.
	/// </summary>
	/// <remarks>
	/// The event carries the fields that are known before the operation runs; <see cref="AuditEvent.Duration"/> is zero and <see cref="AuditEvent.FailureKind"/> is <see langword="null"/>. The event that records how the operation ended
	/// follows it, with a higher <see cref="AuditEvent.Sequence"/>; a trail that holds a <see cref="Started"/> event with no event after it for the same operation shows an operation that was interrupted, or one that was refused because the trail could not be written.
	/// </remarks>
	Started = 3,
}
