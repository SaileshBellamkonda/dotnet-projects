// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Decides, for every attempt to connect to a device, whether the attempt may be made, and learns how it ended: the plug-in point for a rate limit, a circuit breaker and a lockout guard.
/// </summary>
/// <remarks>
/// <para>
/// Register a guard with <c>AddConnectionGuard</c> on the governance builder (<see cref="GovernanceBuilderExtensions"/>); it is opt-in, and a container without one asks nothing. A guard is a singleton shared by every
/// credential domain and by all callers, so it must be safe for concurrent calls, and it keeps its state by device and credential domain itself: <see cref="ConnectionAttempt.Operation"/> says which.
/// </para>
/// <para>
/// <b>Where it is asked.</b> The client asks the guards at the places where it opens a connection, after it has taken the lease of the device and before the transport is created: the connect of every call (commands,
/// configuration, reads, caller-defined operations, detections, probes and the sessions that a caller holds open), the shell of a file transfer and the connection that carries its bytes. Each attempt is asked once, so with the connect
/// retry on a guard is asked again before every repeat and sees the failure of the earlier attempt through <see cref="ObserveAsync"/>. The guard is placed in the client and not in the session factory, so it also guards a
/// factory that the application replaced and a factory of a test; a session that a caller builds by hand is not a connect of the client and is not guarded. A session that the pool hands out again is not a connect either.
/// </para>
/// <para>
/// <b>Several guards.</b> They are asked in registration order, all must allow, and the first refusal stops the chain: the guards after it are not asked. <see cref="ObserveAsync"/> goes to exactly the guards that allowed the
/// attempt, once each, whatever became of it, so a guard that reserved something for the attempt (a token, the single probe of a half-open breaker) can always give it back.
/// </para>
/// <para>
/// <b>Fail closed.</b> A guard that throws, or answers <see langword="null"/>, refuses the attempt with the reason code <c>guard.failed</c> and <see cref="ConnectionRefusal.Busy"/>; what it threw is neither in the message
/// nor chained. The cancellation of the caller is never a refusal: it reaches the caller as the <see cref="OperationCanceledException"/> it is. A refusal reaches the caller as an exception of NetTiller with fixed text that holds
/// the reason code and nothing else, and no transport is created: a <see cref="DeviceBusyException"/> for <see cref="ConnectionRefusal.Busy"/>, a <see cref="DeviceAuthenticationException"/> with the failure kind
/// <see cref="NetTillerFailureKind.LockoutGuard"/> for <see cref="ConnectionRefusal.LockedOut"/>. Neither is repeated by the connect retry. A probe of a device (<see cref="INetTillerClient.TestConnectionAsync"/>)
/// reports a refusal as data, like any other failure to connect.
/// </para>
/// <para>
/// A guard must be quick and must not block its calling thread: it holds a slot of the device while it decides. It receives a fingerprint of credentials and must not log it. The wait for a decision ends at the
/// cancellation of the caller even when the guard does not observe its token (the guard is abandoned, and a failure it ends with later is read and dropped), but the engine sets no time bound unless the host asks for one
/// (<see cref="NetTillerOptions.GovernanceCallTimeout"/>, off by default): a guard that hangs while the caller never cancels holds the attempt and the slot, so a guard that calls another service bounds that call itself. With the option set, a
/// guard that has not answered at the bound is abandoned and refuses the attempt with the reason code
/// <c>governance.timeout</c>; the timer is armed immediately before the guard is called, so a guard that blocks its
/// calling thread cannot be abandoned while it blocks, and the bound does not bound <see cref="ObserveAsync"/>, which
/// keeps its own bound.
/// </para>
/// <para>
/// A guard answers with a decision. A guard that throws, or answers nothing, is refused by the engine with the reason code <c>guard.failed</c> as a safety net, not as a way to refuse: a guard that means to refuse returns <see cref="ConnectionGuardDecision.Deny"/>.
/// </para>
/// <para>
/// <b>Checking a guard.</b> The connection guard scenarios of <c>NetTiller.TestKit</c> (<c>ConnectionGuardContractScenarios</c>, run by deriving <c>ConnectionGuardContractTests</c> and supplying an <c>IConnectionGuardContractHarness</c>) check the contract above for any
/// implementation: a guard that passes them keeps it.
/// </para>
/// </remarks>
/// <seealso cref="ConnectionAttempt"/>
/// <seealso cref="ConnectionGuardDecision"/>
public interface IConnectionGuard
{
	/// <summary>Decides whether an attempt to connect may be made.</summary>
	/// <param name="attempt">The attempt. The same instance goes to every guard of the chain.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the decision, with a reason code from the grammar of <see cref="ConnectionGuardDecision"/>. A <see langword="null"/> decision is a refusal.</returns>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken);

	/// <summary>Tells the guard how an attempt that it allowed ended.</summary>
	/// <param name="attempt">The attempt that was passed to <see cref="EvaluateAsync"/>.</param>
	/// <param name="outcome">How the attempt ended: a connection, a failure with its category, a cancellation, or an attempt that was never made because a later guard refused it.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the guard has recorded the outcome.</returns>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and takes no <see cref="CancellationToken"/>, on purpose: it also reports a cancellation, and it must run to the end after the caller has canceled, because a guard that missed it would keep
	/// whatever it reserved for the attempt. It is called exactly once for every guard that allowed the attempt. The guards of a chain are told together, and the client waits for all of them at most as long as <see cref="NetTillerOptions.SessionCloseTimeout"/>, in total and not for each.
	/// </para>
	/// <para>
	/// It must not throw. A guard that throws, or does not answer in time, is logged once as a warning with the type of the exception and never its text; the outcome of the attempt, the session that was opened and the
	/// exception that is on its way to the caller are not changed.
	/// </para>
	/// </remarks>
	ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome);
}
