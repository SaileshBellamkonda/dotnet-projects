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
public sealed partial class FleetRunnerCancellationTests : IDisposable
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
