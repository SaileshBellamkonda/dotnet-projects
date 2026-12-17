// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Core;

public sealed partial class FleetRunnerTests
{
	// ---------------------------------------------------------------- stop after the first failure

	/// <summary>
	/// Verifies that <see cref="FleetOptions.StopOnFirstFailure"/> starts no further target: with one place, the target after the failure and all that follow are <see cref="FleetOutcome.Skipped"/> and are never called.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WithStopOnFirstFailure_StartsNoFurtherTarget()
	{
		// Arrange
		FleetClientDouble client = new();
		FleetRunner runner = new(client, _time);

		Task<int> Operation(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken) =>
			IndexOf(target) == 1 ? Task.FromException<int>(new InvalidOperationException("device 1 failed")) : Task.FromResult(IndexOf(target));

		// Act
		IReadOnlyList<FleetResult<int>> results = await runner.RunAsync(Targets(5), Operation, new FleetOptions { MaxDegreeOfParallelism = 1, StopOnFirstFailure = true }, Ct);

		// Assert
		Assert.Equal([FleetOutcome.Succeeded, FleetOutcome.Failed, FleetOutcome.Skipped, FleetOutcome.Skipped, FleetOutcome.Skipped], results.Select(static result => result.Outcome));
		Assert.Equal(2, client.Calls.Count);
		Assert.All(results.Skip(2), static result =>
		{
			Assert.Null(result.StartedAt);
			Assert.Equal(TimeSpan.Zero, result.Duration);
			Assert.Null(result.Error);
		});
		Assert.Equal([0, 1, 2, 3, 4], results.Select(static result => result.Index));
	}

	/// <summary>
	/// Verifies that the targets which are already in flight when one fails go on to the end, and that the targets which were not started are skipped at once, before the targets in flight have ended.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunStreamingAsync_WithStopOnFirstFailure_LetsTheTargetsInFlightFinishAndSkipsTheRest()
	{
		// Arrange
		FleetClientDouble client = new();
		FleetRunner runner = new(client, _time);
		ConcurrencyProbe probe = new();
		TaskCompletionSource[] gates = [NewGate(), NewGate(), NewGate()];

		async Task<int> Operation(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken)
		{
			using IDisposable inside = probe.Enter();
			int index = IndexOf(target);
			await gates[index].Task.WaitAsync(cancellationToken);
			return index;
		}

		FleetOptions options = new() { MaxDegreeOfParallelism = 3, StopOnFirstFailure = true };
		await using IAsyncEnumerator<FleetResult<int>> stream = runner.RunStreamingAsync(Targets(5), Operation, options, Ct).GetAsyncEnumerator(Ct);

		// Act
		ValueTask<bool> first = stream.MoveNextAsync();
		await FleetWait.UntilAsync(() => probe.Current == 3, "three targets in flight");
		gates[1].SetException(new InvalidOperationException("device 1 failed"));
		_ = await first;
		FleetResult<int> failure = stream.Current;
		int callsAtTheFailure = client.Calls.Count;
		List<FleetResult<int>> skipped = [];
		for (int count = 0; count < 2; count++)
		{
			_ = await stream.MoveNextAsync();
			skipped.Add(stream.Current);
		}

		gates[0].SetResult();
		gates[2].SetResult();
		List<FleetResult<int>> finished = [];
		for (int count = 0; count < 2; count++)
		{
			_ = await stream.MoveNextAsync();
			finished.Add(stream.Current);
		}

		bool more = await stream.MoveNextAsync();

		// Assert
		Assert.Equal(1, failure.Index);
		Assert.Equal(FleetOutcome.Failed, failure.Outcome);
		Assert.Equal(3, callsAtTheFailure);
		Assert.Equal([3, 4], skipped.Select(static result => result.Index).Order());
		Assert.All(skipped, static result => Assert.Equal(FleetOutcome.Skipped, result.Outcome));
		Assert.Equal([0, 2], finished.Select(static result => result.Index).Order());
		Assert.All(finished, static result => Assert.Equal(FleetOutcome.Succeeded, result.Outcome));
		Assert.False(more);
		Assert.Equal(3, client.Calls.Count);
	}

	/// <summary>
	/// Verifies that a target that ran out of its time counts as a failure for <see cref="FleetOptions.StopOnFirstFailure"/>.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WithStopOnFirstFailure_CountsATimeoutAsAFailure()
	{
		// Arrange
		FleetClientDouble client = new();
		FleetRunner runner = new(client, _time);
		TaskCompletionSource never = NewGate();

		async Task<int> Operation(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken)
		{
			await never.Task.WaitAsync(cancellationToken);
			return IndexOf(target);
		}

		FleetOptions options = new() { MaxDegreeOfParallelism = 1, PerTargetTimeout = _halfMinute, StopOnFirstFailure = true };

		// Act
		Task<IReadOnlyList<FleetResult<int>>> run = runner.RunAsync(Targets(3), Operation, options, Ct);
		await _time.AdvanceUntilCompletedAsync(run, _halfMinute);
		IReadOnlyList<FleetResult<int>> results = await run;

		// Assert
		Assert.Equal([FleetOutcome.TimedOut, FleetOutcome.Skipped, FleetOutcome.Skipped], results.Select(static result => result.Outcome));
		Assert.Single(client.Calls);
	}

	/// <summary>
	/// Verifies that a target which a worker had already taken, but not yet started, when the failure that stops the run is recorded is skipped, and that the client is never called for it: a target is started only while the run has
	/// not stopped, so no call begins after a consumer has seen the failure that stopped the run.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunStreamingAsync_WithStopOnFirstFailure_SkipsATargetTakenBeforeTheFailureAndNotYetStarted()
	{
		// Arrange
		using ClockThatBlocksTheFirstRead clock = new(Ct);
		FleetClientDouble client = new();
		FleetRunner runner = new(client, clock);
		FleetOptions options = new() { MaxDegreeOfParallelism = 2, StopOnFirstFailure = true };

		Task<int> Operation(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken) =>
			Task.FromException<int>(new InvalidOperationException($"device {IndexOf(target)} failed"));

		await using IAsyncEnumerator<FleetResult<int>> stream = runner.RunStreamingAsync(Targets(3), Operation, options, Ct).GetAsyncEnumerator(Ct);

		// Act: one worker has taken a target and waits before it starts it, the other target fails and stops the run, and then the waiting worker goes on.
		ValueTask<bool> first = stream.MoveNextAsync();
		await FleetWait.UntilAsync(() => clock.IsBlocked, "one worker has taken a target and waits before it starts it");
		_ = await first;
		FleetResult<int> failure = stream.Current;
		_ = await stream.MoveNextAsync();
		FleetResult<int> notTaken = stream.Current;
		clock.Release();
		_ = await stream.MoveNextAsync();
		FleetResult<int> taken = stream.Current;
		bool more = await stream.MoveNextAsync();

		// Assert
		Assert.Equal(FleetOutcome.Failed, failure.Outcome);
		Assert.Equal(2, notTaken.Index);
		Assert.Equal(FleetOutcome.Skipped, notTaken.Outcome);
		Assert.Equal(FleetOutcome.Skipped, taken.Outcome);
		Assert.NotEqual(failure.Index, taken.Index);
		Assert.Null(taken.StartedAt);
		Assert.False(more);
		Assert.Single(client.Calls);
	}
}
