// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// What the client does when an audit sink cannot record an event: carry on without the record, or refuse to start the operation.
/// </summary>
/// <remarks>
/// <para>
/// Set by <see cref="NetTillerOptions.AuditFailureMode"/> for a credential domain. The sinks are shared by every domain of the container, so the same sink can serve a domain that fails open and one that fails closed.
/// </para>
/// <para>
/// A failing sink is one that throws, cancels itself, or has not answered within <see cref="NetTillerOptions.SessionCloseTimeout"/>.
/// </para>
/// </remarks>
public enum AuditFailureMode
{
	/// <summary>
	/// A sink that fails loses its event and nothing else: the failure is logged once (event 11000, the type of the exception, never its text) and the operation, its result and its exception reach the caller unchanged. This is the default.
	/// </summary>
	FailOpen = 0,

	/// <summary>
	/// The intent is recorded first. Before it opens anything, asks an approval hook or runs the operation, the client writes an <see cref="AuditOutcome.Started"/> event to every sink, and when one sink cannot record it the operation is
	/// refused with a <see cref="NetTillerException"/> whose message is fixed text, whose <see cref="NetTillerException.DeviceStateImpact"/> is <see cref="DeviceStateImpact.None"/> (nothing was opened or sent), and which is not retriable. The event that records
	/// how the operation ended is then written as it is when the audit fails open: best effort, a failure of the sink is logged and the result of the operation is not changed.
	/// </summary>
	/// <remarks>
	/// Two events are written for each operation, so this mode costs one more write of each sink. A request that a command policy refuses is not an operation of the pipeline and writes only its <see cref="AuditOutcome.Denied"/> event. A refused
	/// operation writes no event after the refusal: a sink that accepted the intent event of an operation that was refused because another sink failed holds an event with no end, which a consumer reads as an operation that did not run.
	/// </remarks>
	FailClosed = 1,
}
