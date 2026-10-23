// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the cancellation gate of <see cref="FleetRunner"/> over the real client: cancelling a run whose sessions hang in close gives a result for every target (started or not) at once, while the closes go on,
/// bounded by <see cref="NetTillerOptions.SessionCloseTimeout"/>, with every slot released and no failure left unread. A target whose operation had already returned is reported as succeeded with its value and the flag that its close
/// was cancelled; every other target without a result is reported as cancelled. All durations are fake time. The closes of these tests hang and ignore the token of the run, so none of them ends through the cancellation: which of the
/// two a target is reported as, when its steps after the operation do observe the token, depends on how fast they react compared with the cancellation callback of the run, and is not pinned here (see <see cref="FleetRunTests"/> for the
/// states that are reached on purpose, one of which, a call that ended well and is not yet recorded, is also reached here over the real client).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1069:Test methods with a Timeout should reference TestContext.Current.CancellationToken", Justification = "The tests reach the token through the Ct property of the class, which the analyzer does not follow. The timeout is a guard against a hang, because a hung test would hold the shared test lock.")]
public sealed class FleetRunnerCancellationTests : IDisposable
{
	private static readonly TimeSpan _closeTimeout = TimeSpan.FromSeconds(10);

	private static readonly TimeSpan _second = TimeSpan.FromSeconds(1);

	private static readonly TimeSpan _oneTick = TimeSpan.FromTicks(1);

	private readonly ManualTimeProvider _time = new();

