// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Governance;

/// <content>The bound as the client applies it to the connection guards: a guard that never answers is refused at the bound, and the bound is not the one of the outcome that a guard is told.</content>
public sealed partial class GovernanceTimeBoundTests
{
	/// <summary>
	/// A guard that hangs: for the first attempts it returns a task that does not end until the test answers it, says when it was asked, and keeps the token it was given; after that it allows every attempt. It records the outcomes it is told.
	/// </summary>
	/// <param name="hangs">How many attempts hang before the guard answers at once.</param>
	/// <param name="hangsObserving">Whether the guard hangs when it is told an outcome.</param>
	private sealed class HangingGuard(int hangs = 1, bool hangsObserving = false) : IConnectionGuard
	{
		private readonly TaskCompletionSource _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private readonly TaskCompletionSource _told = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private readonly TaskCompletionSource<ConnectionGuardDecision> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private readonly TaskCompletionSource _neverTold = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private readonly List<ConnectionAttemptResult> _results = [];

		private readonly Lock _state = new();

		private int _hanging;

		/// <summary>Gets a task that ends when the first attempt that hangs has been asked.</summary>
		public Task Asked => _asked.Task;

		/// <summary>Gets a task that ends when the guard was first told an outcome.</summary>
		public Task Told => _told.Task;

		/// <summary>Gets the token the guard was given for the attempt that hangs.</summary>
		public CancellationToken Token { get; private set; }

		/// <summary>Gets the results the guard was told, in order.</summary>
		public IReadOnlyList<ConnectionAttemptResult> Results
		{
			get
			{
				lock (_state)
				{
					return [.. _results];
				}
			}
		}

		/// <summary>Answers the attempt that hangs.</summary>
		/// <param name="decision">The decision.</param>
		public void Answer(ConnectionGuardDecision decision) => _ = _answer.TrySetResult(decision);

		/// <summary>Fails the attempt that hangs, as a guard that fails late would.</summary>
		/// <param name="failure">The failure.</param>
		public void Fail(Exception failure) => _ = _answer.TrySetException(failure);

		/// <inheritdoc/>
		public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken)
		{
			if (Interlocked.Increment(ref _hanging) > hangs)
			{
				return ValueTask.FromResult(ConnectionGuardDecision.Allow());
			}

			Token = cancellationToken;
			_ = _asked.TrySetResult();
			return new ValueTask<ConnectionGuardDecision>(_answer.Task);
		}

