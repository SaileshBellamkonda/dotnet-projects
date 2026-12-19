// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.ExceptionServices;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// The guards of the container as the client runs them around one attempt to connect: it asks them in registration order, makes the attempt only when all allow, and tells the guards that allowed it how it ended.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why not one composed guard.</b> A write gate is asked and forgotten, so the container hands the sessions one composite gate. A guard also learns from the outcome, and only the guards that allowed an attempt
/// may be told about it, so the state of one attempt (who allowed it) lives here, for the length of the attempt, and nowhere else.
/// </para>
/// <para>
/// <b>The order of an attempt.</b> (1) Each guard is asked in registration order through <see cref="AskAsync(IConnectionGuard, ConnectionAttempt, CallBound?, CancellationToken)"/>, which fails closed: a guard that throws or answers nothing refuses with <see cref="FAILED_CODE"/>, and the
/// cancellation of the caller passes on as a cancellation. (2) The first refusal stops the chain, the guards that had allowed the attempt are told <see cref="ConnectionAttemptResult.NotAttempted"/> (or
/// <see cref="ConnectionAttemptResult.Cancelled"/> when the caller canceled), and <see cref="Refusal"/> builds the exception, so no transport is created. (3) Otherwise the connect runs, and every guard that allowed the attempt is told
/// how it ended. The exception of a failed connect and the session of a successful one leave unchanged whatever the guards do.
/// </para>
/// <para>
/// <b>Telling the guards.</b> A guard is told once, and never with the token of the caller, because a cancellation must reach it too. The guards are started in registration order and awaited together under one bound, the limit
/// the client gives (the close timeout of the sessions, as for the sinks of the audit filter), so that several slow guards cost the bound once and not once each: a guard that throws, is canceled, or has not answered at the bound is
/// logged once (the type of the exception, never its text) and the attempt goes on; its late failure is read and dropped. A guard that answers at once costs no timer.
/// </para>
/// <para>
/// <b>A guard that hangs.</b> The wait for the decision of a guard ends at the cancellation of the caller even when the guard ignores its token (see <see cref="AbandonableCalls"/>); a guard that hangs while the caller does not
/// cancel still holds the attempt, and with it the lease, unless the host asked for a time bound on a decision (<see cref="NetTillerOptions.GovernanceCallTimeout"/>). With the bound, a guard that has not answered when it has passed is
/// abandoned and refuses the attempt with <see cref="TIMED_OUT_CODE"/> (a <see cref="DeviceBusyException"/>, audited as a failure like every other refusal by a guard), the guards that had allowed the attempt are told that it was not made, and the
/// lease is released as for any refusal. The timer of the bound is armed immediately before the guard is called, so a guard that blocks its calling thread cannot be abandoned while it blocks, and the bound is not the bound of telling a guard how an attempt ended, which stays the close timeout.
/// </para>
/// </remarks>
internal sealed partial class ConnectionGuardChain
{
	/// <summary>The reason code of a guard that threw or answered nothing.</summary>
	internal const string FAILED_CODE = "guard.failed";

	/// <summary>The most exceptions of one chain that are searched for a refusal by the device.</summary>
	private const int MAX_CHAIN_LENGTH = 64;

	/// <summary>The reason code of a guard that did not answer within the time bound; it is <see cref="ReasonCodes.TIMED_OUT_CODE"/>, the code of a session write gate that ran out of time as well.</summary>
	internal const string TIMED_OUT_CODE = ReasonCodes.TIMED_OUT_CODE;

	private static readonly ConnectionGuardDecision _failed = ConnectionGuardDecision.Deny(FAILED_CODE);

	private static readonly ConnectionGuardDecision _timedOut = ConnectionGuardDecision.Deny(TIMED_OUT_CODE);

	private static readonly ConnectionAttemptOutcome _connected = new() { Result = ConnectionAttemptResult.Connected };

	private static readonly ConnectionAttemptOutcome _notAttempted = new() { Result = ConnectionAttemptResult.NotAttempted };

