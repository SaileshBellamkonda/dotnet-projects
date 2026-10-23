// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of the loop of the client (<see cref="ConnectRetryLoop"/>), with a test policy that answers its questions: which failures are repeated, how long it waits, what it does with a cancellation, and that the policy of the
/// core repeats nothing. The policy of the resilience package, and what it decides, is tested in the tests of that package.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectRetryPolicyTests
{
	private readonly ManualTimeProvider _time = new();

	private readonly RecordingObserver _observer = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static TestConnectRetryPolicy Policy(int attempts, int initialMilliseconds = 100, int maxMilliseconds = 1000) =>
		new(attempts, TimeSpan.FromMilliseconds(initialMilliseconds), TimeSpan.FromMilliseconds(maxMilliseconds));

	/// <summary>
	/// Verifies that with the default of one attempt a transient failure is thrown as it is and nothing is repeated.
	/// </summary>
	[Fact]
	public async Task RunAsync_WithOneAttempt_NeverRepeats()
	{
		// Arrange
		SingleAttemptConnectRetryPolicy policy = SingleAttemptConnectRetryPolicy.Instance;
		Failing connect = new(5, static () => new DeviceConnectionException("down"));

		// Act
		DeviceConnectionException error = await Assert.ThrowsAsync<DeviceConnectionException>(() => ConnectRetryLoop.RunAsync(policy, _time, connect.RunAsync, _observer, Ct));

		// Assert
		Assert.Equal("down", error.Message);
		Assert.Equal(1, connect.Calls);
		Assert.Empty(_observer.Retries);
	}

	/// <summary>
	/// Verifies that a transient failure is repeated until an attempt succeeds, and that the observer hears of each repeat before the wait.
	/// </summary>
	[Fact]
	public async Task RunAsync_WithATransientFailure_RepeatsUntilItSucceeds()
	{
		// Arrange
		TestConnectRetryPolicy policy = Policy(attempts: 4);
		Failing connect = new(2, static () => new DeviceConnectionException("down"));

		// Act
		Task<int> run = ConnectRetryLoop.RunAsync(policy, _time, connect.RunAsync, _observer, Ct);
		int result = await RunToCompletionAsync(run);

		// Assert
		Assert.Equal(3, result);
		Assert.Equal(3, connect.Calls);
		Assert.Equal([(1, 4, TimeSpan.FromMilliseconds(100)), (2, 4, TimeSpan.FromMilliseconds(200))], _observer.Retries.Select(static retry => (retry.Attempt, retry.MaxAttempts, retry.Delay)));
	}

	/// <summary>
	/// Verifies that the last failure is thrown, as it is, when every attempt fails.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenEveryAttemptFails_ThrowsTheLastFailure()
	{
		// Arrange
		TestConnectRetryPolicy policy = Policy(attempts: 3);
		int number = 0;
		Failing connect = new(10, () => new DeviceConnectTimeoutException($"timeout {++number}"));

		// Act
		Task<int> run = ConnectRetryLoop.RunAsync(policy, _time, connect.RunAsync, _observer, Ct);
		DeviceConnectTimeoutException error = await Assert.ThrowsAsync<DeviceConnectTimeoutException>(() => RunToCompletionAsync(run));

		// Assert
		Assert.Equal("timeout 3", error.Message);
		Assert.Equal(3, connect.Calls);
		Assert.Equal(2, _observer.Retries.Count);
	}

	/// <summary>
	/// Verifies that a failure that must not be repeated is thrown after the first attempt, without a wait.
	/// </summary>
	[Fact]
	public async Task RunAsync_WithARejectedLogin_ThrowsAtOnce()
	{
		// Arrange
		TestConnectRetryPolicy policy = Policy(attempts: 5);
		Failing connect = new(5, static () => new DeviceAuthenticationException("rejected"));

		// Act
		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => ConnectRetryLoop.RunAsync(policy, _time, connect.RunAsync, _observer, Ct));

		// Assert
		Assert.Equal(1, connect.Calls);
		Assert.Empty(_observer.Retries);
		Assert.Equal(TimeSpan.Zero, _time.Elapsed);
	}

	/// <summary>
	/// Verifies that a cancellation during the wait between two attempts ends the step at once, with the cancellation, and makes no further attempt.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenCancelledDuringTheWait_EndsAtOnce()
	{
		// Arrange
		TestConnectRetryPolicy policy = Policy(attempts: 4, initialMilliseconds: 60_000, maxMilliseconds: 60_000);
		Failing connect = new(5, static () => new DeviceConnectionException("down"));
		using CancellationTokenSource cancellation = new();
		Task<int> run = ConnectRetryLoop.RunAsync(policy, _time, connect.RunAsync, _observer, cancellation.Token);
		await Task.Yield();

		// Act
		await cancellation.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);

		// Assert: the observer was told of the repeat before the wait began, so it knew of it while the step was waiting.
		Assert.Equal(1, connect.Calls);
		Assert.Equal(TimeSpan.Zero, _time.Elapsed);
		ConnectRetry retry = Assert.Single(_observer.Retries);
		Assert.Equal((1, 4, TimeSpan.FromMinutes(1)), (retry.Attempt, retry.MaxAttempts, retry.Delay));
	}

	/// <summary>
	/// Verifies that an observer that throws on every repeat neither stops the repeats nor replaces the failure: the step makes every attempt, the observer is told of each repeat, and the failure of the last attempt is thrown as it is.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheObserverThrows_StillRepeats_AndThrowsTheLastFailure()
	{
		// Arrange
		TestConnectRetryPolicy policy = Policy(attempts: 3);
		ThrowingConnectRetryObserver observer = new(new InvalidOperationException("the telemetry is down"));
		int number = 0;
		Failing connect = new(10, () => new DeviceConnectTimeoutException($"timeout {++number}"));

		// Act
		Task<int> run = ConnectRetryLoop.RunAsync(policy, _time, connect.RunAsync, observer, Ct);
		DeviceConnectTimeoutException error = await Assert.ThrowsAsync<DeviceConnectTimeoutException>(() => RunToCompletionAsync(run));

		// Assert
		Assert.Equal("timeout 3", error.Message);
		Assert.Equal(3, connect.Calls);
		Assert.Equal(2, observer.Calls);
	}

	/// <summary>
	/// Verifies that a cancellation thrown by the observer while the caller's token is live is a failure of the hook like any other: it is swallowed, the step makes every attempt, and the failure of the last attempt is
	/// thrown as it is.
	/// </summary>
	/// <param name="taskCanceled"><see langword="true"/> for a <see cref="TaskCanceledException"/>, <see langword="false"/> for an <see cref="OperationCanceledException"/>.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task RunAsync_WhenTheObserverThrowsACancellationWhileTheTokenIsLive_StillRepeats_AndThrowsTheLastFailure(bool taskCanceled)
	{
		// Arrange
		TestConnectRetryPolicy policy = Policy(attempts: 3);
		Exception hook = taskCanceled ? new TaskCanceledException("the observer timed out") : new OperationCanceledException("the observer was cancelled");
		ThrowingConnectRetryObserver observer = new(hook);
		int number = 0;
		Failing connect = new(10, () => new DeviceConnectTimeoutException($"timeout {++number}"));

		// Act
		Task<int> run = ConnectRetryLoop.RunAsync(policy, _time, connect.RunAsync, observer, Ct);
		DeviceConnectTimeoutException error = await Assert.ThrowsAsync<DeviceConnectTimeoutException>(() => RunToCompletionAsync(run));

		// Assert
		Assert.Equal("timeout 3", error.Message);
		Assert.Equal(3, connect.Calls);
		Assert.Equal(2, observer.Calls);
	}

	/// <summary>
	/// Verifies that when the caller's token is cancelled while the observer runs, the cancellation the observer throws is the one that ends the step: the exception is the observer's own, after the first attempt.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheCallerCancelsAsTheObserverThrowsACancellation_EndsTheStepWithThatCancellation()
	{
		// Arrange
		TestConnectRetryPolicy policy = Policy(attempts: 3);
		using CancellationTokenSource cancellation = new();
		OperationCanceledException hook = new("the observer was cancelled");
		ThrowingConnectRetryObserver observer = new(hook, cancellation.Cancel);
		Failing connect = new(10, static () => new DeviceConnectionException("down"));

		// Act: the clock is advanced, so a loop that swallowed the cancellation and went on would end with another exception, and the assertions would fail instead of the step never ending.
		Task<int> run = ConnectRetryLoop.RunAsync(policy, _time, connect.RunAsync, observer, cancellation.Token);
		OperationCanceledException thrown = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RunToCompletionAsync(run));

		// Assert
		Assert.Same(hook, thrown);
		Assert.Equal(1, connect.Calls);
		Assert.Equal(1, observer.Calls);
	}

	/// <summary>
	/// Verifies that only a cancellation of the caller escapes the guard: an observer that throws another failure after the caller cancelled is swallowed too, and the step ends with the cancellation of the caller (here the one of the
	/// wait), not with the failure of the observer.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheCallerCancelsAsTheObserverThrowsAnotherFailure_EndsTheStepWithTheCancellationOfTheCaller()
	{
		// Arrange
		TestConnectRetryPolicy policy = Policy(attempts: 3);
		using CancellationTokenSource cancellation = new();
		InvalidOperationException hook = new("the telemetry is down");
		ThrowingConnectRetryObserver observer = new(hook, cancellation.Cancel);
		Failing connect = new(10, static () => new DeviceConnectionException("down"));

		// Act
		Task<int> run = ConnectRetryLoop.RunAsync(policy, _time, connect.RunAsync, observer, cancellation.Token);
		OperationCanceledException thrown = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => RunToCompletionAsync(run));

		// Assert
		Assert.NotSame(hook, thrown);
		Assert.Equal(1, connect.Calls);
		Assert.Equal(1, observer.Calls);
	}

	/// <summary>
	/// Verifies that a repeat refuses a missing failure.
	/// </summary>
	[Fact]
	public void ConnectRetry_WithAMissingFailure_Throws()
	{
		// Act
		ArgumentNullException error = Assert.Throws<ArgumentNullException>(() => new ConnectRetry(1, 3, TimeSpan.Zero, null!));

		// Assert
		Assert.Equal("failure", error.ParamName);
	}

	/// <summary>
	/// Verifies that a repeat does not print the failure it carries: the text of a repeat is the plain type name, because only the sanitized description of a failure may be recorded.
	/// </summary>
	[Fact]
	public void ConnectRetry_ToString_DoesNotPrintTheFailure()
	{
		// Arrange
		DeviceConnectionException failure = new("refused by 10.9.8.7");
		ConnectRetry retry = new(1, 3, TimeSpan.FromMilliseconds(100), failure);

		// Act
		string? text = retry.ToString();

		// Assert
		Assert.Equal("GoldBull.NetTiller.Core.Connections.ConnectRetry", text);
		Assert.Equal((1, 3, TimeSpan.FromMilliseconds(100)), (retry.Attempt, retry.MaxAttempts, retry.Delay));
		Assert.Same(failure, retry.Failure);
	}

	/// <summary>
	/// Verifies that a cancellation of the attempt itself is thrown, not repeated.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheAttemptIsCancelled_DoesNotRepeat()
	{
		// Arrange
		TestConnectRetryPolicy policy = Policy(attempts: 4);
		using CancellationTokenSource cancellation = new();
		int calls = 0;

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ConnectRetryLoop.RunAsync<int>(
			policy,
			_time,
			async token =>
			{
				calls++;
				await cancellation.CancelAsync();
				token.ThrowIfCancellationRequested();
				return 0;
			},
			_observer,
			cancellation.Token));

		// Assert
		Assert.Equal(1, calls);
	}

	/// <summary>
	/// Verifies that a transient failure that arrives after the caller cancelled is thrown as it is and is not repeated or counted as a repeat: the caller has given up.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheTokenIsCancelledAsTheAttemptFails_ThrowsTheFailureWithoutARepeat()
	{
		// Arrange
		TestConnectRetryPolicy policy = Policy(attempts: 4);
		using CancellationTokenSource cancellation = new();
		DeviceConnectionException failure = new("down");
		int calls = 0;

		// Act
		DeviceConnectionException thrown = await Assert.ThrowsAsync<DeviceConnectionException>(() => ConnectRetryLoop.RunAsync<int>(
			policy,
			_time,
			async _ =>
			{
				calls++;
				await cancellation.CancelAsync();
				throw failure;
			},
			_observer,
			cancellation.Token));

		// Assert
		Assert.Same(failure, thrown);
		Assert.Equal(1, calls);
		Assert.Empty(_observer.Retries);
	}

	/// <summary>
	/// Verifies that an observer is optional.
	/// </summary>
	[Fact]
	public async Task RunAsync_WithoutAnObserver_StillRepeats()
	{
		// Arrange
		TestConnectRetryPolicy policy = Policy(attempts: 2);
		Failing connect = new(1, static () => new DeviceConnectionException("down"));

		// Act
		int result = await RunToCompletionAsync(ConnectRetryLoop.RunAsync(policy, _time, connect.RunAsync, observer: null, Ct));

		// Assert
		Assert.Equal(2, result);
	}

	/// <summary>
	/// Verifies that the policy of the core allows one attempt, calls no failure transient, waits for nothing, and records nothing about a repeat: it answers the questions of the loop the way a policy of one attempt must.
	/// </summary>
	[Fact]
	public void SingleAttemptConnectRetryPolicy_AllowsOneAttemptAndRepeatsNothing()
	{
		// Arrange
		IConnectRetryPolicy policy = SingleAttemptConnectRetryPolicy.Instance;
		NetTillerTelemetry telemetry = new(meterFactory: null, _time);

		// Act
		bool connection = policy.IsTransient(new DeviceConnectionException("down"));
		bool timeout = policy.IsTransient(new DeviceConnectTimeoutException("slow"));
		TimeSpan delay = policy.DelayAfter(1, new DeviceConnectionException("down"));
		IConnectRetryObserver? observer = policy.CreateObserver(telemetry, "linux", span: null, logger: null);

		// Assert
		Assert.Equal(1, policy.MaxAttempts);
		Assert.False(connection);
		Assert.False(timeout);
		Assert.Equal(TimeSpan.Zero, delay);
		Assert.Null(observer);
	}

	/// <summary>
	/// Verifies that the policy of the core refuses a missing failure, as every member of a policy that takes one does.
	/// </summary>
	[Fact]
	public void SingleAttemptConnectRetryPolicy_WithAMissingFailure_Throws()
	{
		// Arrange
		SingleAttemptConnectRetryPolicy policy = SingleAttemptConnectRetryPolicy.Instance;

		// Act
		ArgumentNullException transient = Assert.Throws<ArgumentNullException>(() => policy.IsTransient(null!));
		ArgumentNullException delay = Assert.Throws<ArgumentNullException>(() => policy.DelayAfter(1, null!));

		// Assert
		Assert.Equal("exception", transient.ParamName);
		Assert.Equal("failure", delay.ParamName);
	}

	private async Task<T> RunToCompletionAsync<T>(Task<T> run)
	{
		await _time.AdvanceUntilCompletedAsync(run, TimeSpan.FromMilliseconds(100));
		return await run;
	}

	private sealed class Failing(int failures, Func<Exception> failure)
	{
		public int Calls { get; private set; }

		public Task<int> RunAsync(CancellationToken cancellationToken)
		{
			Calls++;
			return Calls <= failures ? throw failure() : Task.FromResult(Calls);
		}
	}

	private sealed class RecordingObserver : IConnectRetryObserver
	{
		private readonly List<ConnectRetry> _retries = [];

		public List<ConnectRetry> Retries => _retries;

		public void Retrying(ConnectRetry retry) => _retries.Add(retry);
	}
}
