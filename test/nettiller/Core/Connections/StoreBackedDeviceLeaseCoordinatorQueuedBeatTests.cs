// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of the heartbeat of <see cref="StoreBackedDeviceLeaseCoordinator"/> where a beat does not arrive when the clock says it should: a beat that was queued by the timer before the lease was released or lost, a renewal that is still in flight
/// when its time-to-live has passed, and a store that fails the cancellation of a renewal. A hand-fired clock stands in for the timer thread, so each beat comes exactly when a test fires it, whatever time the clock shows.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StoreBackedDeviceLeaseCoordinatorQueuedBeatTests : IDisposable
{
	private const string DEVICE = "Sw01.Example:22";

	private static readonly TimeSpan _ttl = TimeSpan.FromSeconds(30);

	// The safety net of a wait for something that another thread does: it only keeps a broken test from hanging, it is never the thing a test waits on.
	private static readonly TimeSpan _patience = TimeSpan.FromSeconds(30);

	private readonly ManualTimeProvider _inner = new();

	private readonly QueuedTimerClock _clock;

	private readonly SimpleLeaseStore _memory;

	private readonly FaultableLeaseStore _store;

	private readonly CapturingLogger _logger = new();

	private readonly StoreBackedDeviceLeaseCoordinator _coordinator;

	private readonly List<CancellationTokenRegistration> _registrations = [];

	/// <summary>Initializes a new instance of the <see cref="StoreBackedDeviceLeaseCoordinatorQueuedBeatTests"/> class.</summary>
	public StoreBackedDeviceLeaseCoordinatorQueuedBeatTests()
	{
		_clock = new QueuedTimerClock(_inner);
		_memory = new SimpleLeaseStore(_inner);
		_store = new FaultableLeaseStore(_memory);
		_coordinator = new StoreBackedDeviceLeaseCoordinator(_store, _clock, _logger);
	}

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose()
	{
		_coordinator.Dispose();
		foreach (CancellationTokenRegistration registration in _registrations)
		{
			registration.Dispose();
		}
	}

	private static DeviceLeaseRequest Request(DeviceLeaseFailurePolicy policy = DeviceLeaseFailurePolicy.FailClosed) => new()
	{
		Key = DEVICE,
		Capacity = 1,
		Slots = 1,
		WaitTimeout = TimeSpan.Zero,
		Ttl = _ttl,
		FailurePolicy = policy,
	};

	/// <summary>
	/// Verifies that a beat that the timer had already queued when the release of the lease began does nothing: the lease is not renewed while its grant is being released, the lost token stays quiet, and the release still ends
	/// when the store lets it go. The beat comes while the release is held open, so the heartbeat is stopped but not yet disposed, and only the stop of the heartbeat keeps the beat from asking the store.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Heartbeat_WhenABeatIsQueuedAsTheLeaseIsBeingReleased_DoesNotRenewTheLease()
	{
		// Arrange
		DeviceLease lease = await _coordinator.AcquireAsync(Request(), Ct);
		TaskCompletionSource release = new();
		_store.ReleaseHold = release;
		Task disposal = lease.DisposeAsync().AsTask();
		bool releasedBeforeTheStoreLetsGo = disposal.IsCompleted;

		// Act
		_clock.FireFirst();
		int renewalsDuringTheRelease = _store.RenewCalls;
		release.SetResult();
		await disposal.WaitAsync(_patience, Ct);

		// Assert
		Assert.False(releasedBeforeTheStoreLetsGo);
		Assert.Equal(0, renewalsDuringTheRelease);
		Assert.Equal(0, _store.RenewCalls);
		Assert.Equal(1, _store.ReleaseCalls);
		Assert.False(lease.LostToken.IsCancellationRequested);
		Assert.Empty(_logger.Entries);
	}

	/// <summary>
	/// Verifies that a beat that the timer had already queued when the release of the lease was over is harmless: the timer of the heartbeat is gone, the store is not asked to renew the released lease, the lost token stays quiet,
	/// and nothing is logged.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Heartbeat_WhenABeatIsQueuedAfterTheLeaseWasReleased_IsHarmless()
	{
		// Arrange
		DeviceLease lease = await _coordinator.AcquireAsync(Request(), Ct);
		await lease.DisposeAsync();
		int timersLeft = _clock.LiveTimers;

		// Act
		_clock.FireAll();

		// Assert
		Assert.Equal(0, timersLeft);
		Assert.Equal(0, _store.RenewCalls);
		Assert.False(lease.LostToken.IsCancellationRequested);
		Assert.Empty(_logger.Entries);
	}

	/// <summary>
	/// Verifies that a beat that the timer had already queued when the lease was lost does nothing more: the store is not asked to renew a lease it has given to someone else, and the lost token fired once.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Heartbeat_WhenABeatIsQueuedAsTheLeaseIsLost_DoesNotRenewAgain()
	{
		// Arrange
		_store.RenewAnswer = false;
		await using DeviceLease lease = await _coordinator.AcquireAsync(Request(), Ct);
		int lostCallbacks = 0;
		using CancellationTokenRegistration counting = lease.LostToken.Register(() => _ = Interlocked.Increment(ref lostCallbacks));
		_clock.FireAll();
		bool lostAfterTheFirstBeat = lease.LostToken.IsCancellationRequested;
		_store.RenewAnswer = true;

		// Act
		_clock.FireAll();

		// Assert
		Assert.True(lostAfterTheFirstBeat);
		Assert.Equal(1, _store.RenewCalls);
		Assert.Equal(1, Volatile.Read(ref lostCallbacks));
	}

	/// <summary>
	/// Verifies that a lease that fails closed is lost when a renewal that was in flight fails after the time-to-live has passed since the last renewal that worked, although the beat that started it came early enough: the lease is not lost
	/// before the renewal fails, and the failure is logged by its type only.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Heartbeat_WhenARenewalInFlightFailsAfterTheTtl_LosesTheLeaseUnderFailClosed()
	{
		// Arrange
		TaskCompletionSource<bool> renewal = new();
		_store.RenewHold = renewal;
		await using DeviceLease lease = await _coordinator.AcquireAsync(Request(), Ct);
		_clock.FireAll();
		_inner.Advance(_ttl + TimeSpan.FromSeconds(1));
		bool lostBeforeTheFailure = lease.LostToken.IsCancellationRequested;

		// Act
		renewal.SetException(new IOException("db01 down"));

		// Assert
		Assert.False(lostBeforeTheFailure);
		Assert.Equal(1, _store.RenewCalls);
		Assert.True(lease.LostToken.IsCancellationRequested);
		CapturedLog entry = Assert.Single(_logger.Entries);
		Assert.Equal(LogLevel.Warning, entry.Level);
		Assert.Contains("IOException", entry.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("db01", entry.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a store which throws from a callback it registered on the token of a renewal cannot make the release of the lease fail: the release goes on, the grant is released in the store, and the lease is not reported lost.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Release_WhenTheStoreThrowsFromACallbackOnTheRenewalToken_StillReleasesTheGrant()
	{
		// Arrange
		TokenWatchingStore store = new(_memory, _registrations);
		using StoreBackedDeviceLeaseCoordinator coordinator = new(store, _clock, _logger);
		DeviceLease lease = await coordinator.AcquireAsync(Request(), Ct);
		_clock.FireAll();
		Assert.Equal(1, store.Renewals);

		// Act
		Exception? thrown = await Record.ExceptionAsync(async () => await lease.DisposeAsync());
		store.CompleteRenewal();

		// Assert
		Assert.Null(thrown);
		Assert.Equal(1, store.Releases);
		Assert.False(lease.LostToken.IsCancellationRequested);
		Assert.Empty(_logger.Entries);
	}

	/// <summary>A clock whose timers fire only when a test says so (and still when they were disposed, as a timer callback that was queued before the disposal does), and whose time is the one of another clock.</summary>
	private sealed class QueuedTimerClock(TimeProvider inner) : TimeProvider
	{
		private readonly List<QueuedTimer> _timers = [];

		public int LiveTimers => _timers.Count(static timer => !timer.IsDisposed);

		public override long TimestampFrequency => inner.TimestampFrequency;

		public override long GetTimestamp() => inner.GetTimestamp();

		public override DateTimeOffset GetUtcNow() => inner.GetUtcNow();

		public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
		{
			QueuedTimer timer = new(callback, state);
			_timers.Add(timer);
			return timer;
		}

		public void FireAll()
		{
			foreach (QueuedTimer timer in _timers.ToArray())
			{
				timer.Fire();
			}
		}

		/// <summary>Fires the first timer that was made, which is the heartbeat of the first lease, and none of the timers that the waits of later calls made.</summary>
		public void FireFirst() => _timers[0].Fire();

		private sealed class QueuedTimer(TimerCallback callback, object? state) : ITimer
		{
			public bool IsDisposed { get; private set; }

			public bool Change(TimeSpan dueTime, TimeSpan period) => !IsDisposed;

			public void Dispose() => IsDisposed = true;

			public ValueTask DisposeAsync()
			{
				IsDisposed = true;
				return ValueTask.CompletedTask;
			}

			public void Fire() => callback(state);
		}
	}

	/// <summary>A store that registers a callback that throws on the token of every renewal, and answers the renewal only when a test says so.</summary>
	private sealed class TokenWatchingStore(IDeviceLeaseStore inner, List<CancellationTokenRegistration> registrations) : IDeviceLeaseStore
	{
		private readonly TaskCompletionSource<bool> _renewal = new();

		private int _renewals;

		private int _releases;

		public int Renewals => Volatile.Read(ref _renewals);

		public int Releases => Volatile.Read(ref _releases);

		public void CompleteRenewal() => _ = _renewal.TrySetResult(true);

		public ValueTask<DeviceLeaseAcquisition> TryAcquireAsync(DeviceLeaseClaim claim, CancellationToken cancellationToken = default) => inner.TryAcquireAsync(claim, cancellationToken);

		public ValueTask<bool> RenewAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default)
		{
			_ = Interlocked.Increment(ref _renewals);
			registrations.Add(cancellationToken.Register(static () => throw new InvalidOperationException("The callback of the store failed.")));
			return new ValueTask<bool>(_renewal.Task);
		}

		public ValueTask ReleaseAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default)
		{
			_ = Interlocked.Increment(ref _releases);
			return inner.ReleaseAsync(grant, cancellationToken);
		}
	}
}