		/// <inheritdoc/>
		public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome)
		{
			lock (_state)
			{
				_results.Add(outcome.Result);
			}

			_ = _told.TrySetResult();
			return hangsObserving ? new ValueTask(_neverTold.Task) : ValueTask.CompletedTask;
		}
	}

	/// <summary>A guard that allows every attempt and records the results it is told.</summary>
	private sealed class OutcomeGuard : IConnectionGuard
	{
		private readonly List<ConnectionAttemptResult> _results = [];

		private readonly Lock _state = new();

		/// <summary>Gets the results the guard was told, in order.</summary>
		public IReadOnlyList<ConnectionAttemptResult> Results
		{
			get
			{
				lock (_state)
				{
					return [.. _results];
				}
			}
		}

		/// <inheritdoc/>
		public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken) => ValueTask.FromResult(ConnectionGuardDecision.Allow());

		/// <inheritdoc/>
		public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome)
		{
			lock (_state)
			{
				_results.Add(outcome.Result);
			}

			return ValueTask.CompletedTask;
		}
	}

	/// <summary>A guard whose answer is made by a function, so that a test shows how a guard that fails is judged under a bound.</summary>
	/// <param name="answer">Makes the answer.</param>
	private sealed class FuncGuard(Func<ValueTask<ConnectionGuardDecision>> answer) : IConnectionGuard
	{
		/// <inheritdoc/>
		public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken) => answer();

		/// <inheritdoc/>
		public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome) => ValueTask.CompletedTask;
	}

	private static ConnectionAttempt Attempt() => new() { Operation = PolicyContexts.For(DeviceOperationKind.SendCommand), Number = 1, MaxAttempts = 1, Purpose = ConnectionPurpose.Session, CredentialFingerprint = "fingerprint" };

	#region A connection guard

	/// <summary>
	/// Verifies that a guard that throws, faults or answers nothing is a failure of the guard under a bound as it is without one: it refuses with the reason code of a failed guard, and nothing it threw is in the decision.
	/// </summary>
	/// <param name="how">How the guard fails: 0 throws before it returns a task, 1 returns a task that faults, 2 answers nothing, 3 cancels itself.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	public async Task AskAsync_WithABound_AGuardThatFails_Refuses_AsItDoesWithoutABound(int how)
	{
		// Arrange
		CallBound bound = new(_bound, new ManualTimeProvider(), logger: null);
		TaskCompletionSource<ConnectionGuardDecision> canceled = new(TaskCreationOptions.RunContinuationsAsynchronously);
		FuncGuard guard = new(() => how switch
		{
			0 => throw new InvalidOperationException("a failure that quotes the host"),
			1 => ValueTask.FromException<ConnectionGuardDecision>(new InvalidOperationException("a failure that quotes the host")),
			2 => ValueTask.FromResult<ConnectionGuardDecision>(null!),
			_ => new ValueTask<ConnectionGuardDecision>(canceled.Task),
		});
		_ = canceled.TrySetCanceled(Ct);

		// Act
		ConnectionGuardDecision decision = await ConnectionGuardChain.AskAsync(guard, Attempt(), bound, Ct);

		// Assert
		Assert.False(decision.Allowed);
		Assert.Equal(ConnectionGuardChain.FAILED_CODE, decision.ReasonCode);
	}

	/// <summary>
	/// Verifies that a guard that is still running when it fails, before the bound, is a failure of the guard and not an expiry: it refuses with the reason code of a failed guard, also when the failure is a <see cref="TimeoutException"/> of the
	/// guard itself, and nothing is logged for the bound.
	/// </summary>
	/// <param name="timeout">Whether the failure is a <see cref="TimeoutException"/> (otherwise an <see cref="InvalidOperationException"/>).</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AskAsync_WithABound_AGuardThatIsStillRunningWhenItFails_Refuses_AsAFailedGuard_NotAsAnExpiry(bool timeout)
	{
		// Arrange
		ManualTimeProvider time = new();
		CapturingLogger logger = new();
		HangingGuard guard = new();
		Task<ConnectionGuardDecision> asking = ConnectionGuardChain.AskAsync(guard, Attempt(), new CallBound(_bound, time, logger), Ct).AsTask();
		await Settled(guard.Asked);

		// Act
		time.Advance(_bound - TimeSpan.FromTicks(1));
		guard.Fail(timeout ? new TimeoutException("a failure that quotes the host") : new InvalidOperationException("a failure that quotes the host"));
		ConnectionGuardDecision decision = await Settled(asking);

		// Assert
		Assert.False(decision.Allowed);
		Assert.Equal(ConnectionGuardChain.FAILED_CODE, decision.ReasonCode);
		Assert.DoesNotContain(logger.Entries, static entry => entry.EventId.Id == 11020);
	}

	/// <summary>
	/// Verifies that a question under a bound needs a guard and an attempt.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AskAsync_WithABound_RefusesMissingArguments_Guard()
	{
		// Arrange
		CallBound bound = new(_bound, new ManualTimeProvider(), logger: null);

		// Act and Assert
		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await ConnectionGuardChain.AskAsync(null!, Attempt(), bound, Ct));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await ConnectionGuardChain.AskAsync(new HangingGuard(), null!, bound, Ct));
	}

	/// <summary>
	/// Verifies that with no bound a guard that never answers holds the call exactly as before: the clock can run for an hour and nothing ends, the token of the guard is not canceled, and only the cancellation of the caller ends the call,
	/// as a cancellation; the lease is released and the next call gets the slot.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithNoBound_AGuardThatNeverAnswers_HoldsTheCallUntilTheCallerCancels()
	{
		// Arrange
		HangingGuard guard = new();
		using ClientRig rig = new(connectionGuards: [guard]);
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		Task<CommandResult> call = rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: caller.Token);
		await Settled(guard.Asked);

		// Act
		rig.Time.Advance(TimeSpan.FromHours(1));
		bool endedByTime = call.IsCompleted || guard.Token.IsCancellationRequested;
		await caller.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Settled(call));
		CommandResult next = await Settled(rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.False(endedByTime);
		Assert.Contains("6.8.0-generic", next.Output, StringComparison.Ordinal);
		Assert.Equal(2, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that with a bound a guard that never answers refuses the attempt at the bound: a busy refusal with the fixed text and the reason code of the bound, no transport is created, the token of the guard is canceled, the lease is
	/// released, the next call gets the slot (the guard answers at once from then on), and the audit holds one event that is Failed with the kind of the refusal and no reason code, like every other refusal by a guard.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithABound_AGuardThatNeverAnswers_IsRefusedAtTheBound_AndTheLeaseIsReleased()
	{
		// Arrange
		ManualTimeProvider time = new();
		HangingGuard guard = new();
		RecordingAuditSink sink = new();
		using ClientRig rig = new(Bounded, filters: [AuditOf(sink, time)], time: time, connectionGuards: [guard]);
		Task<CommandResult> call = rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		await Settled(guard.Asked);

		// Act
		time.Advance(_bound);
		DeviceBusyException refusal = await Assert.ThrowsAsync<DeviceBusyException>(() => Settled(call));
		int connectsAfterRefusal = rig.Transports.Transports.Count;
		CommandResult next = await Settled(rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Contains($"reason code: {TIMED_OUT}", refusal.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(ClientRig.HOST, refusal.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(TestSessions.PASSWORD, refusal.Message, StringComparison.Ordinal);
		Assert.Equal(NetTillerFailureKind.DeviceBusy, refusal.FailureKind);
		Assert.Equal(DeviceStateImpact.None, refusal.DeviceStateImpact);
		Assert.True(guard.Token.IsCancellationRequested);
		Assert.Equal(0, connectsAfterRefusal);
		Assert.Equal(2, rig.Leases.Releases);
		Assert.Contains("6.8.0-generic", next.Output, StringComparison.Ordinal);
		AuditEvent auditEvent = sink.Events[0];
		Assert.Equal(AuditOutcome.Failed, auditEvent.Outcome);
		Assert.Equal(NetTillerFailureKind.DeviceBusy, auditEvent.FailureKind);
		Assert.Null(auditEvent.ReasonCode);
		Assert.Equal(2, sink.Events.Count);
	}

	/// <summary>
	/// Verifies that a guard that answers just before the bound is honoured, whether it allows or refuses: the call connects, or is refused with the code of the guard, and the bound that passes afterwards changes nothing and logs nothing.
	/// </summary>
	/// <param name="allows">Whether the slow guard allows the attempt.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task SendCommandAsync_WithABound_AGuardThatAnswersJustBeforeTheBound_IsHonoured(bool allows)
	{
		// Arrange
		CapturingLogger logger = new();
		HangingGuard guard = new();
		using ClientRig rig = new(Bounded, logger: logger, connectionGuards: [guard]);
		Task<CommandResult> call = rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		await Settled(guard.Asked);

		// Act
		rig.Time.Advance(_bound - TimeSpan.FromTicks(1));
		guard.Answer(allows ? ConnectionGuardDecision.Allow() : ConnectionGuardDecision.Deny("slow.refused"));
		Exception? failure = null;
		CommandResult? result = null;
		try
		{
			result = await Settled(call);
		}
		catch (DeviceBusyException ex)
		{
			failure = ex;
		}

		rig.Time.Advance(_bound);

		// Assert
		if (allows)
		{
			Assert.Null(failure);
			Assert.Contains("6.8.0-generic", result!.Output, StringComparison.Ordinal);
		}
		else
		{
			Assert.NotNull(failure);
			Assert.Contains("reason code: slow.refused", failure.Message, StringComparison.Ordinal);
		}

		Assert.DoesNotContain(logger.Entries, static entry => entry.EventId.Id == 11020);
	}

	/// <summary>
	/// Verifies that the cancellation of the caller before the bound stays a cancellation: it is not a refusal by the bound, nothing is logged for the bound, the guards that had allowed the attempt are told that it was canceled, and the lease is released.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithABound_TheCallerCancelingWhileAGuardHangs_StaysACancellation()
	{
		// Arrange
		CapturingLogger logger = new();
		OutcomeGuard earlier = new();
		HangingGuard hanging = new();
		using ClientRig rig = new(Bounded, logger: logger, connectionGuards: [earlier, hanging]);
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		Task<CommandResult> call = rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: caller.Token);
		await Settled(hanging.Asked);

		// Act
		await caller.CancelAsync();
		rig.Time.Advance(_bound);
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Settled(call));

		// Assert
		Assert.Equal([ConnectionAttemptResult.Cancelled], earlier.Results);
		Assert.Equal(1, rig.Leases.Releases);
		Assert.DoesNotContain(logger.Entries, static entry => entry.EventId.Id == 11020);
	}

	/// <summary>
	/// Verifies that a guard that hangs after another one has allowed is the refusal of the attempt: the guard that allowed is told that the attempt was not made, and the guard that hung is told nothing, because it did not allow it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithABound_AGuardThatHangsAfterAnotherAllowed_TellsTheFirstThatTheAttemptWasNotMade()
	{
		// Arrange
		OutcomeGuard earlier = new();
		HangingGuard hanging = new();
		using ClientRig rig = new(Bounded, connectionGuards: [earlier, hanging]);
		Task<CommandResult> call = rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		await Settled(hanging.Asked);

		// Act
		rig.Time.Advance(_bound);
		_ = await Assert.ThrowsAsync<DeviceBusyException>(() => Settled(call));

		// Assert
		Assert.Equal([ConnectionAttemptResult.NotAttempted], earlier.Results);
		Assert.Empty(hanging.Results);
		Assert.Empty(rig.Transports.Transports);
	}

	/// <summary>
	/// Verifies that a pooled client is not left holding what a hung guard held: the attempt is refused at the bound, the lease is released, and the next call connects and runs.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_OnAClientWithAPool_WhenAGuardHangs_RefusesAtTheBound_AndTheNextCallConnects()
	{
		// Arrange
		HangingGuard guard = new();
		using ClientRig rig = new(
			static options =>
			{
				Bounded(options);
				options.SessionPoolEnabled = true;
				options.SessionPoolIdleTimeout = TimeSpan.FromSeconds(60);
				options.SessionPoolMaxLifetime = TimeSpan.FromMinutes(5);
			},
			connectionGuards: [guard]);
		Task<CommandResult> call = rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		await Settled(guard.Asked);

		// Act
		rig.Time.Advance(_bound);
		DeviceBusyException refusal = await Assert.ThrowsAsync<DeviceBusyException>(() => Settled(call));
		CommandResult next = await Settled(rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Contains($"reason code: {TIMED_OUT}", refusal.Message, StringComparison.Ordinal);
		Assert.Contains("6.8.0-generic", next.Output, StringComparison.Ordinal);
		_ = Assert.Single(rig.Transports.Transports);
		Assert.Equal(1, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that the bound is logged once for a guard, at Warning, with the event id 11020, the component and the bound in milliseconds, and nothing of the call.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithABound_AGuardThatNeverAnswers_IsLoggedOnce_WithNothingOfTheCall()
	{
		// Arrange
		CapturingLogger logger = new();
		HangingGuard guard = new();
		using ClientRig rig = new(Bounded, logger: logger, connectionGuards: [guard]);
		Task<CommandResult> call = rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		await Settled(guard.Asked);

		// Act
		rig.Time.Advance(_bound);
		_ = await Assert.ThrowsAsync<DeviceBusyException>(() => Settled(call));

		// Assert
		CapturedLog entry = Assert.Single(logger.Entries, static log => log.EventId.Id == 11020);
		Assert.Equal(LogLevel.Warning, entry.Level);
		Assert.Contains("Component=guard", entry.Message, StringComparison.Ordinal);
		Assert.Contains("TimeoutMilliseconds=5000", entry.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(ClientRig.HOST, entry.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the bound does not apply to the outcome that a guard is told: that wait keeps its own bound, the close timeout of the sessions, whatever the bound of a decision is. The bound of a decision is set far above the close
	/// timeout here, so a wait that took it over would still be held when the close timeout has passed: the call must end at the close timeout, logged as a guard that failed to learn, and go on to return its result.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandAsync_WithABound_AGuardThatIsSlowToLearn_IsWaitedForAtTheCloseTimeout_NotAtTheBound()
	{
		// Arrange
		CapturingLogger logger = new();
		HangingGuard guard = new(hangs: 0, hangsObserving: true);
		using ClientRig rig = new(options => options.GovernanceCallTimeout = TimeSpan.FromMinutes(1), logger: logger, connectionGuards: [guard]);
		Task<CommandResult> call = rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		await Settled(guard.Told);

		// Act
		rig.Time.Advance(NetTillerOptions.DefaultSessionCloseTimeout);
		CommandResult result = await Settled(call);

		// Assert
		Assert.Contains("6.8.0-generic", result.Output, StringComparison.Ordinal);
		Assert.Contains(logger.Entries, static log => log.EventId.Id == 11010 && log.Message.Contains("ExceptionType=TimeoutException", StringComparison.Ordinal));
		Assert.DoesNotContain(logger.Entries, static log => log.EventId.Id == 11020);
	}

	#endregion
}
