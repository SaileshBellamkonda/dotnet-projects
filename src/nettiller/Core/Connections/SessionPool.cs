// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Keeps sessions open between calls, as <see cref="SessionPoolOptions"/> describes. Only a client whose pool is switched on creates one.
/// </summary>
/// <remarks>
/// <para>
/// <b>Hand-over.</b> <see cref="AcquireAsync"/> gives a call a session: a pooled one for the same device, device type and credentials that is alive, young enough and answers the health check (Enter, and a prompt
/// within <see cref="HealthCheckLimit"/>), else a new one that the caller's delegate opens. <see cref="ReleaseAsync"/> takes it back: the session goes into the pool when the call ended well and the session is
/// reusable (see <see cref="DeviceSession"/>: ready, shell state known, at a prompt of the user or privileged mode, with no configuration lines waiting for a commit), is younger than the maximum lifetime, holds its device slot still, no call waits for or claims a slot of its device, and the
/// pool is not disposed; otherwise it is closed. A session that is closed by the pool is closed by the delegate the pool was given, which also releases its device slot, so a slot is never kept by a closed session.
/// </para>
/// <para>
/// <b>Slots.</b> A pooled session keeps its slot. A call that misses the pool first closes the idle sessions of its device (they hold slots for other credentials), then waits for a slot as an unpooled call
/// does; while it waits, a session that comes back for that device is closed and not pooled, which frees the slot it
/// holds, so a waiting call is never starved by the pool. The pool registers with the <see cref="IdleSessionRegistry"/> of its container, through which a claim of any pool or client closes the idle sessions that hold slots of its key when the slots are not
/// free (see <see cref="CloseIdleOfAsync(string)"/>), and through which a session that comes back while a claim is under way is closed too.
/// </para>
/// <para>
/// <b>Lost leases.</b> A session whose device slot is lost (<see cref="DeviceLease.LostToken"/>) is never pooled or handed out: an idle one is closed at once, and one that a call holds is closed when the call gives it back. The call is not cancelled.
/// </para>
/// <para>
/// <b>Sweep.</b> A timer on the <see cref="TimeProvider"/> of the client wakes <see cref="SweepAsync"/>, which closes the idle sessions that are past their idle time or their lifetime, or that the device closed.
/// A sweep closes at most <see cref="MAX_CLOSES_PER_SWEEP"/> sessions and the closes of one sweep run together, each bounded by its own close timeout. The timer is created when the first session is pooled.
/// A sweep that fails is reported to the observer (<see cref="ISessionPoolObserver.SweepFailed"/>) and the next one runs on schedule.
/// </para>
/// <para>
/// <b>Disposal.</b> <see cref="DisposeAsync"/> stops the timer, waits for a sweep that is closing sessions, and closes every idle session together. A session that a call still holds is closed when that call gives it back.
/// Nothing here throws into a call: a close never throws.
/// </para>
/// </remarks>
internal sealed class SessionPool : IPooledSessions
{
	/// <summary>The time a pooled session has to answer the health check of a reuse.</summary>
	internal static readonly TimeSpan HealthCheckLimit = TimeSpan.FromSeconds(1);

	/// <summary>The most sessions one sweep closes; the next sweep closes the rest.</summary>
	internal const int MAX_CLOSES_PER_SWEEP = 16;

	private static readonly TimeSpan _minSweepPeriod = TimeSpan.FromSeconds(1);

	private static readonly TimeSpan _maxSweepPeriod = TimeSpan.FromSeconds(30);

	private readonly int _maxIdle;

	private readonly TimeSpan _idleTimeout;

	private readonly TimeSpan _maxLifetime;

	private readonly TimeProvider _timeProvider;

	private readonly ISessionPoolObserver _observer;

	private readonly Func<PooledSession, ValueTask> _close;

	private readonly IdleSessionRegistry _registry;

	// The closes of sessions that lost their lease while idle, so that the disposal ends after them.
	private readonly List<Task> _closing = [];

	private readonly byte[] _hashKey = RandomNumberGenerator.GetBytes(32);

	private readonly Lock _gate = new();

	private readonly List<PooledSession> _idle = [];

