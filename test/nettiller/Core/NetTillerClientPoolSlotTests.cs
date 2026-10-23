// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the slot an idle pooled session holds: a call that never uses the pool is not refused as busy because of a session nobody is using. It asks for its slot without waiting; only when it is refused does it close the
/// idle pooled sessions of its device and ask again. It closes nothing else, and it asks only once when there is nothing to close.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The rig disposes the client and with it the pooled sessions.")]
public sealed class NetTillerClientPoolSlotTests
{
	private static readonly TimeSpan _patience = TimeSpan.FromSeconds(30);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget Target => ClientRig.Target;

	private static readonly DeviceTarget _other = new("other.example.com");

	private static void Pooled(NetTillerOptions options) => options.SessionPoolEnabled = true;

	private static readonly string[] _primeThenReplace =
	[
		"lease:acquire", "transport:create", // the pooled session of the first call stays open and holds the slot
		"transport:dispose", "lease:release", // closed by the call that never uses the pool
		"lease:acquire", "transport:create", // the call connects with the slot it was refused before
		"transport:dispose", "lease:release", // and closes its own session at the end
	];

	private static async Task PrimeAsync(ClientRig rig, DeviceTarget target) => _ = await rig.Client.SendCommandAsync(target, "uname -r", cancellationToken: Ct);

	/// <summary>A transport that can hold a write until the test lets it go, so a pooled session can be kept in use.</summary>
	private sealed class GatedTransport(IDeviceTransport inner) : IDeviceTransport
	{
		private readonly TaskCompletionSource _reached = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private TaskCompletionSource? _gate;

		private int _disposed;

		public bool IsAlive => inner.IsAlive;

		public int DisposeCalls => Volatile.Read(ref _disposed);

		public Task Reached => _reached.Task;

		public TaskCompletionSource Arm()
		{
			TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
			Volatile.Write(ref _gate, gate);
			return gate;
		}

		public async ValueTask WriteAsync(string data, CancellationToken cancellationToken = default)
		{
			if (Volatile.Read(ref _gate) is { } gate)
			{
				_ = _reached.TrySetResult();
				await gate.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
			}

			await inner.WriteAsync(data, cancellationToken).ConfigureAwait(false);
		}

		public string ReadAvailable() => inner.ReadAvailable();

		public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default) => inner.WaitForDataAsync(timeout, cancellationToken);

