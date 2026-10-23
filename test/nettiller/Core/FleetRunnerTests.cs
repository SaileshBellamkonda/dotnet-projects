// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of <see cref="FleetRunner"/>: the degree of parallelism, the order of the results, the limit of one target, the stop after the first failure, what a target that cannot be started or that was cancelled
/// is reported as, and the limit of one device. Most tests run over a client that needs no device; the tests of the device limit and of a whole run use the real client over scripted devices.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1069:Test methods with a Timeout should reference TestContext.Current.CancellationToken", Justification = "The tests reach the token through the Ct property of the class, which the analyzer does not follow. The timeout is a guard against a hang, because a hung test would hold the shared test lock.")]
public sealed class FleetRunnerTests
{
	private static readonly TimeSpan _halfMinute = TimeSpan.FromSeconds(30);

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget[] Targets(int count) =>
		[.. Enumerable.Range(0, count).Select(static index => new DeviceTarget($"device-{index}.example.com", Name: index.ToString(CultureInfo.InvariantCulture)))];

	private static int IndexOf(DeviceTarget target) => int.Parse(target.Name!, CultureInfo.InvariantCulture);

	private static Task<int> ReturnIndex(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken) => Task.FromResult(IndexOf(target));

	private static TaskCompletionSource NewGate() => new(TaskCreationOptions.RunContinuationsAsynchronously);

	// ---------------------------------------------------------------- degree of parallelism

	/// <summary>
	/// Verifies that over 100 targets exactly the degree of parallelism is in flight, no more and, as the maximum reaches it, no less: 16 by default, and the number the options name.
	/// </summary>
	/// <param name="degree">The degree in the options, or <see langword="null"/> for no options at all.</param>
	/// <param name="expected">How many targets are in flight at most.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory(Timeout = 180_000)]
	[InlineData(null, 16)]
	[InlineData(4, 4)]
	[InlineData(1, 1)]
	[InlineData(200, 100)]
	public async Task RunAsync_Over100Targets_KeepsExactlyTheDegreeOfParallelismInFlight(int? degree, int expected)
	{
		// Arrange
		FleetClientDouble client = new();
		FleetRunner runner = new(client, _time);
		ConcurrencyProbe probe = new();
		TaskCompletionSource release = NewGate();

		async Task<int> Operation(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken)
		{
			using IDisposable inside = probe.Enter();
			await release.Task.WaitAsync(cancellationToken);
			return IndexOf(target);
		}

		FleetOptions? options = degree is { } value ? new FleetOptions { MaxDegreeOfParallelism = value } : null;

		// Act
		Task<IReadOnlyList<FleetResult<int>>> run = runner.RunAsync(Targets(100), Operation, options, Ct);
		await FleetWait.UntilAsync(() => probe.Current == expected, "the targets of the first round are in flight");
		await FleetWait.SettleAsync();
		int enteredWhileHeld = probe.Entered;
		release.SetResult();
		IReadOnlyList<FleetResult<int>> results = await run;

		// Assert
		Assert.Equal(expected, enteredWhileHeld);
		Assert.Equal(expected, probe.Max);
		Assert.Equal(100, probe.Entered);
		Assert.Equal(100, results.Count);
		Assert.Equal(Enumerable.Range(0, 100), results.Select(static result => result.Value));
		Assert.All(results, static result => Assert.Equal(FleetOutcome.Succeeded, result.Outcome));
	}

