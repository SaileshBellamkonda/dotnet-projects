// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of what the connect retry loop does with a wait that a custom <see cref="IConnectRetryPolicy"/> answers with a negative duration: the loop waits for nothing and tells the observer about no wait.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectRetryLoopNegativeDelayTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a negative wait of the policy (including the value that means "wait for ever" for a timer) is waited as zero: the next attempt follows at once on a clock that does not move, and the observer hears of a wait of zero.
	/// </summary>
	/// <param name="delayMilliseconds">The wait the policy answers, in milliseconds.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(-5)]
	[InlineData(-1)]
	public async Task RunAsync_WhenThePolicyAnswersANegativeWait_WaitsForNothing(int delayMilliseconds)
	{
		// Arrange
		NegativeDelayPolicy policy = new(TimeSpan.FromMilliseconds(delayMilliseconds));
		RecordingObserver observer = new();
		int calls = 0;

		// Act
		int result = await ConnectRetryLoop.RunAsync(
			policy,
			_time,
			_ => ++calls == 1 ? Task.FromException<int>(new DeviceConnectionException("down")) : Task.FromResult(calls),
			observer,
			Ct).WaitAsync(TimeSpan.FromSeconds(30), Ct);

		// Assert
		Assert.Equal(2, result);
		ConnectRetry retry = Assert.Single(observer.Retries);
		Assert.Equal(1, retry.Attempt);
		Assert.Equal(2, retry.MaxAttempts);
		Assert.Equal(TimeSpan.Zero, retry.Delay);
		Assert.Equal(TimeSpan.Zero, _time.Elapsed);
	}

	/// <summary>A policy that allows two attempts, treats every failure as transient, and answers every wait with the same duration, which a test sets to a negative one.</summary>
	/// <param name="delay">The wait the policy answers after each failed attempt.</param>
	private sealed class NegativeDelayPolicy(TimeSpan delay) : IConnectRetryPolicy
	{
		public int MaxAttempts => 2;

		public bool IsTransient(Exception exception) => true;

		public TimeSpan DelayAfter(int attempt, Exception failure) => delay;
	}

	/// <summary>An observer that keeps every repeat the loop tells it about, in order.</summary>
	private sealed class RecordingObserver : IConnectRetryObserver
	{
		private readonly List<ConnectRetry> _retries = [];

		public IReadOnlyList<ConnectRetry> Retries => _retries;

		public void Retrying(ConnectRetry retry) => _retries.Add(retry);
	}
}