		public async ValueTask DisposeAsync()
		{
			_ = Interlocked.Increment(ref _disposed);
			await inner.DisposeAsync().ConfigureAwait(false);
		}
	}

	private sealed class GatedTransportFactory(ScriptedTransportFactory inner) : IDeviceTransportFactory
	{
		private readonly Lock _gate = new();

		private readonly List<GatedTransport> _transports = [];

		public string Name => inner.Name;

		public IReadOnlyList<GatedTransport> Transports
		{
			get
			{
				lock (_gate)
				{
					return [.. _transports];
				}
			}
		}

		public async ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
		{
			GatedTransport transport = new(await inner.CreateAsync(request, cancellationToken).ConfigureAwait(false));
			lock (_gate)
			{
				_transports.Add(transport);
			}

			return transport;
		}
	}

	#region A call that never uses the pool

	/// <summary>
	/// Verifies that a caller-defined operation does not get a busy refusal because an idle pooled session holds the only slot of the device: the idle session is closed, its slot is released, and the call runs.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_WhenAnIdlePooledSessionHoldsTheOnlySlot_ClosesItAndRuns()
	{
		// Arrange
		using ClientRig rig = new(Pooled);
		await PrimeAsync(rig, Target);

		// Act
		CommandResult result = await rig.Client.ExecuteAsync(Target, static (session, token) => session.SendCommandAsync("uname -r", cancellationToken: token), Ct);

		// Assert
		Assert.Equal("6.8.0-generic", result.Output.Trim());
		Assert.Equal(_primeThenReplace, rig.Events.Events);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
		Assert.Equal([false, true, false], rig.Leases.Requests.Select(static request => request.IsProbe));
		Assert.Equal(TimeSpan.Zero, rig.Leases.Requests[1].WaitTimeout);
	}

	/// <summary>
	/// Verifies the same for a connection probe.
	/// </summary>
	[Fact]
	public async Task TestConnectionAsync_WhenAnIdlePooledSessionHoldsTheOnlySlot_ClosesItAndConnects()
	{
		// Arrange
		using ClientRig rig = new(Pooled);
		await PrimeAsync(rig, Target);

		// Act
		DeviceProbeResult probe = await rig.Client.TestConnectionAsync(Target, Ct);

		// Assert
		Assert.True(probe.Connected);
		Assert.Equal(_primeThenReplace, rig.Events.Events);
		Assert.Equal([false, true, false], rig.Leases.Requests.Select(static request => request.IsProbe));
	}

	/// <summary>
	/// Verifies that the close of the idle session is reported to the pool instruments as one eviction with the device type as the only tag, so the eviction counter stays true, and that a call that finds no idle session records none.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_CountsTheCloseAsOnePoolEviction_AndRecordsNoneWithoutAnIdleSession()
	{
		// Arrange
		using ClientRig rig = new(Pooled);
		_ = await rig.Client.ExecuteAsync(Target, static (_, _) => Task.FromResult(1), Ct);
		Assert.Empty(rig.Observation.Of(NetTillerTelemetryNames.METRIC_POOL_EVICTIONS));
		await PrimeAsync(rig, Target);

		// Act
		_ = await rig.Client.ExecuteAsync(Target, static (_, _) => Task.FromResult(2), Ct);

		// Assert
		ObservedMeasurement eviction = Assert.Single(rig.Observation.Of(NetTillerTelemetryNames.METRIC_POOL_EVICTIONS));
		Assert.Equal(1d, eviction.Value);
		KeyValuePair<string, object?> tag = Assert.Single(eviction.Tags);
		Assert.Equal((NetTillerTelemetryNames.TAG_DEVICE_TYPE, "linux"), (tag.Key, tag.Value));
	}

	/// <summary>
	/// Verifies that a client without a pool is untouched: no close, no eviction, the call runs as before.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_WithoutAPool_ClosesNothingBeforeTheSlot()
	{
		// Arrange
		using ClientRig rig = new();

		// Act
		_ = await rig.Client.ExecuteAsync(Target, static (_, _) => Task.FromResult(1), Ct);

		// Assert
		Assert.Equal(["lease:acquire", "transport:create", "transport:dispose", "lease:release"], rig.Events.Events);
		Assert.Empty(rig.Observation.Of(NetTillerTelemetryNames.METRIC_POOL_EVICTIONS));
	}

	/// <summary>
	/// Verifies that the idle sessions of another device are not closed: they hold the slots of that device, not of this one.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_DoesNotCloseTheIdlePooledSessionsOfAnotherDevice()
	{
		// Arrange
		using ClientRig rig = new(Pooled);
		await PrimeAsync(rig, _other);

		// Act
		_ = await rig.Client.ExecuteAsync(Target, static (_, _) => Task.FromResult(1), Ct);

		// Assert
		Assert.Equal(["lease:acquire", "transport:create", "lease:acquire", "transport:create", "transport:dispose", "lease:release"], rig.Events.Events);
		Assert.Empty(rig.Observation.Of(NetTillerTelemetryNames.METRIC_POOL_EVICTIONS));
		Assert.Equal(1, rig.InProcess!.TrackedKeyCount);
		Assert.Equal([false, false], rig.Leases.Requests.Select(static request => request.IsProbe));
	}

	/// <summary>
	/// Verifies that a call that finds a free slot closes nothing: the idle pooled session stays pooled, the question is asked once, and the health sees no busy rejection.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_WhenASlotIsFree_LeavesTheIdlePooledSessionAlone()
	{
		// Arrange
		ManualTimeProvider time = new();
		NetTillerLeaseCounters counters = new(time);
		using ClientRig rig = new(
			options =>
			{
				Pooled(options);
				options.MaxConcurrentSessionsPerDevice = 2;
			},
			leases: new ObservedDeviceLeaseCoordinator(new InProcessDeviceLeaseCoordinator(time), counters),
			time: time);
		await PrimeAsync(rig, Target);

		// Act
		_ = await rig.Client.ExecuteAsync(Target, static (_, _) => Task.FromResult(1), Ct);

		// Assert
		Assert.Equal(["lease:acquire", "transport:create", "lease:acquire", "transport:create", "transport:dispose", "lease:release"], rig.Events.Events);
		Assert.Empty(rig.Observation.Of(NetTillerTelemetryNames.METRIC_POOL_EVICTIONS));
		Assert.Equal([false, true], rig.Leases.Requests.Select(static request => request.IsProbe));
		Assert.Equal(0L, counters.Read(TimeSpan.FromMinutes(5)).BusyRejections);
	}

	/// <summary>
	/// Verifies that a call for a device that is busy with something other than an idle pooled session asks once, with the usual wait, closes nothing, and is refused as before; the refusal counts as a busy rejection.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_WhenTheDeviceIsBusyWithoutAnIdleSession_AsksOnceAndIsRefused()
	{
		// Arrange
		ManualTimeProvider time = new();
		NetTillerLeaseCounters counters = new(time);
		using ClientRig rig = new(Pooled, leases: new ObservedDeviceLeaseCoordinator(new InProcessDeviceLeaseCoordinator(time), counters), time: time);

		// Act
		_ = await rig.Client.ExecuteAsync(
			Target,
			async (_, _) =>
			{
				_ = await Assert.ThrowsAsync<DeviceBusyException>(() => rig.Client.ExecuteAsync(Target, static (_, _) => Task.FromResult(1), Ct));
				return 0;
			},
			Ct);

		// Assert
		Assert.Equal([false, false], rig.Leases.Requests.Select(static request => request.IsProbe));
		Assert.Empty(rig.Observation.Of(NetTillerTelemetryNames.METRIC_POOL_EVICTIONS));
		Assert.Equal(1L, counters.Read(TimeSpan.FromMinutes(5)).BusyRejections);
	}

	/// <summary>
	/// Verifies that a pooled session a call is using is not closed: it is not idle, so a call that never uses the pool leaves it alone and takes a slot of its own.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_DoesNotCloseAPooledSessionThatACallIsUsing()
	{
		// Arrange
		ManualTimeProvider time = new();
		EventLog events = new();
		GatedTransportFactory gated = new(new ScriptedTransportFactory("ssh", time, events) { ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"] });
		using ClientRig rig = new(
			options =>
			{
				Pooled(options);
				options.MaxConcurrentSessionsPerDevice = 2;
			},
			sessions: new DeviceSessionFactory([gated]),
			eventLog: events,
			time: time);
		await PrimeAsync(rig, Target);
		GatedTransport pooled = Assert.Single(gated.Transports);
		TaskCompletionSource gate = pooled.Arm();
		Task<CommandResult> usingCall = rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		try
		{
			await pooled.Reached.WaitAsync(_patience, Ct);

			// Act
			int result = await rig.Client.ExecuteAsync(Target, static (_, _) => Task.FromResult(7), Ct).WaitAsync(_patience, Ct);

			// Assert
			Assert.Equal(7, result);
			Assert.Equal(0, pooled.DisposeCalls);
			Assert.Empty(rig.Observation.Of(NetTillerTelemetryNames.METRIC_POOL_EVICTIONS));
			Assert.Equal(2, gated.Transports.Count);
			_ = gate.TrySetResult();
			CommandResult finished = await usingCall.WaitAsync(_patience, Ct);
			Assert.Equal("6.8.0-generic", finished.Output.Trim());
			Assert.Equal(0, pooled.DisposeCalls);
		}
		finally
		{
			// A failed assertion must not leave the call blocked: the rig waits for it when it is disposed.
			_ = gate.TrySetResult();
		}
	}


	/// <summary>
	/// Verifies that a pooled session a call is using is left open even when it holds the only slot: the other call is refused as busy, as for any busy device, and the session finishes its call and returns to the pool.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_WhenAPooledSessionThatACallIsUsingHoldsTheOnlySlot_IsRefusedAndLeavesItOpen()
	{
		// Arrange
		ManualTimeProvider time = new();
		EventLog events = new();
		GatedTransportFactory gated = new(new ScriptedTransportFactory("ssh", time, events) { ConfigureLinux = static shell => shell.Outputs["uname -r"] = ["6.8.0-generic"] });
		using ClientRig rig = new(Pooled, sessions: new DeviceSessionFactory([gated]), eventLog: events, time: time);
		await PrimeAsync(rig, Target);
		GatedTransport pooled = Assert.Single(gated.Transports);
		TaskCompletionSource gate = pooled.Arm();
		Task<CommandResult> usingCall = rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		try
		{
			await pooled.Reached.WaitAsync(_patience, Ct);

			// Act
			_ = await Assert.ThrowsAsync<DeviceBusyException>(() => rig.Client.ExecuteAsync(Target, static (_, _) => Task.FromResult(1), Ct).WaitAsync(_patience, Ct));

			// Assert
			Assert.Equal(0, pooled.DisposeCalls);
			Assert.Empty(rig.Observation.Of(NetTillerTelemetryNames.METRIC_POOL_EVICTIONS));
			Assert.Single(gated.Transports);
			_ = gate.TrySetResult();
			CommandResult finished = await usingCall.WaitAsync(_patience, Ct);
			Assert.Equal("6.8.0-generic", finished.Output.Trim());
			Assert.Equal(0, pooled.DisposeCalls);
		}
		finally
		{
			_ = gate.TrySetResult();
		}
	}

	#endregion

	#region Waiting and counting

	/// <summary>
	/// Verifies that the call does not wait for the slot an idle session holds: with a long acquire timeout and a clock that nobody advances, the call still runs, because the idle session is closed before the slot is requested.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_WithALongAcquireTimeout_DoesNotWaitForTheSlotOfAnIdleSession()
	{
		// Arrange
		using ClientRig rig = new(options =>
		{
			Pooled(options);
			options.SessionAcquireTimeout = TimeSpan.FromSeconds(30);
		});
		await PrimeAsync(rig, Target);

		// Act
		int result = await rig.Client.ExecuteAsync(Target, static (_, _) => Task.FromResult(3), Ct).WaitAsync(_patience, Ct);

		// Assert
		Assert.Equal(3, result);
	}

	/// <summary>
	/// Verifies that the lease check of the health sees no busy rejection: the slot is freed before it is requested, so the coordinator never refuses the call.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_ThroughTheObservedCoordinator_CountsNoBusyRejection()
	{
		// Arrange
		ManualTimeProvider time = new();
		NetTillerLeaseCounters counters = new(time);
		using ClientRig rig = new(Pooled, leases: new ObservedDeviceLeaseCoordinator(new InProcessDeviceLeaseCoordinator(time), counters), time: time);
		await PrimeAsync(rig, Target);

		// Act
		_ = await rig.Client.ExecuteAsync(Target, static (_, _) => Task.FromResult(1), Ct);

		// Assert
		NetTillerLeaseCounts counts = counters.Read(TimeSpan.FromMinutes(5));
		Assert.Equal(0L, counts.BusyRejections);
		Assert.Equal(2L, counts.Granted);
		Assert.Equal(0L, counts.HeldSlots);
	}

	#endregion

	#region Cancellation

	/// <summary>
	/// Verifies that a token cancelled while the idle session is being closed ends the call within a second, connects nothing, and leaves the close to finish on its own, after which the slot is released.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_CancelledWhileTheIdleSessionIsClosing_EndsWithinASecond()
	{
		// Arrange
		ManualTimeProvider time = new();
		ControlledTransportFactory transports = new(time, CloseBehavior.Hang);
		using ClientRig rig = new(Pooled, sessions: new DeviceSessionFactory([transports]), time: time);
		await PrimeAsync(rig, Target);
		ControlledCloseTransport pooled = Assert.Single(transports.Transports);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		try
		{
			Task<int> call = rig.Client.ExecuteAsync(Target, static (_, _) => Task.FromResult(1), cancel.Token);
			await pooled.CloseStarted.WaitAsync(_patience, Ct);

			// Act
			Stopwatch clock = Stopwatch.StartNew();
			await cancel.CancelAsync();
			_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await call.WaitAsync(_patience, Ct));
			clock.Stop();

			// Assert
			Assert.True(clock.Elapsed < TimeSpan.FromSeconds(1), $"The cancelled call took {clock.Elapsed}.");
			Assert.Single(transports.Transports);
		}
		finally
		{
			// The close of the idle session goes on after the call ended; a failed assertion must not leave it hanging, because the rig waits for it when it is disposed.
			pooled.CompleteClose();
		}

		using CancellationTokenSource guard = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		guard.CancelAfter(_patience);
		while (rig.InProcess!.TrackedKeyCount != 0)
		{
			guard.Token.ThrowIfCancellationRequested();
			await Task.Yield();
		}
	}

	/// <summary>
	/// Verifies that a token that is cancelled before the call closes nothing: the idle session stays pooled.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_WithACancelledToken_ClosesNothing()
	{
		// Arrange
		using ClientRig rig = new(Pooled);
		await PrimeAsync(rig, Target);
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await rig.Client.ExecuteAsync(Target, static (_, _) => Task.FromResult(1), cancelled.Token));

		// Assert
		Assert.Equal(["lease:acquire", "transport:create"], rig.Events.Events);
		Assert.Equal(1, rig.InProcess!.TrackedKeyCount);
	}

	#endregion
}