	private readonly Dictionary<string, int> _waiting = new(StringComparer.Ordinal);

	private ITimer? _sweepTimer;

	private int _sweeping;

	private Task? _runningSweep;

	private bool _disposed;

	/// <summary>Initializes a new instance of the <see cref="SessionPool"/> class.</summary>
	/// <param name="options">The options; they are copied.</param>
	/// <param name="timeProvider">The clock of the idle times, the lifetimes and the sweep.</param>
	/// <param name="observer">Told what the pool does.</param>
	/// <param name="close">Closes a session and releases its device slot; it never throws.</param>
	/// <param name="registry">The registry of the idle connections of the container; one of its own when <see langword="null"/>.</param>
	/// <exception cref="ArgumentNullException">A required argument is <see langword="null"/>.</exception>
	internal SessionPool(SessionPoolOptions options, TimeProvider timeProvider, ISessionPoolObserver observer, Func<PooledSession, ValueTask> close, IdleSessionRegistry? registry = null)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(timeProvider);
		ArgumentNullException.ThrowIfNull(observer);
		ArgumentNullException.ThrowIfNull(close);

		_maxIdle = Math.Clamp(options.MaxIdleSessions, 1, 256);
		_idleTimeout = options.IdleTimeout;
		_maxLifetime = options.MaxLifetime;
		_timeProvider = timeProvider;
		_observer = observer;
		_close = close;
		_registry = registry ?? new IdleSessionRegistry();
		_registry.Add(this);
	}

	/// <summary>Gets the number of idle sessions in the pool.</summary>
	/// <value>Zero or more.</value>
	internal int IdleCount
	{
		get
		{
			lock (_gate)
			{
				return _idle.Count;
			}
		}
	}

	/// <summary>Gets whether the sweep timer exists.</summary>
	/// <value><see langword="true"/> once a session was pooled, until the pool is disposed.</value>
	internal bool HasSweepTimer
	{
		get
		{
			lock (_gate)
			{
				return _sweepTimer is not null;
			}
		}
	}

	/// <summary>Builds the key of a call.</summary>
	/// <param name="device">The device the call resolved to.</param>
	/// <param name="connection">The connection of the call, with its credentials.</param>
	/// <returns>The key.</returns>
	public PoolKey KeyOf(ResolvedDevice device, DeviceConnectionOptions connection) => PoolKey.Of(device, connection, _hashKey);

	/// <summary>Gives a call a session for a key: a pooled one that passes the health check, else a new one.</summary>
	/// <param name="key">What the call needs.</param>
	/// <param name="openFresh">Opens a new session and takes the device slot for it; it leaves nothing open when it fails.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>The session; give it back with <see cref="ReleaseAsync"/>.</returns>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	public async ValueTask<PooledSession> AcquireAsync(PoolKey key, Func<CancellationToken, Task<(DeviceLease Lease, DeviceSession Session)>> openFresh, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(openFresh);

		if (await TryReuseAsync(key, cancellationToken).ConfigureAwait(false) is { } reused)
		{
			return reused;
		}

		// The call connects anew. It is registered as waiting before it looks once more, so that a session that comes back in between is either found by the second look or closed by its call, never pooled
		// behind a call that then waits for the slot it holds.
		using Waiter waiter = BeginWait(key.Identity);
		if (await TryReuseAsync(key, cancellationToken).ConfigureAwait(false) is { } late)
		{
			return late;
		}

		_observer.Miss(key.DeviceType);
		await EvictDeviceAsync(key.Identity).ConfigureAwait(false);

		(DeviceLease lease, DeviceSession session) = await openFresh(cancellationToken).ConfigureAwait(false);
		_observer.InUseChanged(1);
		return new PooledSession(session, lease, key, _timeProvider.GetTimestamp());
	}

	/// <summary>Takes a session back from a call.</summary>
	/// <param name="pooled">The session.</param>
	/// <param name="succeeded">Whether the call ended well; a session that a failed call used is closed.</param>
	/// <returns>A task that completes when the session is pooled or closed. It never throws.</returns>
	public async ValueTask ReleaseAsync(PooledSession pooled, bool succeeded)
	{
		ArgumentNullException.ThrowIfNull(pooled);

		_observer.InUseChanged(-1);
		PooledSession? evicted = null;
		bool pooledNow = false;
		if (succeeded && pooled.Session.IsReusable && !pooled.Lease.LostToken.IsCancellationRequested)
		{
			lock (_gate)
			{
				if (!_disposed && _timeProvider.GetElapsedTime(pooled.CreatedAt) < _maxLifetime && !_waiting.ContainsKey(pooled.Key.Identity) && !_registry.IsClaimed(pooled.Key.Identity))
				{
					if (_idle.Count >= _maxIdle)
					{
						evicted = _idle[0];
						TakeOut(evicted);
					}

					pooled.IdleSince = _timeProvider.GetTimestamp();
					_idle.Add(pooled);
					pooledNow = true;
					_sweepTimer ??= CreateSweepTimer();

					// A lease that is lost already runs the callback here, inside the gate, which the thread holds and may enter again.
					pooled.LostRegistration = pooled.Lease.LostToken.Register(() => Drop(pooled));
				}
			}
		}

		if (evicted is not null)
		{
			await CloseEvictedAsync(evicted, SessionPoolEviction.Capacity).ConfigureAwait(false);
		}

		if (pooledNow)
		{
			_observer.IdleChanged(1);
			return;
		}

		_observer.Discarded(pooled.Key.DeviceType);
		await _close(pooled).ConfigureAwait(false);
	}

	/// <summary>Closes the idle sessions that are past their idle time or their lifetime, or that the device closed.</summary>
	/// <returns>A task that completes when the sessions are closed. It never throws.</returns>
	internal async Task SweepAsync()
	{
		List<(PooledSession Session, SessionPoolEviction Reason)> due = [];
		lock (_gate)
		{
			for (int index = 0; index < _idle.Count && due.Count < MAX_CLOSES_PER_SWEEP; index++)
			{
				PooledSession candidate = _idle[index];
				if (WhyStale(candidate) is { } reason)
				{
					due.Add((candidate, reason));
				}
			}

			foreach ((PooledSession session, _) in due)
			{
				TakeOut(session);
			}
		}

		await Task.WhenAll(due.Select(entry => CloseEvictedAsync(entry.Session, entry.Reason).AsTask())).ConfigureAwait(false);
	}

	/// <summary>Stops the sweep, waits for a sweep that is closing sessions, and closes every idle session.</summary>
	/// <returns>A task that completes when the idle sessions and the sessions a running sweep took out of the pool are closed. A session that a call holds is closed when the call gives it back.</returns>
	public async ValueTask DisposeAsync()
	{
		List<PooledSession> idle;
		ITimer? timer;
		lock (_gate)
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;
			timer = _sweepTimer;
			_sweepTimer = null;
			idle = [.. _idle];
			foreach (PooledSession session in idle)
			{
				TakeOut(session);
			}
		}

		_registry.Remove(this);

		if (timer is not null)
		{
			await timer.DisposeAsync().ConfigureAwait(false);
		}

		// The timer is disposed, so no sweep starts from here on; one that started before it holds sessions that are no longer in the pool, and the disposal is not done until it has closed them.
		List<Task> pending = [.. idle.Select(session => CloseEvictedAsync(session, SessionPoolEviction.Disposed).AsTask())];
		if (Volatile.Read(ref _runningSweep) is { } sweep)
		{
			pending.Add(sweep);
		}

		lock (_gate)
		{
			pending.AddRange(_closing);
		}

		await Task.WhenAll(pending).ConfigureAwait(false);
	}

	/// <summary>Takes the best pooled session for a key and checks that it still answers.</summary>
	private async ValueTask<PooledSession?> TryReuseAsync(PoolKey key, CancellationToken cancellationToken)
	{
		while (true)
		{
			cancellationToken.ThrowIfCancellationRequested();

			PooledSession? candidate = null;
			List<(PooledSession Session, SessionPoolEviction Reason)> stale = [];
			lock (_gate)
			{
				for (int index = _idle.Count - 1; index >= 0; index--)
				{
					PooledSession entry = _idle[index];
					if (entry.Key != key)
					{
						continue;
					}

					TakeOut(entry);
					if (WhyStale(entry) is { } reason)
					{
						stale.Add((entry, reason));
						continue;
					}

					candidate = entry;
					break;
				}
			}

			foreach ((PooledSession session, SessionPoolEviction reason) in stale)
			{
				await CloseEvictedAsync(session, reason).ConfigureAwait(false);
			}

			if (candidate is null)
			{
				return null;
			}

			_observer.IdleChanged(-1);
			_observer.InUseChanged(1);
			bool answers;
			try
			{
				answers = await candidate.Session.IsResponsiveAsync(HealthCheckLimit, cancellationToken).ConfigureAwait(false);
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				// The caller's own cancellation, or a failure that the health check does not turn into "no answer": the session is in an unknown state, so it is closed, not pooled, and this exception propagates.
				_observer.InUseChanged(-1);
				await CloseAfterFailedCheckAsync(candidate).ConfigureAwait(false);
				throw;
			}

			if (answers && candidate.Lease.LostToken.IsCancellationRequested)
			{
				// The lease was lost during the health check, while the session was out of the pool and nothing watched it.
				_observer.InUseChanged(-1);
				await CloseEvictedAsync(candidate, SessionPoolEviction.LeaseLost, idle: false).ConfigureAwait(false);
				continue;
			}

			if (answers)
			{
				candidate.IdleSince = 0;
				_observer.Hit(key.DeviceType);
				return candidate;
			}

			_observer.InUseChanged(-1);
			_observer.HealthCheckFailed(key.DeviceType);
			await CloseEvictedAsync(candidate, SessionPoolEviction.HealthCheck, idle: false).ConfigureAwait(false);
		}
	}

	/// <summary>Closes the session whose health check threw, without letting a failure of the close replace the exception of the check.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The caller is propagating the failure of the health check, which a failure of the close must not replace.")]
	private async ValueTask CloseAfterFailedCheckAsync(PooledSession session)
	{
		try
		{
			await CloseEvictedAsync(session, SessionPoolEviction.HealthCheck, idle: false).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			// Swallowed on purpose: see above.
		}
	}

	/// <summary>Gets whether an idle session holds a slot under a lease key.</summary>
	/// <param name="leaseKey">The key of the lease, which is the identity of the device (<see cref="ResolvedDevice.Identity"/>), in any case.</param>
	/// <returns><see langword="true"/> when at least one idle session of the device is pooled now; a session that a call is using is not idle. The answer can be out of date by the time the caller acts on it.</returns>
	public bool HasIdleOf(string leaseKey)
	{
		string key = leaseKey.ToUpperInvariant();
		lock (_gate)
		{
			return _idle.Exists(session => string.Equals(session.Key.Identity, key, StringComparison.Ordinal));
		}
	}

	/// <summary>Closes the idle sessions of a device, for a caller that was refused a slot of the device, so that an idle session does not hold the slot it needs.</summary>
	/// <param name="leaseKey">The key of the lease, which is the identity of the device (<see cref="ResolvedDevice.Identity"/>), in any case.</param>
	/// <returns>A task that completes when the idle sessions of the device are closed. It never throws. A session that a
	/// call is using is not idle and stays open, and so do the sessions of other devices. Each close is bounded by the
	/// close timeout of the session and is reported to the pool instruments as an eviction
	/// (<see cref="SessionPoolEviction.DeviceSlot"/>).</returns>
	public ValueTask CloseIdleOfAsync(string leaseKey) => EvictDeviceAsync(leaseKey.ToUpperInvariant());

	/// <summary>Closes the idle sessions of a device, whatever their credentials, because they hold the slots a call is about to wait for.</summary>
	/// <param name="identity">The identity of the device in upper case, as <see cref="PoolKey.Identity"/> holds it.</param>
	private async ValueTask EvictDeviceAsync(string identity)
	{
		List<PooledSession> held;
		lock (_gate)
		{
			held = [.. _idle.Where(session => string.Equals(session.Key.Identity, identity, StringComparison.Ordinal))];
			foreach (PooledSession session in held)
			{
				TakeOut(session);
			}
		}

		await Task.WhenAll(held.Select(session => CloseEvictedAsync(session, SessionPoolEviction.DeviceSlot).AsTask())).ConfigureAwait(false);
	}

	// Called inside the gate. Unregister does not wait for a callback that is running, which may be waiting for the gate.
	private void TakeOut(PooledSession session)
	{
		_ = _idle.Remove(session);
		_ = session.LostRegistration.Unregister();
	}

	// The callback of a lost lease: the session is closed without holding up the thread that reported the loss. The close is noted here, so a disposal that comes in between waits for it.
	private void Drop(PooledSession session)
	{
		lock (_gate)
		{
			if (!_idle.Contains(session))
			{
				return;
			}

			TakeOut(session);
			_ = _closing.RemoveAll(static task => task.IsCompleted);
			_closing.Add(Task.Run(() => CloseLostAsync(session), CancellationToken.None));
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Nobody awaits this close but the disposal, which it must not fail: a failure is reported to the observer, as one of a sweep is.")]
	private async Task CloseLostAsync(PooledSession session)
	{
		try
		{
			await CloseEvictedAsync(session, SessionPoolEviction.LeaseLost).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_observer.SweepFailed(ex);
		}
	}

	private SessionPoolEviction? WhyStale(PooledSession session)
	{
		if (session.Lease.LostToken.IsCancellationRequested)
		{
			return SessionPoolEviction.LeaseLost;
		}

		if (_timeProvider.GetElapsedTime(session.CreatedAt) >= _maxLifetime)
		{
			return SessionPoolEviction.Lifetime;
		}

		if (_timeProvider.GetElapsedTime(session.IdleSince) >= _idleTimeout)
		{
			return SessionPoolEviction.IdleTimeout;
		}

		return session.Session.IsAlive ? null : SessionPoolEviction.Closed;
	}

	private async ValueTask CloseEvictedAsync(PooledSession session, SessionPoolEviction reason, bool idle = true)
	{
		if (idle)
		{
			_observer.IdleChanged(-1);
		}

		_observer.Evicted(session.Key.DeviceType, reason);
		await _close(session).ConfigureAwait(false);
	}

	private Waiter BeginWait(string identity)
	{
		lock (_gate)
		{
			_waiting[identity] = _waiting.GetValueOrDefault(identity) + 1;
		}

		return new Waiter(this, identity);
	}

	private void EndWait(string identity)
	{
		lock (_gate)
		{
			if (_waiting.TryGetValue(identity, out int count) && count > 1)
			{
				_waiting[identity] = count - 1;
			}
			else
			{
				_ = _waiting.Remove(identity);
			}
		}
	}

	/// <summary>Creates the sweep timer; called under the gate.</summary>
	private ITimer CreateSweepTimer()
	{
		TimeSpan period = TimeSpan.FromTicks(Math.Clamp((_idleTimeout / 2).Ticks, _minSweepPeriod.Ticks, _maxSweepPeriod.Ticks));
		return _timeProvider.CreateTimer(static state => ((SessionPool)state!).StartSweep(), this, period, period);
	}

	private void StartSweep()
	{
		// A sweep that is still running is not started again: the closes of a slow device must not pile up.
		if (Interlocked.CompareExchange(ref _sweeping, 1, 0) != 0)
		{
			return;
		}

		// Published while this sweep owns the flag, so no other sweep can replace it before it is finished.
		TaskCompletionSource finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Volatile.Write(ref _runningSweep, finished.Task);
		_ = SweepOnceAsync(finished);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A timer callback must not fail the process: a sweep that fails is reported to the observer and the next one runs on schedule.")]
	private async Task SweepOnceAsync(TaskCompletionSource finished)
	{
		try
		{
			await SweepAsync().ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_observer.SweepFailed(ex);
		}
		finally
		{
			_ = finished.TrySetResult();
			Volatile.Write(ref _sweeping, 0);
		}
	}

	private sealed class Waiter(SessionPool pool, string identity) : IDisposable
	{
		public void Dispose() => pool.EndWait(identity);
	}
}
