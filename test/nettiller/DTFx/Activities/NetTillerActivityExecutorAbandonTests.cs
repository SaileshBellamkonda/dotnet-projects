// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Tests that <see cref="NetTillerActivityExecutor"/> stops waiting for a body that does not observe its token: once the deadline has cancelled the token and the body has had the time a cancelled Core operation needs to
/// close its connection, the activity ends with the timeout, the body is abandoned, and a failure it raises later is observed and dropped.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerActivityExecutorAbandonTests
{
	private const string OPERATION = NetTillerOperations.COMMAND_SEND;

	private const string LATE_FAILURE = "the abandoned body failed late";

	private static readonly TimeSpan _activityTimeout = TimeSpan.FromMinutes(5);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static NetTillerActivityExecutor NewExecutor(ManualTimeProvider time) =>
		TestHarness.Executor(TestHarness.ActivityOptions(options => options.ActivityTimeout = _activityTimeout), timeProvider: time);

	/// <summary>
	/// Verifies that a body that ignores its token is given the time to close its connection after the deadline and is abandoned after that, with the timeout code (the commit-unknown code when a commit
	/// may have been sent), without any real waiting.
	/// </summary>
	/// <param name="commitRequested">Whether the operation may commit.</param>
	/// <param name="expectedCode">The expected code.</param>
	[Theory]
	[InlineData(false, DeviceErrorCodes.TIMEOUT)]
	[InlineData(true, DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN)]
	public async Task RunAsync_WhenTheBodyIgnoresItsToken_FailsWithTheTimeoutOnceTheBodyHadItsGrace(bool commitRequested, string expectedCode)
	{
		// Arrange
		ManualTimeProvider time = new();
		NetTillerActivityExecutor executor = NewExecutor(time);
		TimeSpan grace = executor.CoreOptions.SessionCloseTimeout;
		TaskCompletionSource<int> gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		CancellationToken observed = default;
		Task<int> running = executor.RunAsync<int>(
			OPERATION,
			null,
			async token =>
			{
				observed = token;
				return await gate.Task.ConfigureAwait(false);
			},
			commitRequested: commitRequested);

		// The timers of the deadline and of the wait for the body are armed. Each is released inside Advance when it fires, so the count tells which of them has fired.
		int armed = time.LiveTimerCount;

		// Act
		time.Advance(_activityTimeout);
		int armedAtTheDeadline = time.LiveTimerCount;
		bool endedAtTheDeadline = running.IsCompleted;
		time.Advance(grace - TimeSpan.FromMilliseconds(1));
		int armedBeforeTheGraceWasOver = time.LiveTimerCount;
		bool endedBeforeTheGraceWasOver = running.IsCompleted;
		time.Advance(TimeSpan.FromMilliseconds(1));
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => running.WaitAsync(TimeSpan.FromSeconds(5), Ct));

		// Assert
		Assert.True(observed.IsCancellationRequested);
		Assert.Equal(2, armed);
		Assert.Equal(1, armedAtTheDeadline);
		Assert.Equal(1, armedBeforeTheGraceWasOver);
		Assert.False(endedAtTheDeadline);
		Assert.False(endedBeforeTheGraceWasOver);
		Assert.True(NetTillerFailure.TryGetCode(failure, out string? code));
		Assert.Equal(expectedCode, code);
		Assert.Equal(0, time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that a body that ignores its token but ends during its grace is not abandoned: its result is the result of the activity.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheBodyEndsDuringItsGrace_ReturnsItsResult()
	{
		// Arrange
		ManualTimeProvider time = new();
		NetTillerActivityExecutor executor = NewExecutor(time);
		TaskCompletionSource<int> gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<int> running = executor.RunAsync<int>(OPERATION, null, async _ => await gate.Task.ConfigureAwait(false));

		// Act
		time.Advance(_activityTimeout);
		int armedAtTheDeadline = time.LiveTimerCount;
		gate.SetResult(7);
		int result = await running.WaitAsync(TimeSpan.FromSeconds(5), Ct);

		// Assert: the wait for the body was still armed when the body ended.
		Assert.Equal(1, armedAtTheDeadline);
		Assert.Equal(7, result);
	}

	/// <summary>
	/// Verifies that a failure the abandoned body raises later is observed and dropped: it does not surface as an unobserved task exception, and it does not change the outcome of the activity. Only the finalizer of a task that
	/// was collected can report its failure as unobserved, so the test first shows that the task of the body was collected.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheAbandonedBodyFailsLater_ObservesAndDropsTheFailure()
	{
		// Arrange
		int unobserved = 0;
		void OnUnobserved(object? sender, UnobservedTaskExceptionEventArgs args)
		{
			if (args.Exception.InnerExceptions.Any(static inner => string.Equals(inner.Message, LATE_FAILURE, StringComparison.Ordinal)))
			{
				_ = Interlocked.Increment(ref unobserved);
			}

			args.SetObserved();
		}

		TaskScheduler.UnobservedTaskException += OnUnobserved;
		try
		{
			// Act
			(WeakReference body, DurableTaskFailureException failure) = await AbandonABodyAndFailItAsync();
			long start = Stopwatch.GetTimestamp();
			while (body.IsAlive && Stopwatch.GetElapsedTime(start) < TimeSpan.FromSeconds(30))
			{
				await Task.Yield();
				GC.Collect();
				GC.WaitForPendingFinalizers();
			}

			// The finalizer that reports an unobserved failure is queued by the collection that found the task unreachable.
			GC.Collect();
			GC.WaitForPendingFinalizers();

			// Assert
			Assert.False(body.IsAlive, "The task of the abandoned body was not collected, so nothing was proved about its failure.");
			Assert.Equal(0, Volatile.Read(ref unobserved));
			Assert.True(NetTillerFailure.TryGetCode(failure, out string? code));
			Assert.Equal(DeviceErrorCodes.TIMEOUT, code);
			Assert.DoesNotContain(LATE_FAILURE, failure.Message, StringComparison.Ordinal);
		}
		finally
		{
			TaskScheduler.UnobservedTaskException -= OnUnobserved;
		}
	}

	// A method of its own, so that no local of the test keeps the task of the body reachable.
	private static async Task<(WeakReference Body, DurableTaskFailureException Failure)> AbandonABodyAndFailItAsync()
	{
		ManualTimeProvider time = new();
		NetTillerActivityExecutor executor = NewExecutor(time);
		TaskCompletionSource<int> gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource failing = new(TaskCreationOptions.RunContinuationsAsynchronously);
		WeakReference? body = null;
		Task<int> running = executor.RunAsync<int>(
			OPERATION,
			null,
			_ =>
			{
				Task<int> started = AwaitTheGateAsync(gate.Task, failing);
				body = new WeakReference(started);
				return started;
			});

		time.Advance(_activityTimeout + executor.CoreOptions.SessionCloseTimeout);
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => running.WaitAsync(TimeSpan.FromSeconds(5), Ct)).ConfigureAwait(false);
		gate.SetException(new InvalidOperationException(LATE_FAILURE));
		await failing.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct).ConfigureAwait(false);

		return (body!, failure);
	}

	private static async Task<int> AwaitTheGateAsync(Task<int> gate, TaskCompletionSource failing)
	{
		try
		{
			return await gate.ConfigureAwait(false);
		}
		finally
		{
			_ = failing.TrySetResult();
		}
	}
}