	private readonly List<IDisposable> _disposables = [];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (IDisposable disposable in _disposables)
		{
			disposable.Dispose();
		}
	}

	private sealed record Harness(ClientRig Rig, ControlledCloseSessionFactory Factory, FleetRunner Runner);

	// A clock that wraps another one and runs an action once, after the next read of the time is taken: a point in the turn of a worker that no other hook reaches. ManualTimeProvider is sealed, so it is wrapped.
	private sealed class HookedTimeProvider(TimeProvider inner) : TimeProvider
	{
		private Action? _onNextTimestamp;

		public override long TimestampFrequency => inner.TimestampFrequency;

		public override TimeZoneInfo LocalTimeZone => inner.LocalTimeZone;

		/// <summary>Runs <paramref name="action"/> once, on the thread that reads the clock next, after the read is taken; reading the clock from inside the action does not run it again.</summary>
		/// <param name="action">What to run.</param>
		public void RunOnNextTimestamp(Action action) => Volatile.Write(ref _onNextTimestamp, action);

		public override long GetTimestamp()
		{
			long timestamp = inner.GetTimestamp();
			Interlocked.Exchange(ref _onNextTimestamp, null)?.Invoke();
			return timestamp;
		}

		public override DateTimeOffset GetUtcNow() => inner.GetUtcNow();

		public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => inner.CreateTimer(callback, state, dueTime, period);
	}

	// A different value for every target, so that a result that carries the value of another target (or of none) is seen.
	private static Task<int> ValueOfTheTarget(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken) => Task.FromResult(100 + int.Parse(target.Name!, CultureInfo.InvariantCulture));

	private static DeviceTarget[] Targets(int count) =>
		[.. Enumerable.Range(0, count).Select(static index => new DeviceTarget($"device-{index}.example.com", Name: index.ToString(CultureInfo.InvariantCulture)))];

	private Harness CreateHarness(Func<int, CloseBehavior> behaviorOf, Action<NetTillerOptions>? configure = null)
	{
		ControlledCloseSessionFactory factory = new(_time, behaviorOf)
		{
			ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"],
		};
		ClientRig rig = new(
			options =>
			{
				options.SessionCloseTimeout = _closeTimeout;
				configure?.Invoke(options);
			},
			sessions: factory,
			time: _time);
		_disposables.Add(rig);
		return new Harness(rig, factory, new FleetRunner(rig.Client, _time));
	}

	// ---------------------------------------------------------------- the corrected gate

	/// <summary>
	/// Verifies the gate: with two targets in flight whose sessions hang in close and two that were not started, cancelling returns four cancelled results at once (no fake time passes), the closes are still running, and they end
	/// no later than the close timeout after the cancellation, each lease released, none of the targets that were not started ever connected.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WhenCancelledWhileSessionsHangInClose_ReturnsCancelledResultsAtOnceAndTheClosesEndWithinTheCloseTimeout()
	{
		// Arrange
		Harness h = CreateHarness(static _ => CloseBehavior.Hang);
		ConcurrencyProbe probe = new();
		TaskCompletionSource never = new(TaskCreationOptions.RunContinuationsAsynchronously);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);

		async Task<int> Operation(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken)
		{
			using IDisposable inside = probe.Enter();
			await never.Task.WaitAsync(cancellationToken);
			return 1;
		}

		Task<IReadOnlyList<FleetResult<int>>> run = h.Runner.RunAsync(Targets(4), Operation, new FleetOptions { MaxDegreeOfParallelism = 2 }, cancel.Token);
		await FleetWait.UntilAsync(() => probe.Current == 2, "two targets in flight");
		int timersBefore = _time.LiveTimerCount;

		// Act
		await cancel.CancelAsync();
		IReadOnlyList<FleetResult<int>> results = await run.WaitAsync(Ct);
		int heldRightAfter = h.Rig.InProcess!.TrackedKeyCount;
		int releasedRightAfter = h.Rig.Leases.Releases;

		// Assert: the run is over, and the sessions are not.
		Assert.Equal(4, results.Count);
		Assert.All(results, static result => Assert.Equal(FleetOutcome.Cancelled, result.Outcome));
		Assert.All(results, static result => Assert.False(result.CloseCancelled));
		Assert.Equal(2, results.Count(static result => result.StartedAt is not null));
		Assert.Equal([0, 1, 2, 3], results.Select(static result => result.Index));
		Assert.Equal(2, heldRightAfter);
		Assert.Equal(0, releasedRightAfter);
		Assert.Equal(0, timersBefore);

		// Act: let the abandoned closes run to their bound.
		await Task.WhenAll(h.Factory.Transports.Select(static transport => transport.CloseStarted)).WaitAsync(Ct);
		await FleetWait.UntilAsync(() => _time.LiveTimerCount >= 2, "the bound of each close is armed");
		int boundsArmed = _time.LiveTimerCount;
		_time.Advance(_closeTimeout - _oneTick);
		int boundsLeftOneTickBefore = _time.LiveTimerCount;
		await FleetWait.SettleAsync();
		int releasedOneTickBefore = h.Rig.Leases.Releases;
		_time.Advance(_oneTick);
		int boundsLeftAtTheBound = _time.LiveTimerCount;

		// Assert: both bounds ran out at the close timeout, not a tick before it and not after it. A timer that runs out is disposed by its own callback, on the thread that advances the clock, so the count of live timers shows at
		// once which bounds ran out; this is read before the wait below, so that a bound that is too long fails here and not by the timeout of the test.
		Assert.Equal(boundsArmed, boundsLeftOneTickBefore);
		Assert.Equal(boundsArmed - 2, boundsLeftAtTheBound);
		Assert.Equal(0, releasedOneTickBefore);

		// Act: the abandoned closes release their leases.
		await FleetWait.UntilAsync(() => h.Rig.Leases.Releases == 2 && h.Rig.InProcess.TrackedKeyCount == 0, "both leases released");

		// Assert: nothing is left.
		Assert.Equal(0, h.Rig.InProcess.TrackedKeyCount);
		Assert.Equal(2, h.Rig.Leases.Requests.Count);
		Assert.Equal(2, h.Factory.Transports.Count);
		Assert.Equal(2, h.Rig.Observation.Of("nettiller.session.dispose.abandoned").Count);

		foreach (ControlledCloseTransport transport in h.Factory.Transports)
		{
			transport.CompleteClose();
		}
	}

	/// <summary>
	/// Verifies that the cancellation itself completes the run: with two targets in flight whose sessions hang in close and two that were not started, the run is complete, with four cancelled results, by the time the cancellation
	/// has returned, with no fake time passing and with every close still running. The run is read directly, not through the task of the runner, which needs turns of the thread pool to return, so that a run that waits for its calls
	/// instead (which, with closes that hang, ends only when they are abandoned) is seen at once and not by the timeout of the test.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task Run_WhenCancelledWhileSessionsHangInClose_CompletesTheRunBeforeTheCancelReturns()
	{
		// Arrange
		Harness h = CreateHarness(static _ => CloseBehavior.Hang);
		ConcurrencyProbe probe = new();
		TaskCompletionSource never = new(TaskCreationOptions.RunContinuationsAsynchronously);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);

		async Task<int> Operation(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken)
		{
			using IDisposable inside = probe.Enter();
			await never.Task.WaitAsync(cancellationToken);
			return 1;
		}

		FleetRun<int> run = new(h.Rig.Client, _time, Targets(4), Operation, new FleetOptions { MaxDegreeOfParallelism = 2 }, cancel.Token);
		run.Start();
		await FleetWait.UntilAsync(() => probe.Current == 2, "two targets in flight");
		bool completeBeforeTheCancellation = run.IsCompleted;

		// Act
		await cancel.CancelAsync();
		bool completeAfterTheCancellation = run.IsCompleted;
		int heldRightAfter = h.Rig.InProcess!.TrackedKeyCount;
		int releasedRightAfter = h.Rig.Leases.Releases;

		// Assert: the run is over at once, and the sessions are not.
		Assert.False(completeBeforeTheCancellation);
		Assert.True(completeAfterTheCancellation, "The run was not complete when the cancellation returned.");
		IReadOnlyList<FleetResult<int>> results = run.Results;
		Assert.Equal([0, 1, 2, 3], results.Select(static result => result.Index));
		Assert.All(results, static result => Assert.Equal(FleetOutcome.Cancelled, result.Outcome));
		Assert.All(results, static result => Assert.False(result.CloseCancelled));
		Assert.Equal(2, results.Count(static result => result.StartedAt is not null));
		Assert.Equal(2, heldRightAfter);
		Assert.Equal(0, releasedRightAfter);

		// Act: let the closes end, so that nothing of the run is left going.
		await Task.WhenAll(h.Factory.Transports.Select(static transport => transport.CloseStarted)).WaitAsync(Ct);

		foreach (ControlledCloseTransport transport in h.Factory.Transports)
		{
			transport.CompleteClose();
		}

		await FleetWait.UntilAsync(() => h.Rig.Leases.Releases == 2 && h.Rig.InProcess.TrackedKeyCount == 0, "both leases released");
	}

	/// <summary>
	/// Verifies the gate for targets whose operation has already returned and whose sessions hang in close when the run is cancelled: four results at once, no fake time passing. The two targets in flight are reported as succeeded
	/// with the value of the operation and the flag that their close was cancelled; the two that were not started are cancelled, with no start and no flag. The closes are still running, they end at the close timeout, which began
	/// before the cancellation, so no later than the close timeout after it. Every target returns a value of its own, so a value that is attached to the wrong target is seen.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WhenCancelledAfterTheOperationsReturnedAndTheSessionsHangInClose_ReportsSucceededWithTheValueAndTheCancelledClose()
	{
		// Arrange
		Harness h = CreateHarness(static _ => CloseBehavior.Hang);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		Task<IReadOnlyList<FleetResult<int>>> run = h.Runner.RunAsync(Targets(4), ValueOfTheTarget, new FleetOptions { MaxDegreeOfParallelism = 2 }, cancel.Token);
		await FleetWait.UntilAsync(() => h.Factory.Transports.Count == 2, "two sessions opened");
		await Task.WhenAll(h.Factory.Transports.Select(static transport => transport.CloseStarted)).WaitAsync(Ct);
		await FleetWait.UntilAsync(() => _time.LiveTimerCount >= 2, "the bound of each close is armed");

		// Act
		await cancel.CancelAsync();
		IReadOnlyList<FleetResult<int>> results = await run.WaitAsync(Ct);
		int heldRightAfter = h.Rig.InProcess!.TrackedKeyCount;
		int releasedRightAfter = h.Rig.Leases.Releases;

		// Assert: the run is over, and the sessions are not.
		FleetResult<int>[] inFlight = [.. results.Where(static result => result.StartedAt is not null)];
		FleetResult<int>[] notStarted = [.. results.Where(static result => result.StartedAt is null)];
		Assert.Equal(4, results.Count);
		Assert.Equal([0, 1, 2, 3], results.Select(static result => result.Index));
		Assert.Equal(2, inFlight.Length);
		Assert.Equal(2, notStarted.Length);
		Assert.All(inFlight, static result =>
		{
			Assert.Equal(FleetOutcome.Succeeded, result.Outcome);
			Assert.True(result.Succeeded);
			Assert.Equal(100 + result.Index, result.Value);
			Assert.Null(result.Error);
			Assert.True(result.CloseCancelled);
		});
		Assert.Equal([0, 1], inFlight.Select(static result => result.Index));
		Assert.Equal([2, 3], notStarted.Select(static result => result.Index));
		Assert.All(notStarted, static result =>
		{
			Assert.Equal(FleetOutcome.Cancelled, result.Outcome);
			Assert.False(result.Succeeded);
			Assert.Equal(0, result.Value);
			Assert.False(result.CloseCancelled);
			Assert.Equal(TimeSpan.Zero, result.Duration);
		});
		Assert.Equal(2, heldRightAfter);
		Assert.Equal(0, releasedRightAfter);

		// Act: the bound of each close runs out. The bounds were armed before the cancellation, and at moments of their own (connecting a session takes fake time), so a tick short of the close timeout is not a point where none of them has run out.
		int boundsArmed = _time.LiveTimerCount;
		_time.Advance(_closeTimeout - _second);
		int boundsLeftBeforeTheBound = _time.LiveTimerCount;
		await FleetWait.SettleAsync();
		int releasedWithinTheBound = h.Rig.Leases.Releases;
		_time.Advance(_second);
		int boundsLeftAtTheBound = _time.LiveTimerCount;

		// Assert: neither bound ran out before the last second of the close timeout, and both had run out when it was over, no later than the close timeout after the cancellation (read before the wait below, see the first test of the gate).
		Assert.Equal(boundsArmed, boundsLeftBeforeTheBound);
		Assert.Equal(boundsArmed - 2, boundsLeftAtTheBound);
		Assert.Equal(0, releasedWithinTheBound);

		// Act: the abandoned closes release their leases.
		await FleetWait.UntilAsync(() => h.Rig.Leases.Releases == 2 && h.Rig.InProcess.TrackedKeyCount == 0, "both leases released");
		await FleetWait.SettleAsync();

		// Assert: nothing else was opened. (That the late ends of the calls change no result is pinned where the run can be read twice, in the tests of the run.)
		Assert.Equal(2, h.Factory.Transports.Count);
		Assert.Equal(2, h.Rig.Leases.Requests.Count);

		foreach (ControlledCloseTransport transport in h.Factory.Transports)
		{
			transport.CompleteClose();
		}
	}

	/// <summary>
	/// Verifies that only the target whose operation returned is reported as succeeded with a cancelled close: with one operation returned and its session closing, and the other still running, cancelling reports the first as
	/// succeeded with its value, the flag, and a duration that ends at the cancellation, not at the return of the operation (three seconds of fake time passed between the return and the cancellation, and the duration is exactly the fake
	/// time from the start of the call to the cancellation), and the second as cancelled, with its start and no flag.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WhenCancelledWithOneOperationReturnedAndOneRunning_FlagsOnlyTheReturnedOne()
	{
		// Arrange
		Harness h = CreateHarness(static _ => CloseBehavior.Hang);
		ConcurrencyProbe probe = new();
		TaskCompletionSource never = new(TaskCreationOptions.RunContinuationsAsynchronously);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);

		async Task<int> Operation(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken)
		{
			if (target.Name == "0")
			{
				return 7;
			}

			using IDisposable inside = probe.Enter();
			await never.Task.WaitAsync(cancellationToken);
			return 1;
		}

		Task<IReadOnlyList<FleetResult<int>>> run = h.Runner.RunAsync(Targets(2), Operation, new FleetOptions { MaxDegreeOfParallelism = 2 }, cancel.Token);
		await FleetWait.UntilAsync(() => probe.Current == 1, "the second target is running");
		await FleetWait.UntilAsync(() => h.Factory.Transports.Any(static transport => transport.CloseStarted.IsCompleted), "the session of the first target is closing");
		await FleetWait.UntilAsync(() => _time.LiveTimerCount >= 1, "the bound of the close is armed");
		TimeSpan sinceTheReturn = TimeSpan.FromSeconds(3);
		_time.Advance(sinceTheReturn);
		TimeSpan cancelledAt = _time.Elapsed;
		DateTimeOffset epoch = _time.GetUtcNow() - cancelledAt;

		// Act
		await cancel.CancelAsync();
		IReadOnlyList<FleetResult<int>> results = await run.WaitAsync(Ct);

		// Assert
		FleetResult<int> first = results[0];
		FleetResult<int> second = results[1];
		Assert.Equal(FleetOutcome.Succeeded, first.Outcome);
		Assert.Equal(7, first.Value);
		Assert.True(first.CloseCancelled);
		Assert.NotNull(first.StartedAt);
		Assert.Equal(cancelledAt - (first.StartedAt!.Value - epoch), first.Duration);
		Assert.True(first.Duration >= sinceTheReturn, $"The duration {first.Duration} ends before the cancellation, {sinceTheReturn} of fake time after the operation returned.");
		Assert.Equal(FleetOutcome.Cancelled, second.Outcome);
		Assert.Equal(0, second.Value);
		Assert.False(second.CloseCancelled);
		Assert.NotNull(second.StartedAt);

		// Act: the cancelled operation closes its session too; both closes run to their bound.
		await FleetWait.UntilAsync(() => h.Factory.Transports.Count == 2 && h.Factory.Transports.All(static transport => transport.CloseStarted.IsCompleted), "both sessions are closing");
		await FleetWait.UntilAsync(() => _time.LiveTimerCount >= 2, "the bound of each close is armed");
		_time.Advance(_closeTimeout);
		await FleetWait.UntilAsync(() => h.Rig.Leases.Releases == 2 && h.Rig.InProcess!.TrackedKeyCount == 0, "both leases released");

		foreach (ControlledCloseTransport transport in h.Factory.Transports)
		{
			transport.CompleteClose();
		}
	}

	/// <summary>
	/// Verifies the result of a target whose call ended well, and whose worker has not recorded the result yet, when the run is cancelled: the session was closed and the call returned, so the target is reported as succeeded with
	/// the value of the call and without the flag of a cancelled close, because nothing was left to close, and not as cancelled. The cancellation lands at the one point where that state can be reached on purpose: the read of the
	/// clock that the worker makes to measure the call, after the call ended and before the result is recorded. The clock of the runner wraps the fake clock, and two seconds of fake time pass in that read once it is taken, so the
	/// worker would measure the time the call took and the cancellation measures that and the two seconds: the duration, which is exactly the fake time from the start of the call to the cancellation, says which of the two made the
	/// result, and shows that the cancellation did land in that state.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WhenTheCallEndedWellBeforeTheWorkerRecordedItAndTheRunIsCancelled_ReportsSucceededWithTheValueAndNoFlag()
	{
		// Arrange
		Harness h = CreateHarness(static _ => CloseBehavior.Complete);
		HookedTimeProvider clock = new(_time);
		FleetRunner runner = new(h.Rig.Client, clock);
		TimeSpan afterTheCall = TimeSpan.FromSeconds(2);
		DateTimeOffset epoch = _time.GetUtcNow() - _time.Elapsed;
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);

		// The client closes the session and ends the call after the operation returned, and nothing else reads the clock of the runner until the worker measures the call.
		Task<int> Operation(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken)
		{
			clock.RunOnNextTimestamp(() =>
			{
				_time.Advance(afterTheCall);
				cancel.Cancel();
			});

			return Task.FromResult(7);
		}

		// Act
		IReadOnlyList<FleetResult<int>> results = await runner.RunAsync(Targets(1), Operation, cancellationToken: cancel.Token).WaitAsync(Ct);

		// Assert
		FleetResult<int> result = Assert.Single(results);
		Assert.True(cancel.IsCancellationRequested);
		Assert.Equal(FleetOutcome.Succeeded, result.Outcome);
		Assert.True(result.Succeeded);
		Assert.Equal(7, result.Value);
		Assert.Null(result.Error);
		Assert.False(result.CloseCancelled);
		Assert.NotNull(result.StartedAt);
		Assert.True(result.Duration >= afterTheCall, $"The duration {result.Duration} ends before the cancellation, {afterTheCall} of fake time after the call ended.");
		Assert.Equal(_time.Elapsed - (result.StartedAt!.Value - epoch), result.Duration);
		Assert.Equal(1, h.Rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies the same gate for a streaming run: cancelling while the sessions of two returned operations hang in close yields them as succeeded with their value and the flag, yields the target that was not started as
	/// cancelled, and ends the sequence, with nothing more yielded when the closes end.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunStreamingAsync_WhenCancelledAfterTheOperationsReturnedAndTheSessionsHangInClose_YieldsSucceededWithTheValueAndTheCancelledClose()
	{
		// Arrange
		Harness h = CreateHarness(static _ => CloseBehavior.Hang);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		await using IAsyncEnumerator<FleetResult<int>> stream = h.Runner.RunStreamingAsync(Targets(3), ValueOfTheTarget, new FleetOptions { MaxDegreeOfParallelism = 2 }, Ct).GetAsyncEnumerator(cancel.Token);
		ValueTask<bool> first = stream.MoveNextAsync();
		await FleetWait.UntilAsync(() => h.Factory.Transports.Count == 2, "two sessions opened");
		await Task.WhenAll(h.Factory.Transports.Select(static transport => transport.CloseStarted)).WaitAsync(Ct);
		await FleetWait.UntilAsync(() => _time.LiveTimerCount >= 2, "the bound of each close is armed");

		// Act
		await cancel.CancelAsync();
		List<FleetResult<int>> results = [];
		for (bool moved = await first; moved; moved = await stream.MoveNextAsync())
		{
			results.Add(stream.Current);
		}

		// Assert: the sequence ended, and the sessions did not.
		FleetResult<int>[] inFlight = [.. results.Where(static result => result.StartedAt is not null)];
		FleetResult<int>[] notStarted = [.. results.Where(static result => result.StartedAt is null)];
		Assert.Equal([0, 1, 2], results.Select(static result => result.Index).Order());
		Assert.Equal(2, inFlight.Length);
		Assert.All(inFlight, static result =>
		{
			Assert.Equal(FleetOutcome.Succeeded, result.Outcome);
			Assert.Equal(100 + result.Index, result.Value);
			Assert.True(result.CloseCancelled);
		});
		Assert.Equal([0, 1], inFlight.Select(static result => result.Index).Order());
		FleetResult<int> neverStarted = Assert.Single(notStarted);
		Assert.Equal(2, neverStarted.Index);
		Assert.Equal(FleetOutcome.Cancelled, neverStarted.Outcome);
		Assert.Equal(0, neverStarted.Value);
		Assert.Equal(TimeSpan.Zero, neverStarted.Duration);
		Assert.False(neverStarted.CloseCancelled);
		Assert.Equal(0, h.Rig.Leases.Releases);

		// Act: the closes run to their bound, and the calls end after the sequence did.
		_time.Advance(_closeTimeout);
		await FleetWait.UntilAsync(() => h.Rig.Leases.Releases == 2 && h.Rig.InProcess!.TrackedKeyCount == 0, "both leases released");
		await FleetWait.SettleAsync();

		// Assert
		Assert.False(await stream.MoveNextAsync());

		foreach (ControlledCloseTransport transport in h.Factory.Transports)
		{
			transport.CompleteClose();
		}
	}

	/// <summary>
	/// Verifies that the runner reads the outcome of every call it gave up waiting for: operations that ignore the token and fail after the cancellation, and closes that fail after they were abandoned, leave no task whose failure
	/// nobody read.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WhenCancelled_ReadsTheLateFailuresOfTheCallsItGaveUpOn()
	{
		// Arrange
		const string MARKER = "fleet-cancellation-test: the late failure of an abandoned call";
		using UnobservedFaultWatch watch = new(MARKER);

		// Act
		await RunAbandonedScenarioAsync(MARKER);
		await UnobservedFaultWatch.SettleAsync(Ct);

		// Assert
		Assert.Equal(0, watch.Count);
	}

	// Nothing may hold a task of the run after this method returns: the calls are abandoned, as they are by a caller that does not wait for them.
	[MethodImpl(MethodImplOptions.NoInlining)]
	private async Task RunAbandonedScenarioAsync(string marker)
	{
		Harness h = CreateHarness(static _ => CloseBehavior.Hang);
		ConcurrencyProbe probe = new();
		TaskCompletionSource ignoresTheToken = new(TaskCreationOptions.RunContinuationsAsynchronously);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);

		Task<IReadOnlyList<FleetResult<int>>> run = h.Runner.RunAsync(
			Targets(3),
			async (_, _, _) =>
			{
				using IDisposable inside = probe.Enter();
				await ignoresTheToken.Task;
				return 1;
			},
			new FleetOptions { MaxDegreeOfParallelism = 2 },
			cancel.Token);
		await FleetWait.UntilAsync(() => probe.Current == 2, "two targets in flight");
		await cancel.CancelAsync();
		IReadOnlyList<FleetResult<int>> results = await run.WaitAsync(Ct);
		Assert.All(results, static result => Assert.Equal(FleetOutcome.Cancelled, result.Outcome));

		// The two calls fail now, long after the run returned; their sessions close, and the closes hang.
		ignoresTheToken.SetException(new InvalidOperationException(marker));
		await Task.WhenAll(h.Factory.Transports.Select(static transport => transport.CloseStarted)).WaitAsync(Ct);
		await FleetWait.UntilAsync(() => _time.LiveTimerCount >= 2, "the bound of each close is armed");
		_time.Advance(_closeTimeout);
		await FleetWait.UntilAsync(() => h.Rig.Leases.Releases == 2, "both leases released");

		// The abandoned closes fail last.
		foreach (ControlledCloseTransport transport in h.Factory.Transports)
		{
			transport.FailClose(new InvalidOperationException(marker));
		}
	}

	// ---------------------------------------------------------------- other places a cancellation can find a target

	/// <summary>
	/// Verifies that a target which waits for the slot of its device when the run is cancelled is cancelled at once and holds nothing in the end: both targets are reported as cancelled, and every slot the coordinator gave is released
	/// when the sessions close. Whether the waiting target is still given the slot that the cancelled first target releases, before its own wait notices the cancellation, depends on which callback of the token runs first, so the test
	/// asserts that every slot given is released and not how many were given.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WhenCancelledWhileATargetWaitsForTheSlotOfItsDevice_CancelsItAndReleasesEverySlotThatWasGiven()
	{
		// Arrange
		Harness h = CreateHarness(static _ => CloseBehavior.Complete, static options => options.SessionAcquireTimeout = TimeSpan.FromMinutes(5));
		ConcurrencyProbe probe = new();
		TaskCompletionSource never = new(TaskCreationOptions.RunContinuationsAsynchronously);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		DeviceTarget[] sameDevice = [new("10.0.0.1", DeviceKey: "CMDB-17"), new("10.0.0.2", DeviceKey: "CMDB-17")];

		async Task<int> Operation(DeviceTarget target, DeviceSession session, CancellationToken cancellationToken)
		{
			using IDisposable inside = probe.Enter();
			await never.Task.WaitAsync(cancellationToken);
			return 1;
		}

		Task<IReadOnlyList<FleetResult<int>>> run = h.Runner.RunAsync(sameDevice, Operation, cancellationToken: cancel.Token);
		await FleetWait.UntilAsync(() => h.Rig.Leases.Requests.Count == 2, "both targets asked for the slot");
		await FleetWait.UntilAsync(() => probe.Current == 1, "the first target holds the slot");

		// Act
		await cancel.CancelAsync();
		IReadOnlyList<FleetResult<int>> results = await run.WaitAsync(Ct);
		await FleetWait.UntilAsync(EverySlotGivenIsReleased, "every slot that was given is released");
		await FleetWait.SettleAsync();

		// Assert
		Assert.Equal([FleetOutcome.Cancelled, FleetOutcome.Cancelled], results.Select(static result => result.Outcome));
		Assert.Equal(2, h.Rig.Leases.Requests.Count);
		Assert.True(EverySlotGivenIsReleased());

		bool EverySlotGivenIsReleased() =>
			h.Rig.InProcess!.TrackedKeyCount == 0 && h.Rig.Leases.Releases >= 1 && h.Rig.Leases.Releases == h.Rig.Events.Events.Count(static name => name == "lease:acquire");
	}

	/// <summary>
	/// Verifies that cancelling a run whose targets have all ended changes nothing: the results are the results the targets produced.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact(Timeout = 180_000)]
	public async Task RunAsync_WhenCancelledAfterEveryTargetEnded_KeepsTheirResults()
	{
		// Arrange
		Harness h = CreateHarness(static _ => CloseBehavior.Complete);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);

		// Act
		IReadOnlyList<FleetResult<int>> results = await h.Runner.RunAsync(Targets(3), static (_, _, _) => Task.FromResult(5), cancellationToken: cancel.Token);
		await cancel.CancelAsync();

		// Assert
		Assert.All(results, static result =>
		{
			Assert.Equal(FleetOutcome.Succeeded, result.Outcome);
			Assert.Equal(5, result.Value);
			Assert.False(result.CloseCancelled);
		});
		Assert.Equal(3, h.Rig.Leases.Releases);
		Assert.Equal(0, _time.LiveTimerCount);
	}
}