	private static readonly ConnectionAttemptOutcome _cancelled = new() { Result = ConnectionAttemptResult.Cancelled };

	private readonly IConnectionGuard[] _guards;

	private readonly TimeProvider _timeProvider;

	private readonly TimeSpan _limit;

	private readonly CallBound? _decisionBound;

	private readonly ILogger _logger;

	private readonly IFailureClassifier? _classifier;

	/// <summary>Initializes a new instance of the <see cref="ConnectionGuardChain"/> class.</summary>
	/// <param name="guards">The guards, in registration order.</param>
	/// <param name="timeProvider">The clock of the bound on telling a guard.</param>
	/// <param name="limit">The close timeout of the sessions, which is the bound on telling a guard how an attempt ended.</param>
	/// <param name="logger">The logger that reports a guard that failed to learn, or <see langword="null"/> for none.</param>
	/// <param name="classifier">The classifiers of failures of the container, which give an outcome the category of a failure that is not an exception of NetTiller, or <see langword="null"/> for none.</param>
	/// <param name="decisionLimit">The time bound on each decision of a guard (<see cref="NetTillerOptions.GovernanceCallTimeout"/>), or <see langword="null"/> for none.</param>
	/// <exception cref="ArgumentNullException"><paramref name="guards"/> or <paramref name="timeProvider"/> is <see langword="null"/>, or <paramref name="guards"/> holds a <see langword="null"/> guard.</exception>
	internal ConnectionGuardChain(IEnumerable<IConnectionGuard> guards, TimeProvider timeProvider, TimeSpan limit, ILogger? logger = null, IFailureClassifier? classifier = null, TimeSpan? decisionLimit = null)
	{
		ArgumentNullException.ThrowIfNull(guards);
		ArgumentNullException.ThrowIfNull(timeProvider);

		_guards = [.. guards];
		foreach (IConnectionGuard guard in _guards)
		{
			ArgumentNullException.ThrowIfNull(guard);
		}

		_timeProvider = timeProvider;
		_limit = SessionTranscriptRecorder.LimitOf(limit);
		_logger = logger ?? NullLogger.Instance;
		_classifier = classifier;
		_decisionBound = CallBound.Of(decisionLimit, timeProvider, logger);
	}

	/// <summary>Runs one attempt to connect under the guards.</summary>
	/// <typeparam name="T">What the connect returns: a session, or the connection of a file channel.</typeparam>
	/// <param name="attempt">The attempt, which the guards are given.</param>
	/// <param name="connect">Makes the connection; it is called only when every guard allowed the attempt.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while the guards decide and the connection is made.</param>
	/// <returns>A task that returns what <paramref name="connect"/> returned.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="attempt"/> or <paramref name="connect"/> is <see langword="null"/>.</exception>
	/// <exception cref="DeviceBusyException">A guard refused the attempt with <see cref="ConnectionRefusal.Busy"/>, or failed.</exception>
	/// <exception cref="DeviceAuthenticationException">A guard refused the attempt with <see cref="ConnectionRefusal.LockedOut"/>.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter. Whatever <paramref name="connect"/> throws is thrown as it is.</para>
	/// </remarks>
	internal Task<T> ConnectAsync<T>(ConnectionAttempt attempt, Func<CancellationToken, Task<T>> connect, CancellationToken cancellationToken) => ConnectAsync(attempt, connect, successCounts: true, cancellationToken);

