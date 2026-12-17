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
public sealed partial class FleetRunnerTests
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
}
