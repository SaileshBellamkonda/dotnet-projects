// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <content>The chain of guards: the order, the first refusal, a guard that fails, what a guard is told about each ending, and a guard that cannot learn.</content>
public sealed partial class ConnectionGuardTests
{
	#region Several guards

	/// <summary>
	/// Verifies that several guards are asked in registration order, that all must allow, and that each is told how the attempt ended, in registration order.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SeveralGuards_AreAskedInRegistrationOrder_AndAllAreToldTheOutcome()
	{
		// Arrange
		EventLog events = new();
		RecordingGuard first = new("first", events);
		RecordingGuard second = new("second", events);
		RecordingGuard third = new("third", events);
		using ClientRig rig = new(eventLog: events, connectionGuards: [first, second, third]);

		// Act
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal(
			["first:evaluate", "second:evaluate", "third:evaluate", "first:observe:Connected", "second:observe:Connected", "third:observe:Connected"],
			rig.Events.Events.Where(static entry => !entry.StartsWith("lease:", StringComparison.Ordinal) && !entry.StartsWith("transport:", StringComparison.Ordinal)));
		Assert.Same(Assert.Single(first.Attempts), Assert.Single(second.Attempts));
		Assert.Same(first.Attempts[0], third.Attempts[0]);
	}

	/// <summary>
	/// Verifies that the first refusal stops the chain: the guards after it are never asked, the guards before it, which allowed the attempt, are told that it was not made, the refusing guard is told nothing, and the
	/// exception is the refusal of the guard that refused, with no transport.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SeveralGuards_StopAtTheFirstRefusal_AndTellTheEarlierOnesThatTheAttemptWasNotMade()
	{
		// Arrange
		EventLog events = new();
		RecordingGuard first = new("first", events);
		RecordingGuard second = RecordingGuard.Denying(ConnectionRefusal.LockedOut, "second.locked", "second", events);
		RecordingGuard third = RecordingGuard.Denying(ConnectionRefusal.Busy, "third.busy", "third", events);
		using ClientRig rig = new(connectionGuards: [first, second, third]);

		// Act
		DeviceAuthenticationException refusal = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Contains("second.locked", refusal.Message, StringComparison.Ordinal);
		Assert.Single(first.Attempts);
		Assert.Single(second.Attempts);
		Assert.Empty(third.Attempts);
		Assert.Equal(ConnectionAttemptResult.NotAttempted, Assert.Single(first.Outcomes).Outcome.Result);
		Assert.Empty(second.Outcomes);
		Assert.Empty(third.Outcomes);
		Assert.Empty(rig.Transports.Requests);
	}

	#endregion

	#region A guard that fails