	/// <summary>
	/// Verifies that the part of a call which precedes its first await never runs on the thread of the caller: the workers start on the thread pool, so a client or an operation that completes or blocks before it yields neither holds the
	/// caller of <see cref="FleetRunner.RunAsync{T}"/> nor runs the places of the run one after another.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WhenTheOperationCompletesAtOnce_NeverRunsItOnTheThreadOfTheCaller()
	{
		// Arrange
		FleetClientDouble client = new();
		FleetRunner runner = new(client, _time);
		int callerThread = Environment.CurrentManagedThreadId;
		bool callerReturned = false;
		int ranOnTheCaller = 0;

		Task<int> Operation(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken)
		{
			if (!Volatile.Read(ref callerReturned) && Environment.CurrentManagedThreadId == callerThread)
			{
				_ = Interlocked.Increment(ref ranOnTheCaller);
			}

			return Task.FromResult(IndexOf(target));
		}

		// Act
		Task<IReadOnlyList<FleetResult<int>>> run = runner.RunAsync(Targets(8), Operation, new FleetOptions { MaxDegreeOfParallelism = 4 }, Ct);
		Volatile.Write(ref callerReturned, true);
		IReadOnlyList<FleetResult<int>> results = await run;

		// Assert
		Assert.Equal(0, Volatile.Read(ref ranOnTheCaller));
		Assert.Equal(8, results.Count);
	}

	// ---------------------------------------------------------------- order of the results

	/// <summary>
	/// Verifies that <see cref="FleetRunner.RunAsync{T}"/> returns one result per target in the order of the targets, whatever order the targets ended in, with the index, the target and the value of each.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WhenTheTargetsEndInAnotherOrder_ReturnsTheResultsInTheOrderOfTheTargets()
	{
		// Arrange
		FleetClientDouble client = new();
		FleetRunner runner = new(client, _time);
		ConcurrencyProbe probe = new();
		TaskCompletionSource[] gates = [NewGate(), NewGate(), NewGate()];
		DeviceTarget[] targets = Targets(3);

		async Task<int> Operation(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken)
		{
			using IDisposable inside = probe.Enter();
			int index = IndexOf(target);
			await gates[index].Task.WaitAsync(cancellationToken);
			return index * 10;
		}

		// Act
		Task<IReadOnlyList<FleetResult<int>>> run = runner.RunAsync(targets, Operation, cancellationToken: Ct);
		await FleetWait.UntilAsync(() => probe.Current == 3, "all three targets in flight");
		gates[2].SetResult();
		gates[0].SetResult();
		gates[1].SetResult();
		IReadOnlyList<FleetResult<int>> results = await run;

		// Assert
		Assert.Equal([0, 1, 2], results.Select(static result => result.Index));
		Assert.Equal([0, 10, 20], results.Select(static result => result.Value));
		Assert.Equal(targets, results.Select(static result => result.Target));
		Assert.All(results, static result =>
		{
			Assert.True(result.Succeeded);
			Assert.Null(result.Error);
			Assert.NotNull(result.StartedAt);
		});
	}

	/// <summary>
	/// Verifies that <see cref="FleetRunner.RunStreamingAsync{T}"/> yields the results in the order the targets end, one result per target, and that the sequence ends after the last.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunStreamingAsync_YieldsTheResultsInTheOrderTheTargetsEnd()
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

		await using IAsyncEnumerator<FleetResult<int>> stream = runner.RunStreamingAsync(Targets(3), Operation, cancellationToken: Ct).GetAsyncEnumerator(Ct);

		// Act
		ValueTask<bool> first = stream.MoveNextAsync();
		await FleetWait.UntilAsync(() => probe.Current == 3, "all three targets in flight");
		gates[2].SetResult();
		bool movedToFirst = await first;
		int firstIndex = stream.Current.Index;
		gates[0].SetResult();
		bool movedToSecond = await stream.MoveNextAsync();
		int secondIndex = stream.Current.Index;
		gates[1].SetResult();
		bool movedToThird = await stream.MoveNextAsync();
		int thirdIndex = stream.Current.Index;
		bool movedPastTheEnd = await stream.MoveNextAsync();
		int[] order = [firstIndex, secondIndex, thirdIndex];

