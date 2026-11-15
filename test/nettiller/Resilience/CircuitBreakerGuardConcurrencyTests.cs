// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Resilience.CircuitBreakerFixtures;

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// The circuit breaker under callers that arrive together: exactly one probe is let through while the circuit is half-open, the count of failures stays exact, and the table keeps its bound. The callers are released by a gate, never by a sleep, and the clock is fake.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CircuitBreakerGuardConcurrencyTests
{
	private const int CALLERS = 16;

	private const int ROUNDS = 200;

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>Starts the callers, which all wait at a gate, then opens the gate and waits for them.</summary>
	/// <typeparam name="T">What each caller returns.</typeparam>
	/// <param name="callers">How many callers.</param>
	/// <param name="work">What a caller does once the gate is open; it receives the number of the caller.</param>
	/// <returns>What the callers returned, in the order of their numbers.</returns>
	private static async Task<T[]> TogetherAsync<T>(int callers, Func<int, Task<T>> work)
	{
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<T>[] started = [.. Enumerable.Range(0, callers).Select(number => Task.Run(
			async () =>
			{
				await gate.Task;
				return await work(number);
			},
			Ct))];
		gate.SetResult();
		return await Task.WhenAll(started);
	}

	/// <summary>
	/// Verifies that when many attempts are asked about at once while the circuit is half-open, exactly one is let through as the probe, in every one of many rounds, each with a circuit of its own.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EvaluateAsync_FromManyCallersAtOnceInHalfOpen_LetsExactlyOneThrough()
	{
		for (int round = 0; round < ROUNDS; round++)
		{
			// Arrange
			ManualTimeProvider time = new();
			CircuitBreakerGuard guard = Guard(time);
			await OpenAsync(guard, DEVICE);
			time.Advance(TimeSpan.FromSeconds(30));

			// Act
			bool[] allowed = await TogetherAsync(CALLERS, async _ => (await guard.EvaluateAsync(Attempt(), Ct)).Allowed);

			// Assert
			Assert.Equal(1, allowed.Count(static one => one));
			Assert.Equal(BreakerState.HalfOpen, guard.StateOf(DEVICE));
		}
	}

	/// <summary>
	/// Verifies that the count of failures is exact under callers that report together, in every one of many rounds: with a threshold of 81, one failure and then 80 failures from eight callers open the circuit, and with a threshold of 82 the same failures leave it closed.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_FromManyCallersAtOnce_CountsEveryFailureOnceAndNoMore()
	{
		for (int round = 0; round < ROUNDS; round++)
		{
			// Arrange
			CircuitBreakerGuard opens = Guard(new ManualTimeProvider(), threshold: 81);
			CircuitBreakerGuard stays = Guard(new ManualTimeProvider(), threshold: 82);
			CircuitBreakerGuard[] both = [opens, stays];
			foreach (CircuitBreakerGuard guard in both)
			{
				await FailAsync(guard, DEVICE, 1);
			}

			// Act
			foreach (CircuitBreakerGuard guard in both)
			{
				_ = await TogetherAsync(8, async _ =>
				{
					await FailAsync(guard, DEVICE, 10);
					return 0;
				});
			}

			// Assert
			Assert.Equal(BreakerState.Open, opens.StateOf(DEVICE));
			Assert.Equal(BreakerState.Closed, stays.StateOf(DEVICE));
			Assert.True((await AskAsync(stays, Attempt())).Allowed);
		}
	}

	/// <summary>
	/// Verifies that the table keeps its bound and the guard its consistency under callers that fail many devices at once: sixteen callers failing 100 devices each, with a limit of eight, leave exactly eight.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ObserveAsync_FromManyCallersForManyDevices_KeepsTheBound()
	{
		// Arrange
		CircuitBreakerGuard guard = Guard(new ManualTimeProvider(), threshold: 3, capacity: 8);

		// Act
		_ = await TogetherAsync(CALLERS, async caller =>
		{
			for (int device = 0; device < 100; device++)
			{
				await FailAsync(guard, $"device-{caller}-{device}:22", 1);
				_ = await guard.EvaluateAsync(Attempt($"device-{caller}-{device}:22"), Ct);
			}

			return 0;
		});

		// Assert
		Assert.Equal(8, guard.TrackedDevices);
	}
}
