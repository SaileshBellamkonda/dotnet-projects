// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.TestDoubles;
using static GoldBull.NetTiller.Resilience.TokenBucketFixtures;

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// Stress tests of the token bucket guard: many threads ask for the same bucket at once, released together by a gate, over a clock that does not move, so the count of tokens that were handed out is exact whatever the interleaving.
/// </summary>
/// <remarks>
/// The clock is frozen on purpose, so that the count is exact. The tests therefore prove the lock (a guard that read or wrote a bucket outside it hands out too many tokens, which every mutant of the lock did), not the refill under a moving clock: that is proved one
/// thread at a time by the tests of the guard. The race is a matter of chance, so a test is not certain to fail for a lock that is removed; the mutants of the lock were each killed on every run.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TokenBucketConcurrencyTests
{
	private const int WORKERS = 16;

	private const int QUESTIONS_PER_WORKER = 500;

	/// <summary>
	/// Verifies that sixteen threads that ask at once for the bucket of one device are given exactly as many tokens as the burst holds, no more and no fewer, and that every other question is refused and counted.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 60_000)]
	public async Task Evaluate_FromManyThreadsForOneDevice_AllowsExactlyTheBurst()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		using RejectionCapture capture = new();
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 1000, refillSeconds: 3600, rejected: capture.Counter);
		ConnectionAttempt attempt = Attempt();
		int allowed = 0;

		// Act
		await RunTogetherAsync(WORKERS, async _ =>
		{
			for (int question = 0; question < QUESTIONS_PER_WORKER; question++)
			{
				if ((await AskAsync(guard, attempt)).Allowed)
				{
					_ = Interlocked.Increment(ref allowed);
				}
			}
		}, cancellationToken);

		// Assert
		Assert.Equal(1000, allowed);
		Assert.Equal((WORKERS * QUESTIONS_PER_WORKER) - 1000, capture.Total);
		Assert.Equal(1, guard.TrackedKeys);
	}

	/// <summary>
	/// Verifies that threads that ask for several devices at once leave every bucket with its own count: each device is given exactly its burst.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 60_000)]
	public async Task Evaluate_FromManyThreadsForSeveralDevices_AllowsEachDeviceItsBurstOnly()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 100, refillSeconds: 3600);
		int[] allowed = new int[8];

		// Act
		await RunTogetherAsync(WORKERS, async worker =>
		{
			for (int question = 0; question < QUESTIONS_PER_WORKER; question++)
			{
				int device = (worker + question) % allowed.Length;
				if ((await AskAsync(guard, Attempt($"edge-{device}"))).Allowed)
				{
					_ = Interlocked.Increment(ref allowed[device]);
				}
			}
		}, cancellationToken);

		// Assert
		Assert.Equal([100, 100, 100, 100, 100, 100, 100, 100], allowed);
		Assert.Equal(8, guard.TrackedKeys);
	}

	/// <summary>
	/// Verifies that tokens that are taken and given back at the same time are not lost or made up: after threads that ask and give each token back, the bucket holds exactly its burst.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 60_000)]
	public async Task Observe_AlongsideEvaluate_ConservesTheTokensOfTheBucket()
	{
		// Arrange
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, burst: 10, refillSeconds: 3600);
		ConnectionAttempt attempt = Attempt();

		// Act
		await RunTogetherAsync(WORKERS, async _ =>
		{
			for (int question = 0; question < QUESTIONS_PER_WORKER; question++)
			{
				if ((await AskAsync(guard, attempt)).Allowed)
				{
					await TellAsync(guard, attempt, ConnectionAttemptResult.NotAttempted);
				}
			}
		}, cancellationToken);
		int allowed = await AllowedInARowAsync(guard, attempt);

		// Assert
		Assert.Equal(10, allowed);
	}

	// Starts the workers, holds them at a gate that opens as soon as they have all been started, and waits for all of them to end: the workers run on the pool and contend for the guard, which the tests of the lock prove.
	private static async Task RunTogetherAsync(int workers, Func<int, Task> work, CancellationToken cancellationToken)
	{
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task[] running = [.. Enumerable.Range(0, workers).Select(worker => Task.Run(async () =>
		{
			await gate.Task;
			await work(worker);
		}, cancellationToken))];

		_ = gate.TrySetResult();
		await Task.WhenAll(running);
	}
}
