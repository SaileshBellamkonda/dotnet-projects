// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of <see cref="AbandonableCalls"/>, the wait for code of the host (a write gate, a connection guard) that the cancellation of the caller always ends: a call that has already ended costs nothing, a call that
/// ignores its token is abandoned at the cancellation, and the later failure of an abandoned call is read.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AbandonableCallsTests
{
	private static readonly TimeSpan _hangBound = TimeSpan.FromSeconds(5);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a call that has already ended is returned as it is, whether or not the token can be canceled, and that a call that ended with its own failure throws that failure.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitAsync_ForACallThatHasEnded_ReturnsItsResultOrItsFailure()
	{
		// Arrange
		using CancellationTokenSource cancel = new();
		InvalidOperationException failure = new("the call failed");

		// Act
		int withToken = await AbandonableCalls.WaitAsync(new ValueTask<int>(7), cancel.Token);
		int withNone = await AbandonableCalls.WaitAsync(new ValueTask<int>(8), CancellationToken.None);
		InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(async () => await AbandonableCalls.WaitAsync(ValueTask.FromException<int>(failure), cancel.Token));

		// Assert
		Assert.Equal(7, withToken);
		Assert.Equal(8, withNone);
		Assert.Same(failure, thrown);
	}

	/// <summary>
	/// Verifies that a call that ends later is waited for and returned, with a token that can be canceled and with one that cannot.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitAsync_ForACallThatEndsLater_WaitsForIt()
	{
		// Arrange
		using CancellationTokenSource cancel = new();
		TaskCompletionSource<int> first = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource<int> second = new(TaskCreationOptions.RunContinuationsAsynchronously);

		// Act
		ValueTask<int> withToken = AbandonableCalls.WaitAsync(new ValueTask<int>(first.Task), cancel.Token);
		ValueTask<int> withNone = AbandonableCalls.WaitAsync(new ValueTask<int>(second.Task), CancellationToken.None);
		_ = first.TrySetResult(1);
		_ = second.TrySetResult(2);

		// Assert
		Assert.Equal(1, await withToken.AsTask().WaitAsync(_hangBound, TimeProvider.System, Ct));
		Assert.Equal(2, await withNone.AsTask().WaitAsync(_hangBound, TimeProvider.System, Ct));
	}

	/// <summary>
	/// Verifies that the cancellation ends the wait for a call that never ends and does not look at its token, and that the cancellation reaches the caller as an <see cref="OperationCanceledException"/>.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitAsync_WhenTheCallerCancels_EndsTheWaitForACallThatNeverEnds()
	{
		// Arrange
		using CancellationTokenSource cancel = new();
		TaskCompletionSource<int> never = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<int> waiting = AbandonableCalls.WaitAsync(new ValueTask<int>(never.Task), cancel.Token).AsTask();

		// Act
		await cancel.CancelAsync();

		// Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(_hangBound, TimeProvider.System, Ct));
		_ = never.TrySetResult(0);
	}

	/// <summary>
	/// Verifies that a call that cancels itself, while the caller has not, throws its own cancellation as it is: the wait does not turn it into anything else, and the caller decides what it means.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitAsync_WhenTheCallCancelsItself_ThrowsItsCancellation()
	{
		// Arrange
		using CancellationTokenSource cancel = new();
		TaskCompletionSource<int> own = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<int> waiting = AbandonableCalls.WaitAsync(new ValueTask<int>(own.Task), cancel.Token).AsTask();

		// Act
		_ = own.TrySetCanceled(Ct);

		// Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(_hangBound, TimeProvider.System, Ct));
		Assert.False(cancel.IsCancellationRequested);
	}

	/// <summary>
	/// Verifies that a failure that an abandoned call ends with after the cancellation is read, so that it is not left unobserved: the call is abandoned, fails with a message of its own, and the runtime that later
	/// collects the task reports no unobserved failure with that message.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitAsync_WhenAnAbandonedCallFailsLater_TheFailureIsObserved()
	{
		// Arrange
		string message = $"a late failure of an abandoned call {Guid.NewGuid():N}";
		List<string> unobserved = [];
		Lock gate = new();
		void OnUnobserved(object? sender, UnobservedTaskExceptionEventArgs args)
		{
			lock (gate)
			{
				unobserved.AddRange(args.Exception.InnerExceptions.Select(static exception => exception.Message));
			}
		}

		TaskScheduler.UnobservedTaskException += OnUnobserved;
		try
		{
			// Act
			await AbandonAndFailAsync(message);
			for (int round = 0; round < 3; round++)
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
			}

			// Assert
			lock (gate)
			{
				Assert.DoesNotContain(message, unobserved);
			}
		}
		finally
		{
			TaskScheduler.UnobservedTaskException -= OnUnobserved;
		}
	}

	// Abandons a call at the cancellation and makes it fail afterwards; nothing of the call is reachable when this returns, so the runtime can collect it.
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static async Task AbandonAndFailAsync(string message)
	{
		using CancellationTokenSource cancel = new();
		TaskCompletionSource<int> call = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<int> waiting = AbandonableCalls.WaitAsync(new ValueTask<int>(call.Task), cancel.Token).AsTask();
		await cancel.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(_hangBound, TimeProvider.System, Ct));
		_ = call.TrySetException(new InvalidOperationException(message));
	}

	/// <summary>
	/// Verifies that reading the failure of a call is an argument error for no call.
	/// </summary>
	[Fact]
	public void ObserveLaterFault_WithNoCall_Throws() => Assert.Throws<ArgumentNullException>(static () => AbandonableCalls.ObserveLaterFault(null!));

	#region With a time bound

	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(5);

	private static ValueTask<(bool Expired, int Result)> Bounded(ManualTimeProvider time, Func<CancellationToken, ValueTask<int>> start, CancellationToken cancellationToken, CapturingLogger? logger = null) =>
		AbandonableCalls.WaitAsync(start, static (call, token) => call(token), new CallBound(_bound, time, logger), AbandonableCalls.GATE, cancellationToken);

	/// <summary>
	/// Verifies that a call that has already ended when it is started is returned as it is, whether or not the token can be canceled, that a call that ended with its own failure throws that failure (a failure that is a
	/// <see cref="TimeoutException"/> of the call itself is not taken for the bound), and that no timer is left behind.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitAsync_WithABound_ForACallThatHasEnded_ReturnsItsResultOrItsFailure_AndLeavesNoTimer()
	{
		// Arrange
		ManualTimeProvider time = new();
		using CancellationTokenSource cancel = new();
		TimeoutException failure = new("the call timed out by itself");

		// Act
		(bool expiredWithToken, int withToken) = await Bounded(time, static _ => new ValueTask<int>(7), cancel.Token);
		(bool expiredWithNone, int withNone) = await Bounded(time, static _ => new ValueTask<int>(8), CancellationToken.None);
		TimeoutException thrown = await Assert.ThrowsAsync<TimeoutException>(async () => await Bounded(time, _ => ValueTask.FromException<int>(failure), cancel.Token));

		// Assert
		Assert.False(expiredWithToken);
		Assert.False(expiredWithNone);
		Assert.Equal((7, 8), (withToken, withNone));
		Assert.Same(failure, thrown);
		Assert.Equal(0, time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that a call that answers before the bound is returned, also under a token that can never be canceled, and that the time that passes afterwards changes nothing: nothing is logged, because the call did not expire.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitAsync_WithABound_ForACallThatAnswersBeforeTheBound_ReturnsItsResult_AndLogsNothing()
	{
		// Arrange
		ManualTimeProvider time = new();
		CapturingLogger logger = new();
		TaskCompletionSource<int> call = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<(bool Expired, int Result)> waiting = Bounded(time, _ => new ValueTask<int>(call.Task), CancellationToken.None, logger).AsTask();

		// Act
		time.Advance(_bound - TimeSpan.FromTicks(1));
		_ = call.TrySetResult(42);
		(bool expired, int result) = await waiting.WaitAsync(_hangBound, TimeProvider.System, Ct);
		time.Advance(_bound);

		// Assert
		Assert.False(expired);
		Assert.Equal(42, result);
		Assert.Equal(0, time.LiveTimerCount);
		Assert.DoesNotContain(logger.Entries, static entry => entry.EventId.Id == 11020);
	}

	/// <summary>
	/// Verifies that a call that has not answered at the bound is abandoned and reported as expired, also under a token that can never be canceled: the token that the call was given is canceled at the bound, the wait ends
	/// at once, and the answer that the call gives later is dropped. One warning is logged, with the component and the bound.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitAsync_WithABound_ForACallThatNeverAnswers_ExpiresAtTheBound_AndAbandonsTheCall()
	{
		// Arrange
		ManualTimeProvider time = new();
		CapturingLogger logger = new();
		TaskCompletionSource<int> call = new(TaskCreationOptions.RunContinuationsAsynchronously);
		CancellationToken given = default;
		Task<(bool Expired, int Result)> waiting = Bounded(
			time,
			token =>
			{
				given = token;
				return new ValueTask<int>(call.Task);
			},
			CancellationToken.None,
			logger).AsTask();

		// Act
		time.Advance(_bound);
		(bool expired, int result) = await waiting.WaitAsync(_hangBound, TimeProvider.System, Ct);
		_ = call.TrySetResult(99);

		// Assert
		Assert.True(expired);
		Assert.Equal(0, result);
		Assert.True(given.IsCancellationRequested);
		CapturedLog entry = Assert.Single(logger.Entries);
		Assert.Equal(11020, entry.EventId.Id);
		Assert.Equal(LogLevel.Warning, entry.Level);
		Assert.Contains("Component=gate", entry.Message, StringComparison.Ordinal);
		Assert.Contains("TimeoutMilliseconds=5000", entry.Message, StringComparison.Ordinal);
		Assert.Equal(0, time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that a call that ends itself when its token is canceled at the bound is still an expiry and not a cancellation of the caller or a failure of the call.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitAsync_WithABound_ForACallThatCancelsItselfAtTheBound_IsStillAnExpiry()
	{
		// Arrange
		ManualTimeProvider time = new();
		TaskCompletionSource<int> call = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<(bool Expired, int Result)> waiting = Bounded(
			time,
			token =>
			{
				_ = token.Register(static state => ((TaskCompletionSource<int>)state!).TrySetCanceled(), call);
				return new ValueTask<int>(call.Task);
			},
			CancellationToken.None).AsTask();

		// Act
		time.Advance(_bound);
		(bool expired, _) = await waiting.WaitAsync(_hangBound, TimeProvider.System, Ct);

		// Assert
		Assert.True(expired);
	}

	/// <summary>
	/// Verifies that the cancellation of the caller while the call is running, before the bound, ends the wait as a cancellation and not as an expiry: nothing is logged, also when the bound passes afterwards.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitAsync_WithABound_TheCallerCancelingBeforeTheBound_IsACancellation_AndLogsNothing()
	{
		// Arrange
		ManualTimeProvider time = new();
		CapturingLogger logger = new();
		using CancellationTokenSource caller = new();
		TaskCompletionSource<int> never = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<(bool Expired, int Result)> waiting = Bounded(time, _ => new ValueTask<int>(never.Task), caller.Token, logger).AsTask();

		// Act
		await caller.CancelAsync();
		time.Advance(_bound);

		// Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(_hangBound, TimeProvider.System, Ct));
		Assert.DoesNotContain(logger.Entries, static entry => entry.EventId.Id == 11020);
		Assert.Equal(0, time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that the cancellation of the caller wins when the bound has passed too: the caller's token is canceled already, and the bound passes while the call is being started, so that both are flagged when the wait ends, and the wait
	/// still ends as a cancellation, with nothing logged and no expiry reported.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitAsync_WithABound_TheCallerCanceling_IsACancellation_EvenWhenTheBoundHasPassedToo()
	{
		// Arrange
		ManualTimeProvider time = new();
		CapturingLogger logger = new();
		using CancellationTokenSource caller = new();
		await caller.CancelAsync();
		TaskCompletionSource<int> never = new(TaskCreationOptions.RunContinuationsAsynchronously);

		// Act
		Task<(bool Expired, int Result)> waiting = Bounded(
			time,
			_ =>
			{
				time.Advance(_bound);
				return new ValueTask<int>(never.Task);
			},
			caller.Token,
			logger).AsTask();

		// Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(_hangBound, TimeProvider.System, Ct));
		Assert.DoesNotContain(logger.Entries, static entry => entry.EventId.Id == 11020);
		Assert.Equal(0, time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that a call that is still running when it fails, before the bound, throws its own failure, as it does without a bound: a <see cref="TimeoutException"/> of the call itself is a failure and not the bound, so it is not an
	/// expiry, nothing is logged, and no timer is left behind.
	/// </summary>
	/// <param name="timeout">Whether the failure is a <see cref="TimeoutException"/> (otherwise an <see cref="InvalidOperationException"/>).</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task WaitAsync_WithABound_ForACallThatIsStillRunningWhenItFails_ThrowsItsFailure_NotAnExpiry(bool timeout)
	{
		// Arrange
		ManualTimeProvider time = new();
		CapturingLogger logger = new();
		Exception failure = timeout ? new TimeoutException("the call timed out by itself") : new InvalidOperationException("the call failed");
		TaskCompletionSource<int> call = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<(bool Expired, int Result)> waiting = Bounded(time, _ => new ValueTask<int>(call.Task), CancellationToken.None, logger).AsTask();

		// Act
		time.Advance(_bound - TimeSpan.FromTicks(1));
		_ = call.TrySetException(failure);
		Exception thrown = await Assert.ThrowsAnyAsync<Exception>(() => waiting.WaitAsync(_hangBound, TimeProvider.System, Ct));

		// Assert
		Assert.Same(failure, thrown);
		Assert.DoesNotContain(logger.Entries, static entry => entry.EventId.Id == 11020);
		Assert.Equal(0, time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that a call that cancels itself while neither the caller nor the bound has canceled is not an expiry: its own cancellation is thrown as it is.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitAsync_WithABound_ForACallThatCancelsItself_ThrowsItsCancellation()
	{
		// Arrange
		ManualTimeProvider time = new();
		TaskCompletionSource<int> own = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<(bool Expired, int Result)> waiting = Bounded(time, _ => new ValueTask<int>(own.Task), CancellationToken.None).AsTask();

		// Act
		_ = own.TrySetCanceled(Ct);

		// Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(_hangBound, TimeProvider.System, Ct));
	}

	/// <summary>
	/// Verifies that a failure that a call ends with after the bound has passed is read, so that it is not left unobserved.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitAsync_WithABound_WhenAnAbandonedCallFailsLater_TheFailureIsObserved()
	{
		// Arrange
		string message = $"a late failure of a call that the bound abandoned {Guid.NewGuid():N}";
		List<string> unobserved = [];
		Lock gate = new();
		void OnUnobserved(object? sender, UnobservedTaskExceptionEventArgs args)
		{
			lock (gate)
			{
				unobserved.AddRange(args.Exception.InnerExceptions.Select(static exception => exception.Message));
			}
		}

		TaskScheduler.UnobservedTaskException += OnUnobserved;
		try
		{
			// Act
			await ExpireAndFailAsync(message);
			for (int round = 0; round < 3; round++)
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
			}

			// Assert
			lock (gate)
			{
				Assert.DoesNotContain(message, unobserved);
			}
		}
		finally
		{
			TaskScheduler.UnobservedTaskException -= OnUnobserved;
		}
	}

	// Lets a call expire at the bound and makes it fail afterwards; nothing of the call is reachable when this returns, so the runtime can collect it.
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static async Task ExpireAndFailAsync(string message)
	{
		ManualTimeProvider time = new();
		TaskCompletionSource<int> call = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<(bool Expired, int Result)> waiting = Bounded(time, _ => new ValueTask<int>(call.Task), CancellationToken.None).AsTask();
		time.Advance(_bound);
		(bool expired, _) = await waiting.WaitAsync(_hangBound, TimeProvider.System, Ct);
		Assert.True(expired);
		_ = call.TrySetException(new InvalidOperationException(message));
	}

	/// <summary>
	/// Verifies that a wait with a bound needs a call to start, a bound and a component.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task WaitAsync_WithABound_RefusesMissingArguments()
	{
		// Arrange
		CallBound bound = new(_bound, new ManualTimeProvider(), logger: null);
		Func<int, CancellationToken, ValueTask<int>> start = static (_, _) => new ValueTask<int>(1);

		// Act and Assert
		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await AbandonableCalls.WaitAsync(0, (Func<int, CancellationToken, ValueTask<int>>)null!, bound, AbandonableCalls.GATE, Ct));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await AbandonableCalls.WaitAsync(0, start, null!, AbandonableCalls.GATE, Ct));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await AbandonableCalls.WaitAsync(0, start, bound, null!, Ct));
	}

	#endregion
}