	/// <summary>Runs one attempt to connect under the guards, and says whether a success of it counts.</summary>
	/// <typeparam name="T">What the connect returns: a session, or the connection of a file channel.</typeparam>
	/// <param name="attempt">The attempt, which the guards are given.</param>
	/// <param name="connect">Makes the connection; it is called only when every guard allowed the attempt.</param>
	/// <param name="successCounts"><see langword="false"/> to tell the guards that a connect that succeeded was not an attempt (<see cref="ConnectionAttemptResult.NotAttempted"/>), for a connect that contacts nothing.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while the guards decide and the connection is made.</param>
	/// <returns>A task that returns what <paramref name="connect"/> returned.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="attempt"/> or <paramref name="connect"/> is <see langword="null"/>.</exception>
	/// <exception cref="DeviceBusyException">A guard refused the attempt with <see cref="ConnectionRefusal.Busy"/>, or failed.</exception>
	/// <exception cref="DeviceAuthenticationException">A guard refused the attempt with <see cref="ConnectionRefusal.LockedOut"/>.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter. Whatever <paramref name="connect"/> throws is thrown as it is.</para>
	/// </remarks>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The exception of the connect is captured, the guards are told how the attempt ended, and the exception is rethrown with its original stack.")]
	internal async Task<T> ConnectAsync<T>(ConnectionAttempt attempt, Func<CancellationToken, Task<T>> connect, bool successCounts, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(attempt);
		ArgumentNullException.ThrowIfNull(connect);

		List<IConnectionGuard> admitted = new(_guards.Length);
		foreach (IConnectionGuard guard in _guards)
		{
			ConnectionGuardDecision? decision = null;
			ExceptionDispatchInfo? cancellation = null;
			try
			{
				decision = await AskAsync(guard, attempt, _decisionBound, cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException ex)
			{
				cancellation = ExceptionDispatchInfo.Capture(ex);
			}

			if (cancellation is not null)
			{
				await ObserveAsync(admitted, attempt, _cancelled).ConfigureAwait(false);
				cancellation.Throw();
			}

			if (!decision!.Allowed)
			{
				await ObserveAsync(admitted, attempt, _notAttempted).ConfigureAwait(false);
				throw Refusal(decision);
			}

			admitted.Add(guard);
		}

		T? connection = default;
		ExceptionDispatchInfo? failure = null;
		try
		{
			connection = await connect(cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex)
		{
			failure = ExceptionDispatchInfo.Capture(ex);
		}

		if (failure is not null)
		{
			await ObserveAsync(admitted, attempt, OutcomeOf(failure.SourceException, cancellationToken)).ConfigureAwait(false);
			failure.Throw();
		}

		await ObserveAsync(admitted, attempt, successCounts ? _connected : _notAttempted).ConfigureAwait(false);
		return connection!;
	}

	/// <summary>Asks a guard about an attempt, and turns a guard that fails into a refusal.</summary>
	/// <param name="guard">The guard.</param>
	/// <param name="attempt">The attempt.</param>
	/// <param name="cancellationToken">The token of the caller, which the guard observes.</param>
	/// <returns>A task that returns the decision of the guard, or a refusal with <see cref="FAILED_CODE"/> when the guard threw or answered nothing.</returns>
	/// <exception cref="OperationCanceledException">The caller canceled while the guard was asked.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter; the wait ends at that cancellation even when the guard does not observe the token. What a guard threw is neither
	/// in the message of the refusal nor chained, because it may quote the device or a credential. A fatal <see cref="OutOfMemoryException"/> is not caught. An <see cref="OperationCanceledException"/> that is thrown while the token
	/// of the caller is canceled is the caller's cancellation and is passed on; a guard that cancels itself while the caller has not is a guard that failed, and refuses.
	/// </para>
	/// </remarks>
	internal static ValueTask<ConnectionGuardDecision> AskAsync(IConnectionGuard guard, ConnectionAttempt attempt, CancellationToken cancellationToken) => AskAsync(guard, attempt, bound: null, cancellationToken);

	/// <summary>Asks a guard about an attempt under a time bound, and turns a guard that fails, or does not answer in time, into a refusal.</summary>
	/// <param name="guard">The guard.</param>
	/// <param name="attempt">The attempt.</param>
	/// <param name="bound">The time bound, or <see langword="null"/> for none, which asks as <see cref="AskAsync(IConnectionGuard, ConnectionAttempt, CancellationToken)"/> does.</param>
	/// <param name="cancellationToken">The token of the caller, which the guard observes.</param>
	/// <returns>A task that returns the decision of the guard; a refusal with <see cref="FAILED_CODE"/> when the guard threw or answered nothing; a refusal with <see cref="TIMED_OUT_CODE"/> when it had not answered at the bound.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="guard"/> or <paramref name="attempt"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">The caller canceled while the guard was asked; the cancellation wins over the bound.</exception>
	/// <remarks>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter; the wait ends at that cancellation even when the guard does not observe the token.</remarks>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever a guard throws is a failure of the guard, which refuses the attempt; its text may quote the device and is never passed on.")]
	internal static async ValueTask<ConnectionGuardDecision> AskAsync(IConnectionGuard guard, ConnectionAttempt attempt, CallBound? bound, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(guard);
		ArgumentNullException.ThrowIfNull(attempt);

		try
		{
			if (bound is null)
			{
				return await AbandonableCalls.WaitAsync(guard.EvaluateAsync(attempt, cancellationToken), cancellationToken).ConfigureAwait(false) ?? _failed;
			}

			// The delegate is static and the state is a tuple, so the question allocates no closure.
			(bool expired, ConnectionGuardDecision? decision) = await AbandonableCalls.WaitAsync((guard, attempt), static (state, token) => state.guard.EvaluateAsync(state.attempt, token), bound, AbandonableCalls.GUARD, cancellationToken).ConfigureAwait(false);
			return expired ? _timedOut : decision ?? _failed;
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			return _failed;
		}
	}

	/// <summary>Creates the exception for a refused attempt.</summary>
	/// <param name="decision">The refusal.</param>
	/// <returns>
	/// The exception, not yet thrown: a <see cref="DeviceAuthenticationException"/> whose failure kind is <see cref="NetTillerFailureKind.LockoutGuard"/> for <see cref="ConnectionRefusal.LockedOut"/> (the device was not
	/// contacted, so it is not a refusal by the device), otherwise a <see cref="DeviceBusyException"/>. The message is fixed text that holds the reason code of <paramref name="decision"/> and nothing else: neither the host, the
	/// user name nor a secret.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="decision"/> is <see langword="null"/>.</exception>
	internal static NetTillerException Refusal(ConnectionGuardDecision decision)
	{
		ArgumentNullException.ThrowIfNull(decision);

		return decision.Refusal is ConnectionRefusal.LockedOut
			? new DeviceAuthenticationException($"The connection was refused by a connection guard to protect the account from a lockout (reason code: {decision.ReasonCode}). The device was not contacted.") { FailureKind = NetTillerFailureKind.LockoutGuard }
			: new DeviceBusyException($"The connection was refused by a connection guard (reason code: {decision.ReasonCode}). No connection was opened to the device.");
	}

	/// <summary>Logs that a guard failed to record the outcome of an attempt.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="exceptionType">The sanitized type name of the exception; its message is never logged.</param>
	[LoggerMessage(NetTillerLogEvents.Governance.CONNECTION_GUARD_OBSERVE_FAILED, LogLevel.Warning, "A connection guard failed to record the outcome of an attempt, and the attempt went on. ExceptionType={ExceptionType}.", EventName = "ConnectionGuardObserveFailed")]
	internal static partial void ObserveFailed(ILogger logger, string exceptionType);

	/// <summary>Describes how a connect that failed ended.</summary>
	/// <param name="exception">The exception of the connect.</param>
	/// <param name="cancellationToken">The token of the caller.</param>
	/// <returns>A cancellation when the caller canceled, otherwise a failure with the category of the exception, when it has one, and whether the device refused the credentials.</returns>
	private ConnectionAttemptOutcome OutcomeOf(Exception exception, CancellationToken cancellationToken)
	{
		if (exception is OperationCanceledException && cancellationToken.IsCancellationRequested)
		{
			return _cancelled;
		}

		DeviceFailureDiagnostic diagnostic = DeviceExceptionSanitizer.Describe(exception, _classifier);
		return new ConnectionAttemptOutcome
		{
			Result = ConnectionAttemptResult.Failed,
			FailureKind = diagnostic.IsClassified ? diagnostic.FailureKind : null,
			IsDeviceRefusal = IsDeviceRefusal(exception),
		};
	}

	/// <summary>Gets whether the device refused the credentials: a <see cref="DeviceAuthenticationException"/> that says so is the exception or one it wraps.</summary>
	/// <param name="exception">The exception of the connect.</param>
	/// <returns><see langword="true"/> for a refusal by the device. The search is bounded, so a cyclic chain cannot hang it.</returns>
	private static bool IsDeviceRefusal(Exception exception)
	{
		Exception? current = exception;
		for (int depth = 0; current is not null && depth < MAX_CHAIN_LENGTH; depth++)
		{
			if (current is DeviceAuthenticationException { IsDeviceRefusal: true })
			{
				return true;
			}

			current = current.InnerException;
		}

		return false;
	}

	/// <summary>Tells the guards that allowed an attempt how it ended. It never throws: the result of the attempt is not the guards' to change.</summary>
	/// <param name="admitted">The guards that allowed the attempt, in registration order.</param>
	/// <param name="attempt">The attempt.</param>
	/// <param name="outcome">How it ended.</param>
	/// <returns>A task that completes when every guard has answered or the bound has passed. The guards are started in
	/// registration order and waited for together: the bound runs from the start of the first call and is shared, so the
	/// wait is never longer than the bound, whatever the number of guards.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever a guard throws is a failure of the guard, which never changes the result of the attempt; its text is not passed on.")]
	private async ValueTask ObserveAsync(List<IConnectionGuard> admitted, ConnectionAttempt attempt, ConnectionAttemptOutcome outcome)
	{
		if (admitted.Count == 0)
		{
			return;
		}

		// Every guard is started before any is waited for, so that a slow guard does not delay the start of the next one, and the bound is one deadline for all of them, as for the sinks of the audit filter.
		long start = _timeProvider.GetTimestamp();
		Task<Exception?>[] observing = new Task<Exception?>[admitted.Count];
		for (int index = 0; index < observing.Length; index++)
		{
			observing[index] = StartObserve(admitted[index], attempt, outcome);
		}

		foreach (Task<Exception?> task in observing)
		{
			if (!task.IsCompleted)
			{
				// A guard that answered at once is already complete, and waiting for it starts no timer. What is left of the bound may be nothing: a guard that has not answered by then is timed out without waiting.
				TimeSpan remaining = _limit - _timeProvider.GetElapsedTime(start);
				try
				{
					await task.WaitAsync(remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero, _timeProvider).ConfigureAwait(false);
				}
				catch (TimeoutException)
				{
					// The wait is the only thing that can throw it: the task of a guard returns its failure as a value, so an abandoned guard that fails later is read and dropped by the task itself.
					ObserveFailed(_logger, nameof(TimeoutException));
					continue;
				}
			}

			Exception? failure = await task.ConfigureAwait(false);
			if (failure is not null)
			{
				ObserveFailed(_logger, DeviceExceptionSanitizer.Describe(failure).ExceptionType);
			}
		}
	}

	/// <summary>Tells one guard how an attempt ended and returns what the guard threw, or <see langword="null"/>: the task never faults, so a guard that is abandoned at the bound and fails later leaves nothing unobserved.</summary>
	/// <param name="guard">The guard.</param>
	/// <param name="attempt">The attempt.</param>
	/// <param name="outcome">How it ended.</param>
	/// <returns>A task that returns the failure of the guard, or <see langword="null"/> when it learned the outcome.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever a guard throws is a failure of the guard, which never changes the result of the attempt; its text is not passed on.")]
	private static async Task<Exception?> StartObserve(IConnectionGuard guard, ConnectionAttempt attempt, ConnectionAttemptOutcome outcome)
	{
		try
		{
			await guard.ObserveAsync(attempt, outcome).ConfigureAwait(false);
			return null;
		}
		catch (Exception ex)
		{
			return ex;
		}
	}
}
