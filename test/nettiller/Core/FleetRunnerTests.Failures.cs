// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Core;

public sealed partial class FleetRunnerTests
{
	/// <summary>
	/// Verifies that a target that fails does not fail the run: its result is <see cref="FleetOutcome.Failed"/> with the exception, the value is the default, and the other targets are tried.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WhenOneTargetFails_ReportsItAndRunsTheOthers()
	{
		// Arrange
		FleetClientDouble client = new();
		FleetRunner runner = new(client, _time);
		InvalidOperationException failure = new("device 1 failed");

		Task<int> Operation(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken) =>
			IndexOf(target) == 1 ? Task.FromException<int>(failure) : Task.FromResult(IndexOf(target));

		// Act
		IReadOnlyList<FleetResult<int>> results = await runner.RunAsync(Targets(3), Operation, cancellationToken: Ct);

		// Assert
		Assert.Equal([FleetOutcome.Succeeded, FleetOutcome.Failed, FleetOutcome.Succeeded], results.Select(static result => result.Outcome));
		Assert.Same(failure, results[1].Error);
		Assert.Equal(0, results[1].Value);
		Assert.False(results[1].Succeeded);
		Assert.NotNull(results[1].StartedAt);
		Assert.Null(results[0].Error);
	}

	/// <summary>
	/// Verifies that a refusal the client throws from the call itself (a target that can never succeed) is the failure of that target, not of the run.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WhenTheClientRefusesATargetAtOnce_ReportsItAsFailedAndRunsTheOthers()
	{
		// Arrange
		FleetClientDouble client = new();
		InvalidOperationException refusal = new("refused");
		client.RefuseSynchronously = target => IndexOf(target) == 0 ? refusal : null;
		FleetRunner runner = new(client, _time);

		// Act
		IReadOnlyList<FleetResult<int>> results = await runner.RunAsync(Targets(3), ReturnIndex, new FleetOptions { MaxDegreeOfParallelism = 1 }, Ct);

		// Assert
		Assert.Equal([FleetOutcome.Failed, FleetOutcome.Succeeded, FleetOutcome.Succeeded], results.Select(static result => result.Outcome));
		Assert.Same(refusal, results[0].Error);
	}

	/// <summary>
	/// Verifies that an operation that throws an <see cref="OperationCanceledException"/> of its own, while neither the run nor the limit of the target asked for a cancellation, is a failure.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WhenTheOperationThrowsACancellationOfItsOwn_ReportsItAsFailed()
	{
		// Arrange
		FleetClientDouble client = new();
		FleetRunner runner = new(client, _time);
		OperationCanceledException own = new("the operation gave up");

		// Act
		IReadOnlyList<FleetResult<int>> results = await runner.RunAsync(Targets(1), (_, _, _) => Task.FromException<int>(own), new FleetOptions { PerTargetTimeout = _halfMinute }, Ct);

		// Assert
		FleetResult<int> result = Assert.Single(results);
		Assert.Equal(FleetOutcome.Failed, result.Outcome);
		Assert.Same(own, result.Error);
		Assert.Equal(0, _time.LiveTimerCount);
	}

	// ---------------------------------------------------------------- the limit of one target

	/// <summary>
	/// Verifies that <see cref="FleetOptions.PerTargetTimeout"/> ends only the slow target: it gets <see cref="FleetOutcome.TimedOut"/> with a <see cref="TimeoutException"/>, the others succeed, and no timer is left.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WithAPerTargetTimeout_EndsOnlyTheSlowTarget()
	{
		// Arrange
		FleetClientDouble client = new();
		FleetRunner runner = new(client, _time);
		TaskCompletionSource never = NewGate();

		async Task<int> Operation(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken)
		{
			int index = IndexOf(target);
			if (index == 1)
			{
				await never.Task.WaitAsync(cancellationToken);
			}

			return index;
		}

		// Act
		Task<IReadOnlyList<FleetResult<int>>> run = runner.RunAsync(Targets(3), Operation, new FleetOptions { PerTargetTimeout = _halfMinute }, Ct);
		await _time.AdvanceUntilCompletedAsync(run, _halfMinute);
		IReadOnlyList<FleetResult<int>> results = await run;

		// Assert
		Assert.Equal([FleetOutcome.Succeeded, FleetOutcome.TimedOut, FleetOutcome.Succeeded], results.Select(static result => result.Outcome));
		Assert.IsType<TimeoutException>(results[1].Error);
		Assert.True(results[1].Duration >= _halfMinute);
		Assert.Equal(0, _time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that the limit of a target starts when its call starts, not when the run does: a target that waits for a place in the run is not timed out by the time the targets before it took.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WithAPerTargetTimeout_StartsTheClockOfATargetWhenItsCallStarts()
	{
		// Arrange
		FleetClientDouble client = new();
		FleetRunner runner = new(client, _time);
		ConcurrencyProbe probe = new();
		TaskCompletionSource[] gates = [NewGate(), NewGate()];

		async Task<int> Operation(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken)
		{
			using IDisposable inside = probe.Enter();
			int index = IndexOf(target);
			await gates[index].Task.WaitAsync(cancellationToken);
			return index;
		}

		// Act
		Task<IReadOnlyList<FleetResult<int>>> run = runner.RunAsync(Targets(2), Operation, new FleetOptions { MaxDegreeOfParallelism = 1, PerTargetTimeout = _halfMinute }, Ct);
		await FleetWait.UntilAsync(() => probe.Entered == 1, "the first target in flight");
		_time.Advance(TimeSpan.FromSeconds(20));
		gates[0].SetResult();
		await FleetWait.UntilAsync(() => probe.Entered == 2, "the second target in flight");
		_time.Advance(TimeSpan.FromSeconds(20));
		await FleetWait.SettleAsync();
		bool endedTooEarly = run.IsCompleted;
		gates[1].SetResult();
		IReadOnlyList<FleetResult<int>> results = await run;

		// Assert
		Assert.False(endedTooEarly);
		Assert.Equal([FleetOutcome.Succeeded, FleetOutcome.Succeeded], results.Select(static result => result.Outcome));
		Assert.Equal(0, _time.LiveTimerCount);
	}
}