	/// <summary>
	/// Verifies that a guard that throws, or answers nothing, or cancels itself while the caller has not, refuses the attempt with <c>guard.failed</c> as busy, and that what it threw is neither in the message nor chained.
	/// </summary>
	/// <param name="mode">How the guard fails.</param>
	[Theory]
	[InlineData("throws")]
	[InlineData("throws-synchronously")]
	[InlineData("null")]
	[InlineData("cancels-itself")]
	public async Task AGuardThatFails_RefusesTheAttemptAsBusy_WithoutLeakingWhatItThrew(string mode)
	{
		// Arrange
		RecordingGuard guard = new()
		{
			OnEvaluate = (_, _) => mode switch
			{
				"throws" => ValueTask.FromException<ConnectionGuardDecision>(new InvalidOperationException("quotes the host device.example.com and the password hunter2")),
				"throws-synchronously" => throw new InvalidOperationException("quotes the host device.example.com and the password hunter2"),
				"null" => ValueTask.FromResult<ConnectionGuardDecision>(null!),
				_ => ValueTask.FromException<ConnectionGuardDecision>(new OperationCanceledException()),
			},
		};
		RecordingGuard before = new("before");
		using ClientRig rig = new(connectionGuards: [before, guard]);

		// Act
		DeviceBusyException refusal = await Assert.ThrowsAsync<DeviceBusyException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Contains($"reason code: {ConnectionGuardChain.FAILED_CODE}", refusal.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("hunter2", refusal.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("device.example.com", refusal.Message, StringComparison.Ordinal);
		Assert.Null(refusal.InnerException);
		Assert.Empty(rig.Transports.Requests);
		Assert.Equal(ConnectionAttemptResult.NotAttempted, Assert.Single(before.Outcomes).Outcome.Result);
	}

	/// <summary>
	/// Verifies that the cancellation of the caller while a guard decides is a cancellation and not a refusal: it reaches the caller as an <see cref="OperationCanceledException"/>, the guards that had allowed the attempt are
	/// told that it was cancelled, the lease is released, and no transport is created.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TheCancellationOfTheCaller_WhileAGuardDecides_IsACancellation_AndTheEarlierGuardsAreToldSo()
	{
		// Arrange
		using CancellationTokenSource cancel = new();
		RecordingGuard first = new("first");
		RecordingGuard canceling = new("second")
		{
			OnEvaluate = async (_, token) =>
			{
				await cancel.CancelAsync();
				token.ThrowIfCancellationRequested();
				return ConnectionGuardDecision.Allow();
			},
		};
		using ClientRig rig = new(connectionGuards: [first, canceling]);

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: cancel.Token));

		// Assert
		Assert.Equal(ConnectionAttemptResult.Cancelled, Assert.Single(first.Outcomes).Outcome.Result);
		Assert.Empty(canceling.Outcomes);
		Assert.Empty(rig.Transports.Requests);
		Assert.Equal(1, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that the cancellation of the caller ends the wait for a guard that never answers and ignores the token it was given: the call is not held for as long as the guard hangs, the guards that had allowed the attempt are
	/// told that it was cancelled, the lease is released, and no transport is created. The wait of the test is bounded in real time, so that a guard that is waited for without bound fails the test instead of hanging it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TheCancellationOfTheCaller_WhileAGuardIgnoresTheTokenAndNeverAnswers_StillEndsTheCall()
	{
		// Arrange
		using CancellationTokenSource cancel = new();
		TaskCompletionSource asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource<ConnectionGuardDecision> never = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RecordingGuard first = new("first");
		RecordingGuard hung = new("second")
		{
			OnEvaluate = (_, _) =>
			{
				_ = asked.TrySetResult();
				return new ValueTask<ConnectionGuardDecision>(never.Task);
			},
		};
		using ClientRig rig = new(connectionGuards: [first, hung]);
		try
		{
			// Act
			Task<CommandResult> call = rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: cancel.Token);
			await asked.Task.WaitAsync(_hangBound, TimeProvider.System, Ct);
			await cancel.CancelAsync();

			// Assert
			_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call.WaitAsync(_hangBound, TimeProvider.System, Ct));
			Assert.Equal(ConnectionAttemptResult.Cancelled, Assert.Single(first.Outcomes).Outcome.Result);
			Assert.Empty(hung.Outcomes);
			Assert.Empty(rig.Transports.Requests);
			Assert.Equal(1, rig.Leases.Releases);
		}
		finally
		{
			// The abandoned guard fails late, and nobody waits for it any more: the failure is read and dropped.
			_ = never.TrySetException(new InvalidOperationException("a late failure that quotes the host"));
		}
	}