		// Assert
		Assert.True(movedToFirst);
		Assert.True(movedToSecond);
		Assert.True(movedToThird);
		Assert.Equal([2, 0, 1], order);
		Assert.False(movedPastTheEnd);
	}

	/// <summary>
	/// Verifies that a list with no target gives an empty list, makes no call, and that the sequence of a streaming run is empty too.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WithNoTargets_ReturnsNothingAndCallsNothing()
	{
		// Arrange
		FleetClientDouble client = new();
		FleetRunner runner = new(client, _time);

		// Act
		IReadOnlyList<FleetResult<int>> results = await runner.RunAsync([], ReturnIndex, cancellationToken: Ct);
		List<FleetResult<int>> streamed = [];
		await foreach (FleetResult<int> result in runner.RunStreamingAsync([], ReturnIndex, cancellationToken: Ct))
		{
			streamed.Add(result);
		}

		// Assert
		Assert.Empty(results);
		Assert.Empty(streamed);
		Assert.Empty(client.Calls);
	}

	/// <summary>
	/// Verifies that the same device twice in the list is two targets: each is called, each has its result.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WithTheSameTargetTwice_RunsItTwice()
	{
		// Arrange
		FleetClientDouble client = new();
		FleetRunner runner = new(client, _time);
		DeviceTarget target = new("device-0.example.com", Name: "0");

		// Act
		IReadOnlyList<FleetResult<int>> results = await runner.RunAsync([target, target], ReturnIndex, new FleetOptions { MaxDegreeOfParallelism = 1 }, Ct);

		// Assert
		Assert.Equal(2, client.Calls.Count);
		Assert.Equal([0, 1], results.Select(static result => result.Index));
		Assert.All(results, result => Assert.Same(target, result.Target));
	}

	// ---------------------------------------------------------------- the result of one target

	/// <summary>
	/// Verifies the times of a result: the start is the time of the clock of the runner when the call started, and the duration is the time the call took on that clock.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_ForATargetThatTakesTime_ReportsItsStartAndDurationOnTheClockOfTheRunner()
	{
		// Arrange
		FleetClientDouble client = new();
		FleetRunner runner = new(client, _time);
		DateTimeOffset before = _time.GetUtcNow();

		Task<int> Operation(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken)
		{
			_time.Advance(TimeSpan.FromSeconds(5));
			return Task.FromResult(7);
		}

		// Act
		IReadOnlyList<FleetResult<int>> results = await runner.RunAsync(Targets(1), Operation, cancellationToken: Ct);

		// Assert
		FleetResult<int> result = Assert.Single(results);
		Assert.Equal(before, result.StartedAt);
		Assert.Equal(TimeSpan.FromSeconds(5), result.Duration);
		Assert.Equal(7, result.Value);
	}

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

	// ---------------------------------------------------------------- the arguments

	/// <summary>
	/// Verifies that the arguments are checked before anything is started, by the call itself.
	/// </summary>
	[Fact(Timeout = 180_000)]
	public void RunAsync_WithBadArguments_Throws()
	{
		// Arrange
		FleetRunner runner = new(new FleetClientDouble(), _time);
		DeviceTarget[] withNull = [new DeviceTarget("device-0.example.com"), null!];

		// Act
		ArgumentNullException noTargets = Assert.Throws<ArgumentNullException>(() => { _ = runner.RunAsync<int>(null!, ReturnIndex, cancellationToken: Ct); });
		ArgumentNullException noOperation = Assert.Throws<ArgumentNullException>(() => { _ = runner.RunAsync<int>(Targets(1), null!, cancellationToken: Ct); });
		ArgumentException nullTarget = Assert.Throws<ArgumentException>(() => { _ = runner.RunAsync(withNull, ReturnIndex, cancellationToken: Ct); });
		ArgumentNullException noTargetsToStream = Assert.Throws<ArgumentNullException>(() => runner.RunStreamingAsync<int>(null!, ReturnIndex, cancellationToken: Ct));
		ArgumentNullException noOperationToStream = Assert.Throws<ArgumentNullException>(() => runner.RunStreamingAsync<int>(Targets(1), null!, cancellationToken: Ct));
		ArgumentException nullTargetToStream = Assert.Throws<ArgumentException>(() => runner.RunStreamingAsync(withNull, ReturnIndex, cancellationToken: Ct));
		ArgumentNullException noClient = Assert.Throws<ArgumentNullException>(() => new FleetRunner(null!));

		// Assert
		Assert.Equal("targets", noTargets.ParamName);
		Assert.Equal("operation", noOperation.ParamName);
		Assert.Equal("targets", nullTarget.ParamName);
		Assert.Equal("targets", noTargetsToStream.ParamName);
		Assert.Equal("operation", noOperationToStream.ParamName);
		Assert.Equal("targets", nullTargetToStream.ParamName);
		Assert.Equal("client", noClient.ParamName);
	}

	/// <summary>
	/// Verifies that a runner built without a clock uses the system clock and still runs, with a start time for every target.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WithoutAClock_UsesTheSystemClock()
	{
		// Arrange
		FleetRunner runner = new(new FleetClientDouble());

		// Act
		IReadOnlyList<FleetResult<int>> results = await runner.RunAsync(Targets(2), ReturnIndex, new FleetOptions { PerTargetTimeout = TimeSpan.FromMinutes(5) }, Ct);

		// Assert
		Assert.All(results, result =>
		{
			Assert.True(result.Succeeded);
			Assert.NotNull(result.StartedAt);
		});
	}

	// ---------------------------------------------------------------- a defect of the runner itself

	/// <summary>A clock that fails, to make the runner itself (not a call of a target) fail.</summary>
	private sealed class FailingClock(Exception failure) : TimeProvider
	{
		/// <inheritdoc/>
		public override DateTimeOffset GetUtcNow() => throw failure;
	}

	/// <summary>
	/// Verifies that a failure of the runner itself, which no target caused, faults the run with that failure instead of leaving it waiting for targets nobody will run.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WhenTheRunnerItselfFails_FaultsTheRunWithTheFailure()
	{
		// Arrange
		InvalidOperationException defect = new("the clock failed");
		FleetRunner runner = new(new FleetClientDouble(), new FailingClock(defect));

		// Act
		Task<IReadOnlyList<FleetResult<int>>> run = runner.RunAsync(Targets(3), ReturnIndex, new FleetOptions { MaxDegreeOfParallelism = 2 }, Ct);

		// Assert
		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(() => run);
		Assert.Same(defect, failure);
	}

	/// <summary>
	/// Verifies that a failure of the runner itself ends a streaming run with that failure, thrown from the sequence.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunStreamingAsync_WhenTheRunnerItselfFails_ThrowsTheFailureFromTheSequence()
	{
		// Arrange
		InvalidOperationException defect = new("the clock failed");
		FleetRunner runner = new(new FleetClientDouble(), new FailingClock(defect));

		// Act
		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
		{
			await foreach (FleetResult<int> result in runner.RunStreamingAsync(Targets(3), ReturnIndex, new FleetOptions { MaxDegreeOfParallelism = 2 }, Ct))
			{
				Assert.Fail($"No result was expected, but there was one for the target {result.Index}.");
			}
		});

		// Assert
		Assert.Same(defect, failure);
	}

	// ---------------------------------------------------------------- the real client

	/// <summary>
	/// Verifies a whole run over the real client and scripted devices: each target gets a session of its own, the operation runs on it, and every session is closed and every slot released.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_OverTheRealClient_RunsEachTargetOnASessionOfItsOwnAndClosesIt()
	{
		// Arrange
		using ClientRig rig = new(time: _time);
		FleetRunner runner = new(rig.Client, _time);

		static async Task<string> Operation(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken)
		{
			CommandResult reply = await session.SendCommandAsync("uname -r", cancellationToken: cancellationToken);
			return $"{target.Host}={reply.Output}";
		}

		// Act
		IReadOnlyList<FleetResult<string>> results = await runner.RunAsync(Targets(3), Operation, cancellationToken: Ct);

		// Assert
		Assert.Equal(["device-0.example.com=6.8.0-generic", "device-1.example.com=6.8.0-generic", "device-2.example.com=6.8.0-generic"], results.Select(static result => result.Value));
		Assert.Equal(3, rig.Transports.Requests.Count);
		Assert.Equal(3, rig.Leases.Releases);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
		Assert.All(rig.Transports.Scripts, static script => Assert.True(script.LoggedOut));
	}

	/// <summary>
	/// Verifies that a target which the real client refuses at once (no device type is known for it) is that target's failure, and the others run.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_OverTheRealClient_ReportsATargetTheClientRefusesAsFailed()
	{
		// Arrange
		using ClientRig rig = new(time: _time);
		FleetRunner runner = new(rig.Client, _time);
		DeviceTarget[] targets = [new("device-0.example.com", DeviceType: "no_such_device_type"), new("device-1.example.com")];

		// Act
		IReadOnlyList<FleetResult<int>> results = await runner.RunAsync(targets, static (_, _, _) => Task.FromResult(1), cancellationToken: Ct);

		// Assert
		Assert.Equal([FleetOutcome.Failed, FleetOutcome.Succeeded], results.Select(static result => result.Outcome));
		Assert.IsAssignableFrom<NetTillerException>(results[0].Error);
	}

	// ---------------------------------------------------------------- the limit of one target over the real client

	/// <summary>
	/// Verifies the limit of a target over the real client when the device stops answering in the middle of a command: the target is <see cref="FleetOutcome.TimedOut"/> when the time runs out, its session is closed and its slot
	/// released, and the next target runs.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WithAPerTargetTimeout_EndsATargetWhoseDeviceStopsAnsweringAndClosesItsSession()
	{
		// Arrange
		using ClientRig rig = new(static options => options.ReadTimeout = TimeSpan.FromMinutes(2), time: _time);
		FleetRunner runner = new(rig.Client, _time);

		async Task<string> Operation(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken)
		{
			if (IndexOf(target) == 0)
			{
				// The device takes the command and never answers.
				rig.Transports.Transports[0].Responder = static _ => [];
			}

			return (await session.SendCommandAsync("uname -r", cancellationToken: cancellationToken)).Output;
		}

		// Act: the scripted device moves the fake clock on in slices of a second while the session waits for an answer that never comes, so the time of the first target runs out by itself; nothing else moves the clock, and the second
		// target, which starts after it, needs no time to pass.
		IReadOnlyList<FleetResult<string>> results = await runner.RunAsync(Targets(2), Operation, new FleetOptions { MaxDegreeOfParallelism = 1, PerTargetTimeout = _halfMinute }, Ct);

		// Assert
		Assert.Equal([FleetOutcome.TimedOut, FleetOutcome.Succeeded], results.Select(static result => result.Outcome));
		Assert.IsType<TimeoutException>(results[0].Error);
		Assert.True(results[0].Duration >= _halfMinute);
		Assert.Equal("6.8.0-generic", results[1].Value);
		Assert.Equal(2, rig.Leases.Releases);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
		Assert.Equal(2, rig.Events.Events.Count(static name => name == "transport:dispose"));
	}

	/// <summary>
	/// Verifies that the limit of a target covers the wait for the slot of its device: a target which finds the only slot of the device held by someone else is <see cref="FleetOutcome.TimedOut"/> when the time runs out, never
	/// connects, takes no slot, and leaves the holder alone.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WithAPerTargetTimeout_EndsATargetThatWaitsForTheSlotOfItsDevice()
	{
		// Arrange
		using ClientRig rig = new(static options => options.SessionAcquireTimeout = TimeSpan.FromMinutes(5), time: _time);
		FleetRunner runner = new(rig.Client, _time);
		ConcurrencyProbe probe = new();
		await using DeviceSessionLease holder = await rig.Client.OpenAsync(ClientRig.Target, cancellationToken: Ct);

		Task<int> Operation(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken)
		{
			using IDisposable inside = probe.Enter();
			return Task.FromResult(1);
		}

		// Act
		Task<IReadOnlyList<FleetResult<int>>> run = runner.RunAsync([ClientRig.Target], Operation, new FleetOptions { PerTargetTimeout = _halfMinute }, Ct);
		await FleetWait.UntilAsync(() => rig.Leases.Requests.Count == 2, "the target asked for the slot that the holder has");
		_time.Advance(_halfMinute);
		IReadOnlyList<FleetResult<int>> results = await run;
		int heldWhileTheHolderHoldsIt = rig.InProcess!.TrackedKeyCount;
		int releasedWhileTheHolderHoldsIt = rig.Leases.Releases;
		await holder.DisposeAsync();

		// Assert
		FleetResult<int> result = Assert.Single(results);
		Assert.Equal(FleetOutcome.TimedOut, result.Outcome);
		Assert.IsType<TimeoutException>(result.Error);
		Assert.NotNull(result.StartedAt);
		Assert.True(result.Duration >= _halfMinute);
		Assert.Equal(0, probe.Entered);
		Assert.Single(rig.Transports.Requests);
		Assert.Equal(1, heldWhileTheHolderHoldsIt);
		Assert.Equal(0, releasedWhileTheHolderHoldsIt);
		Assert.Equal(1, rig.Leases.Releases);
		Assert.Equal(0, rig.InProcess.TrackedKeyCount);
	}

	// ---------------------------------------------------------------- the limit of one device

	/// <summary>
	/// Verifies that two targets of one device (the same <see cref="DeviceTarget.DeviceKey"/>) respect <see cref="NetTillerOptions.MaxConcurrentSessionsPerDevice"/> however many places the run has: with one slot the second target
	/// waits for the first, with two they run together.
	/// </summary>
	/// <param name="slots">The slots of the device.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory(Timeout = 180_000)]
	[InlineData(1)]
	[InlineData(2)]
	public async Task RunAsync_WithTwoTargetsOfOneDevice_RespectsTheSlotsOfTheDevice(int slots)
	{
		// Arrange
		using ClientRig rig = new(
			options =>
			{
				options.MaxConcurrentSessionsPerDevice = slots;
				options.SessionAcquireTimeout = TimeSpan.FromMinutes(5);
			},
			time: _time);
		FleetRunner runner = new(rig.Client, _time);
		ConcurrencyProbe probe = new();
		TaskCompletionSource release = NewGate();
		DeviceTarget[] targets = [new("10.0.0.1", DeviceKey: "CMDB-17"), new("10.0.0.2", DeviceKey: "CMDB-17")];

		async Task<int> Operation(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken)
		{
			using IDisposable inside = probe.Enter();
			await release.Task.WaitAsync(cancellationToken);
			return 1;
		}

		// Act
		Task<IReadOnlyList<FleetResult<int>>> run = runner.RunAsync(targets, Operation, cancellationToken: Ct);
		await FleetWait.UntilAsync(() => rig.Leases.Requests.Count == 2, "both targets asked for a slot");
		await FleetWait.UntilAsync(() => probe.Current == slots, "the slots of the device taken");
		await FleetWait.SettleAsync();
		int insideWhileHeld = probe.Current;
		release.SetResult();
		IReadOnlyList<FleetResult<int>> results = await run;

		// Assert
		Assert.Equal(slots, insideWhileHeld);
		Assert.Equal(slots, probe.Max);
		Assert.Equal(2, probe.Entered);
		Assert.All(results, static result => Assert.True(result.Succeeded));
		Assert.Equal(2, rig.Leases.Releases);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
	}
}
