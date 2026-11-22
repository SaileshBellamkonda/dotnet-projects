// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// Tests that <see cref="NetTillerStepExecutor"/> stops waiting for a body that does not observe its token: once the deadline has cancelled the token and the body has had the time a cancelled Core operation needs to
/// close its connection, the step ends with the timeout, the body is abandoned, and a failure it raises later is observed and dropped.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerStepExecutorAbandonTests
{
	private const string OPERATION = NetTillerOperations.COMMAND_SEND;

	private static readonly TimeSpan _stepTimeout = TimeSpan.FromMinutes(5);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static NetTillerStepExecutor NewExecutor(ManualTimeProvider time) =>
		TestHarness.Executor(TestHarness.StepOptions(options => options.StepTimeout = _stepTimeout), timeProvider: time);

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
		NetTillerStepExecutor executor = NewExecutor(time);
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
			CancellationToken.None,
			commitRequested: commitRequested);

		// Act
		time.Advance(_stepTimeout);
		await Task.Delay(20, Ct);
		bool endedAtTheDeadline = running.IsCompleted;
		time.Advance(grace - TimeSpan.FromMilliseconds(1));
		await Task.Delay(20, Ct);
		bool endedBeforeTheGraceWasOver = running.IsCompleted;
		time.Advance(TimeSpan.FromMilliseconds(1));
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => running.WaitAsync(TimeSpan.FromSeconds(5), Ct));

		// Assert
		Assert.True(observed.IsCancellationRequested);
		Assert.False(endedAtTheDeadline);
		Assert.False(endedBeforeTheGraceWasOver);
		Assert.True(NetTillerFailure.TryGetCode(failure, out string? code));
		Assert.Equal(expectedCode, code);
		Assert.Equal(0, time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that a body that ignores its token but ends during its grace is not abandoned: its result is the result of the step.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheBodyEndsDuringItsGrace_ReturnsItsResult()
	{
		// Arrange
		ManualTimeProvider time = new();
		NetTillerStepExecutor executor = NewExecutor(time);
		TaskCompletionSource<int> gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<int> running = executor.RunAsync<int>(OPERATION, null, async _ => await gate.Task.ConfigureAwait(false), CancellationToken.None);

		// Act
		time.Advance(_stepTimeout);
		await Task.Delay(20, Ct);
		gate.SetResult(7);
		int result = await running.WaitAsync(TimeSpan.FromSeconds(5), Ct);

		// Assert
		Assert.Equal(7, result);
	}

	/// <summary>
	/// Verifies that a failure the abandoned body raises later is observed and dropped: it does not surface as an unobserved task exception, and it does not change the outcome of the step.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheAbandonedBodyFailsLater_ObservesAndDropsTheFailure()
	{
		// Arrange
		const string LATE = "the abandoned body failed late";
		ManualTimeProvider time = new();
		NetTillerStepExecutor executor = NewExecutor(time);
		TaskCompletionSource<int> gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		int unobserved = 0;
		void OnUnobserved(object? sender, UnobservedTaskExceptionEventArgs args)
		{
			if (args.Exception.InnerExceptions.Any(static inner => string.Equals(inner.Message, LATE, StringComparison.Ordinal)))
			{
				_ = Interlocked.Increment(ref unobserved);
			}

			args.SetObserved();
		}

		TaskScheduler.UnobservedTaskException += OnUnobserved;
		try
		{
			Task<int> running = executor.RunAsync<int>(OPERATION, null, async _ => await gate.Task.ConfigureAwait(false), CancellationToken.None);
			time.Advance(_stepTimeout + executor.CoreOptions.SessionCloseTimeout);
			StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => running.WaitAsync(TimeSpan.FromSeconds(5), Ct));

			// Act
			gate.SetException(new InvalidOperationException(LATE));
			await Task.Delay(50, Ct);
			for (int round = 0; round < 3; round++)
			{
				GC.Collect();
				GC.WaitForPendingFinalizers();
			}

			// Assert
			Assert.True(NetTillerFailure.TryGetCode(failure, out string? code));
			Assert.Equal(DeviceErrorCodes.TIMEOUT, code);
			Assert.DoesNotContain(LATE, failure.Message, StringComparison.Ordinal);
			Assert.Equal(0, Volatile.Read(ref unobserved));
		}
		finally
		{
			TaskScheduler.UnobservedTaskException -= OnUnobserved;
		}
	}

	/// <summary>
	/// Verifies that when the engine cancels a step whose body ignores the cancellation, the step ends, after the same time, with the cancellation that carries the token of the engine and not with a NetTiller failure.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheEngineCancelsAndTheBodyIgnoresIt_ThrowsTheCancellationOfTheEngine()
	{
		// Arrange
		ManualTimeProvider time = new();
		NetTillerStepExecutor executor = NewExecutor(time);
		TaskCompletionSource<int> gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		using CancellationTokenSource engine = new();
		Task<int> running = executor.RunAsync<int>(OPERATION, null, async _ => await gate.Task.ConfigureAwait(false), engine.Token);

		// Act
		await engine.CancelAsync();
		time.Advance(_stepTimeout + executor.CoreOptions.SessionCloseTimeout);
		OperationCanceledException cancellation = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running.WaitAsync(TimeSpan.FromSeconds(5), Ct));

		// Assert
		Assert.Equal(engine.Token, cancellation.CancellationToken);
	}
}
