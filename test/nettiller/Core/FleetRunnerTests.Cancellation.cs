// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Core;

public sealed partial class FleetRunnerTests
{
	// ---------------------------------------------------------------- cancellation (the part that needs no device)

	/// <summary>
	/// Verifies that a token that is already cancelled gives a run in which every target is cancelled and none is called.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WithATokenThatIsAlreadyCancelled_CancelsEveryTargetAndCallsNone()
	{
		// Arrange
		FleetClientDouble client = new();
		FleetRunner runner = new(client, _time);
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();

		// Act
		IReadOnlyList<FleetResult<int>> results = await runner.RunAsync(Targets(4), ReturnIndex, cancellationToken: cancelled.Token);

		// Assert
		Assert.Equal(4, results.Count);
		Assert.All(results, static result =>
		{
			Assert.Equal(FleetOutcome.Cancelled, result.Outcome);
			Assert.Null(result.StartedAt);
		});
		Assert.Empty(client.Calls);
	}

	/// <summary>
	/// Verifies what a cancellation keeps: a target that had ended keeps its result, a target in flight is cancelled and has its start, and a target that was not reached is cancelled with no start.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WhenCancelledInTheMiddle_KeepsTheResultsThatExistAndCancelsTheRest()
	{
		// Arrange
		FleetClientDouble client = new();
		FleetRunner runner = new(client, _time);
		ConcurrencyProbe probe = new();
		TaskCompletionSource never = NewGate();
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);

		async Task<int> Operation(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken)
		{
			using IDisposable inside = probe.Enter();
			int index = IndexOf(target);
			if (index == 1)
			{
				await never.Task.WaitAsync(cancellationToken);
			}

			return index;
		}

		Task<IReadOnlyList<FleetResult<int>>> run = runner.RunAsync(Targets(3), Operation, new FleetOptions { MaxDegreeOfParallelism = 1 }, cancel.Token);
		await FleetWait.UntilAsync(() => probe.Entered == 2, "the second target in flight");

		// Act
		await cancel.CancelAsync();
		IReadOnlyList<FleetResult<int>> results = await run.WaitAsync(Ct);

		// Assert
		Assert.Equal([FleetOutcome.Succeeded, FleetOutcome.Cancelled, FleetOutcome.Cancelled], results.Select(static result => result.Outcome));
		Assert.NotNull(results[1].StartedAt);
		Assert.Null(results[2].StartedAt);
		Assert.Equal(2, client.Calls.Count);
	}

	/// <summary>
	/// Verifies that cancelling the token of the enumerator does not throw: the sequence goes on with a cancelled result for every target without a result, and ends.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunStreamingAsync_WhenCancelled_YieldsACancelledResultForEveryTargetWithoutOneAndEnds()
	{
		// Arrange
		FleetClientDouble client = new();
		FleetRunner runner = new(client, _time);
		ConcurrencyProbe probe = new();
		TaskCompletionSource never = NewGate();
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);

		async Task<int> Operation(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken)
		{
			using IDisposable inside = probe.Enter();
			await never.Task.WaitAsync(cancellationToken);
			return IndexOf(target);
		}

		await using IAsyncEnumerator<FleetResult<int>> stream = runner.RunStreamingAsync(Targets(4), Operation, new FleetOptions { MaxDegreeOfParallelism = 2 }, Ct).GetAsyncEnumerator(cancel.Token);
		ValueTask<bool> first = stream.MoveNextAsync();
		await FleetWait.UntilAsync(() => probe.Current == 2, "two targets in flight");

		// Act
		await cancel.CancelAsync();
		List<FleetResult<int>> results = [];
		for (bool moved = await first; moved; moved = await stream.MoveNextAsync())
		{
			results.Add(stream.Current);
		}

		// Assert
		Assert.Equal([0, 1, 2, 3], results.Select(static result => result.Index).Order());
		Assert.All(results, static result => Assert.Equal(FleetOutcome.Cancelled, result.Outcome));
		Assert.Equal(2, results.Count(static result => result.StartedAt is not null));
		Assert.Equal(2, client.Calls.Count);
	}

	/// <summary>
	/// Verifies that a caller that leaves the sequence early ends the run: the calls in flight are cancelled, and no further target is started.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunStreamingAsync_WhenTheCallerStopsEnumerating_CancelsTheCallsInFlightAndStartsNoMore()
	{
		// Arrange
		FleetClientDouble client = new();
		FleetRunner runner = new(client, _time);
		ConcurrencyProbe probe = new();
		TaskCompletionSource never = NewGate();
		int cancelled = 0;

		async Task<int> Operation(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken)
		{
			using IDisposable inside = probe.Enter();
			int index = IndexOf(target);
			if (index == 0)
			{
				return index;
			}

			try
			{
				await never.Task.WaitAsync(cancellationToken);
			}
			catch (OperationCanceledException)
			{
				_ = Interlocked.Increment(ref cancelled);
				throw;
			}

			return index;
		}

		IAsyncEnumerator<FleetResult<int>> stream = runner.RunStreamingAsync(Targets(5), Operation, new FleetOptions { MaxDegreeOfParallelism = 2 }, Ct).GetAsyncEnumerator(Ct);
		bool movedToFirst = await stream.MoveNextAsync();
		int firstIndex = stream.Current.Index;
		await FleetWait.UntilAsync(() => probe.Entered == 3 && probe.Current == 2, "two further targets in flight");

		// Act
		await stream.DisposeAsync();
		await FleetWait.UntilAsync(() => Volatile.Read(ref cancelled) == 2, "both calls in flight cancelled");
		await FleetWait.UntilAsync(() => probe.Current == 0, "both calls ended");
		await FleetWait.SettleAsync();

		// Assert
		Assert.True(movedToFirst);
		Assert.Equal(0, firstIndex);
		Assert.Equal(3, client.Calls.Count);
		Assert.Equal(3, probe.Entered);
	}
}