	/// <summary>
	/// Verifies that the cancellation of the caller while the connection is being made is told to the guard as a cancellation, and reaches the caller as it is.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TheCancellationOfTheCaller_WhileConnecting_IsToldToTheGuardAsACancellation()
	{
		// Arrange
		using CancellationTokenSource cancel = new();
		RecordingGuard guard = new();
		BlockingSessions sessions = new();
		using ClientRig rig = new(sessions: sessions, connectionGuards: [guard]);

		// Act
		Task<CommandResult> call = rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: cancel.Token);
		await sessions.Connecting.Task.WaitAsync(Ct);
		await cancel.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);

		// Assert
		(ConnectionAttempt _, ConnectionAttemptOutcome outcome) = Assert.Single(guard.Outcomes);
		Assert.Equal(ConnectionAttemptResult.Cancelled, outcome.Result);
		Assert.Null(outcome.FailureKind);
		Assert.Equal(1, rig.Leases.Releases);
	}

	/// <summary>A session factory whose connect never ends until the caller cancels.</summary>
	private sealed class BlockingSessions : IDeviceSessionFactory
	{
		/// <summary>Gets the source that is completed when a connect has started.</summary>
		public TaskCompletionSource Connecting { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

		/// <inheritdoc/>
		public async Task<DeviceSession> ConnectAsync(DeviceConnectionOptions options, CancellationToken cancellationToken = default)
		{
			_ = Connecting.TrySetResult();
			await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
			throw new InvalidOperationException("The delay of a connect that never ends is over.");
		}
	}

	#endregion

	#region What a guard is told

	/// <summary>
	/// Verifies what a guard is told about a connect that fails: the category of an exception of NetTiller, whether the device refused the credentials (an authentication failure that says so, also when another exception wraps
	/// it, and not one that does not), and nothing about the category of an exception that is not one of NetTiller.
	/// </summary>
	/// <param name="failureType">The failure.</param>
	/// <param name="expectedKind">The category the guard is told, or <see langword="null"/>.</param>
	/// <param name="expectedRefusal">Whether the guard is told that the device refused the credentials.</param>
	[Theory]
	[InlineData("refusal", NetTillerFailureKind.AuthenticationFailed, true)]
	[InlineData("wrapped-refusal", NetTillerFailureKind.ConnectFailed, true)]
	[InlineData("local-authentication", NetTillerFailureKind.AuthenticationFailed, false)]
	[InlineData("host-key", NetTillerFailureKind.HostKeyRejected, false)]
	[InlineData("foreign", null, false)]
	public async Task TheGuard_IsToldTheCategoryOfAFailureAndWhetherTheDeviceRefusedTheCredentials(string failureType, NetTillerFailureKind? expectedKind, bool expectedRefusal)
	{
		// Arrange
		Exception failure = failureType switch
		{
			"refusal" => new DeviceAuthenticationException("denied") { IsDeviceRefusal = true },
			"wrapped-refusal" => new DeviceConnectionException("login failed", new DeviceAuthenticationException("denied") { IsDeviceRefusal = true }),
			"local-authentication" => new DeviceAuthenticationException("no secret"),
			"host-key" => new DeviceHostKeyException("changed"),
			_ => new InvalidOperationException("not an exception of NetTiller"),
		};
		RecordingGuard guard = new();
		using ClientRig rig = new(connectionGuards: [guard]);
		rig.Transports.FailNext(failure);

		// Act
		Exception thrown = await Assert.ThrowsAnyAsync<Exception>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Same(failure, thrown);
		ConnectionAttemptOutcome outcome = Assert.Single(guard.Outcomes).Outcome;
		Assert.Equal(ConnectionAttemptResult.Failed, outcome.Result);
		Assert.Equal(expectedKind, outcome.FailureKind);
		Assert.Equal(expectedRefusal, outcome.IsDeviceRefusal);
	}

	/// <summary>
	/// Verifies that the failure of a connect reaches the caller unchanged and the lease is released, however a guard behaves when it is told: it throws, it throws before it returns a task, or it never answers.
	/// </summary>
	/// <param name="mode">How the guard misbehaves.</param>
	[Theory]
	[InlineData("throws")]
	[InlineData("throws-synchronously")]
	public async Task AGuardThatCannotLearn_ChangesNeitherTheFailureNorTheLease(string mode)
	{
		// Arrange
		RecordingGuard guard = new() { OnObserve = (_, _) => mode == "throws" ? ValueTask.FromException(new InvalidOperationException("quotes the host")) : throw new InvalidOperationException("quotes the host") };
		using ClientRig rig = new(connectionGuards: [guard]);
		DeviceConnectionException failure = new("refused");
		rig.Transports.FailNext(failure);

		// Act
		DeviceConnectionException thrown = await Assert.ThrowsAsync<DeviceConnectionException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Same(failure, thrown);
		Assert.Single(guard.Outcomes);
		Assert.Equal(1, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that a guard that throws when it is told that the attempt connected does not lose the session or fail the call: the command runs and returns, and the failure is logged once with the type of the exception and not
	/// its text.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AGuardThatThrowsWhenToldOfAConnection_DoesNotLoseTheSession_AndIsLoggedByTypeOnly()
	{
		// Arrange
		CapturingLogger logger = new();
		RecordingGuard guard = new() { OnObserve = (_, _) => ValueTask.FromException(new InvalidOperationException("quotes the password hunter2")) };
		using ClientRig rig = new(logger: logger, connectionGuards: [guard]);

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Contains("6.8.0-generic", result.Output, StringComparison.Ordinal);
		Assert.Contains("ExceptionType=InvalidOperationException", logger.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain("hunter2", logger.AllText, StringComparison.Ordinal);
		Assert.Equal(1, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that a guard that does not answer when it is told is waited for at most the close timeout of the sessions: the call goes on at the bound, the guard is logged as timed out, its late failure is read, and the
	/// session works.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AGuardThatDoesNotAnswerWhenTold_IsWaitedForAtTheBoundOnly()
	{
		// Arrange
		CapturingLogger logger = new();
		TaskCompletionSource never = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RecordingGuard guard = new() { OnObserve = (_, _) => new ValueTask(never.Task) };
		using ClientRig rig = new(o => o.SessionCloseTimeout = TimeSpan.FromSeconds(3), logger: logger, connectionGuards: [guard]);

		// Act
		Task<CommandResult> call = rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		await rig.Time.AdvanceUntilCompletedAsync(call, TimeSpan.FromSeconds(1));
		CommandResult result = await call;
		_ = never.TrySetException(new InvalidOperationException("late"));

		// Assert
		Assert.Contains("6.8.0-generic", result.Output, StringComparison.Ordinal);
		Assert.Contains("ExceptionType=TimeoutException", logger.AllText, StringComparison.Ordinal);
		Assert.Equal(1, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that the guards that are told how an attempt ended are told together and waited for under one bound, as the sinks of the audit are: two guards that never answer cost the close timeout of the sessions once, not
	/// twice, and each of them is logged as timed out.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task GuardsThatDoNotAnswerWhenTold_AreWaitedForTogether_UnderOneBound()
	{
		// Arrange
		CapturingLogger logger = new();
		TaskCompletionSource never = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RecordingGuard first = new("first") { OnObserve = (_, _) => new ValueTask(never.Task) };
		RecordingGuard second = new("second") { OnObserve = (_, _) => new ValueTask(never.Task) };
		using ClientRig rig = new(o => o.SessionCloseTimeout = TimeSpan.FromSeconds(3), logger: logger, connectionGuards: [first, second]);

		// Act
		Task<CommandResult> call = rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		await rig.Time.AdvanceUntilCompletedAsync(call, TimeSpan.FromSeconds(1));
		CommandResult result = await call;
		_ = never.TrySetException(new InvalidOperationException("late"));

		// Assert
		Assert.Contains("6.8.0-generic", result.Output, StringComparison.Ordinal);
		Assert.True(rig.Time.Elapsed < TimeSpan.FromSeconds(4), $"The guards were waited for one after the other: {rig.Time.Elapsed}.");
		Assert.Equal(2, CountOf("ExceptionType=TimeoutException", logger.AllText));
		Assert.Equal(1, rig.Leases.Releases);
	}

	private static int CountOf(string value, string text)
	{
		int count = 0;
		for (int index = text.IndexOf(value, StringComparison.Ordinal); index >= 0; index = text.IndexOf(value, index + value.Length, StringComparison.Ordinal))
		{
			count++;
		}

		return count;
	}

	/// <summary>
	/// Verifies that a guard that throws a <see cref="TimeoutException"/> of its own when it is told is logged like any other failure of a guard, by the type of the exception, and not taken for the bound that the client sets.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AGuardThatThrowsATimeoutWhenTold_IsLoggedLikeAnyOtherFailure()
	{
		// Arrange
		CapturingLogger logger = new();
		RecordingGuard guard = new() { OnObserve = (_, _) => ValueTask.FromException(new TimeoutException("its own")) };
		using ClientRig rig = new(logger: logger, connectionGuards: [guard]);

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Contains("6.8.0-generic", result.Output, StringComparison.Ordinal);
		Assert.Contains("ExceptionType=TimeoutException", logger.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain("its own", logger.AllText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a guard that is told cancels itself, or is canceled, is logged and ignored: the call returns as it would have.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AGuardThatIsCanceledWhenTold_IsLoggedAndIgnored()
	{
		// Arrange
		CapturingLogger logger = new();
		RecordingGuard guard = new() { OnObserve = (_, _) => ValueTask.FromCanceled(new CancellationToken(canceled: true)) };
		using ClientRig rig = new(logger: logger, connectionGuards: [guard]);

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Contains("6.8.0-generic", result.Output, StringComparison.Ordinal);
		Assert.Contains("ExceptionType=", logger.AllText, StringComparison.Ordinal);
	}

	#endregion
}
