// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// An <see cref="IDeviceLeaseCoordinator"/> that keeps its leases in an <see cref="IDeviceLeaseStore"/>: it asks the store for the slots, waits and asks again while the store answers busy, renews each lease in the
/// background while it is held, and applies the failure policy of the request when the store cannot be reached.
/// </summary>
/// <remarks>
/// <para>
/// <b>Claims and waiting.</b> The coordinator trims the key of the request and folds it to upper case, so devices whose keys differ only in case share their slots, and asks the store once for each attempt. The store never
/// waits, so the coordinator does: after a busy answer it waits for a release in this process, or for a poll of the store (250 milliseconds, doubling to 2 seconds, sooner when the store says when asking again can help), and
/// asks again, until the wait limit of the request runs out (<see cref="DeviceBusyException"/>) or the caller cancels. A release in this process wakes the waiters at once; a release in another process is found by the poll.
/// All waiting is measured on the <see cref="TimeProvider"/> of the coordinator. The first call to the store is made before the method yields, so a wait that begins on a free key costs one call.
/// </para>
/// <para>
/// <b>A call that never returns.</b> The coordinator does not trust a store to time out its own calls. A claim is given what is left of the wait limit of the request, but never less than five seconds (a request that does
/// not wait, such as a probe, still lets the store answer), and a request that waits without limit puts no bound on the call, although the caller can still cancel it. A release is given the shorter of the time-to-live of the
/// grant and five seconds. A call that runs out of time on the <see cref="TimeProvider"/> of the coordinator is abandoned, the token it was given is cancelled, and the expiry counts as an exception of the store: the
/// failure policy of the request applies to a claim, and a release is logged as failed. A store that ignores its token may still answer an abandoned claim later with a grant; nobody holds that grant, so the coordinator
/// releases it when it arrives. A renewal is not bounded: a renewal that never returns keeps the next one from starting, so a lease that fails closed is lost once its
/// time-to-live has passed since the last renewal that worked, and a lease that fails open is kept, as for any renewal that fails.
/// </para>
/// <para>
/// <b>The heartbeat.</b> A lease is renewed at a third of the time-to-live that the store granted, on a timer of the <see cref="TimeProvider"/>, and the renewal runs inline on the timer callback. A store that answers
/// <see langword="false"/> has lapsed the grant or given its slots to another holder, so the lease is lost under either failure policy. A renewal that throws is repeated at the next beat. A lease with
/// <see cref="DeviceLeaseFailurePolicy.FailClosed"/> is lost once no renewal has worked within its time-to-live, counted from the start of the last renewal that worked, because the store has lapsed it by then; a lease with
/// <see cref="DeviceLeaseFailurePolicy.FailOpen"/> is never lost by a failing renewal, so a read goes on while the store is down. A lost lease cancels <see cref="DeviceLease.LostToken"/> once, stops its heartbeat, and stays
/// held by the caller until the caller disposes it. A lease that is released normally never cancels its token, also when a renewal that was in flight is answered false or fails after the release began, because the store
/// handled the release first. A heartbeat belongs to its lease: a lease that is never disposed is renewed until the coordinator is disposed.
/// </para>
/// <para>
/// <b>A store that fails.</b> Any exception of the store other than a cancellation of the caller's token means the store is unavailable, at the first call and at any later poll of a wait. With
/// <see cref="DeviceLeaseFailurePolicy.FailClosed"/> the request fails at once with a <see cref="DeviceLeaseStoreException"/> whose message is fixed and which has no inner exception, because the exception of a store can name
/// hosts or credentials; the bounded type name of the cause is logged. With <see cref="DeviceLeaseFailurePolicy.FailOpen"/> the request is granted a lease under the limit of the local process (the in-process counting of
/// sessions) with the fencing token 0, which no store gave and which is older than any real grant, so a downstream that fences rejects it. Such leases are local only: two processes can both hold the device while the store is
/// down, which is the trade of the policy. An answer that contradicts its status is treated as an unavailable store: no answer at all (<see langword="null"/>), granted and no grant, a grant that holds no slot, a grant with no
/// time-to-live, or a grant with a fencing token below 1 (0 is the token of a lease that no store gave, so a store never hands it out); a grant that comes with such an answer is released at once.
/// </para>
/// <para>
/// <b>Release.</b> Disposing a lease stops its heartbeat, releases the grant in the store, and wakes the waiters of this process. A store that fails the release, or does not return from it in time, does not make the disposal throw: the failure is logged by
/// its type name, and the slots lapse by their time-to-live. The coordinator holds no lock while it calls the store or cancels a token.
/// </para>
/// </remarks>
internal sealed class StoreBackedDeviceLeaseCoordinator : IDeviceLeaseCoordinator, IDisposable
{
	/// <summary>The message of the exception that a request gets when the store is unavailable and the request fails closed.</summary>
	internal const string STORE_UNAVAILABLE_MESSAGE = "The lease store could not be reached, so no lease was granted.";

	/// <summary>The fencing token of a lease that was granted under the local limit because the store was down: no store gave it, and it is older than any real grant.</summary>
	internal const long LOCAL_FENCE_TOKEN = 0;

	private const int POLL_INITIAL_MILLISECONDS = 250;

	private const int POLL_MAX_MILLISECONDS = 2_000;

	private const int POLL_DOUBLINGS = 3;

	private const int MIN_DELAY_MILLISECONDS = 10;

	private const int MIN_CALL_LIMIT_SECONDS = 5;

	private const int RELEASE_LIMIT_SECONDS = 5;

	private const string INVALID_ANSWER = "InvalidAnswer";

	// The longest interval between two renewals, so the timer of a lease with a very long time-to-live stays inside what a timer accepts; renewing more often than a third of the term is always safe.
	private static readonly TimeSpan _longestHeartbeat = TimeSpan.FromDays(1);

	private static readonly TimeSpan _minCallLimit = TimeSpan.FromSeconds(MIN_CALL_LIMIT_SECONDS);

	private static readonly TimeSpan _releaseLimit = TimeSpan.FromSeconds(RELEASE_LIMIT_SECONDS);

	private readonly IDeviceLeaseStore _store;

	private readonly TimeProvider _timeProvider;

	private readonly ILogger? _logger;

	private readonly InProcessDeviceLeaseCoordinator _local;

	private readonly ConcurrentDictionary<Heartbeat, byte> _heartbeats = new();

	private TaskCompletionSource _released = NewSignal();

	private int _disposed;

	/// <summary>Initializes a new instance of the <see cref="StoreBackedDeviceLeaseCoordinator"/> class.</summary>
	/// <param name="store">The store that holds the leases.</param>
	/// <param name="timeProvider">The clock that measures the waits and the intervals of the heartbeat, or <see langword="null"/> for <see cref="TimeProvider.System"/>. A store that expires its grants on a clock of its own must be given the same clock in a test that drives it with a fake one.</param>
	/// <param name="logger">The logger of the failures of the store, or <see langword="null"/> for none.</param>
	/// <exception cref="ArgumentNullException"><paramref name="store"/> is <see langword="null"/>.</exception>
	internal StoreBackedDeviceLeaseCoordinator(IDeviceLeaseStore store, TimeProvider? timeProvider = null, ILogger? logger = null)
	{
		ArgumentNullException.ThrowIfNull(store);

		_store = store;
		_timeProvider = timeProvider ?? TimeProvider.System;
		_logger = logger;
		_local = new InProcessDeviceLeaseCoordinator(_timeProvider);
	}

	/// <inheritdoc/>
	public async ValueTask<DeviceLease> AcquireAsync(DeviceLeaseRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		request.ThrowIfInvalid();
		cancellationToken.ThrowIfCancellationRequested();
		ThrowIfDisposed();

		string key = request.Key.Trim();
		DeviceLeaseClaim claim = new() { Key = key.ToUpperInvariant(), Slots = request.Slots, Capacity = request.Capacity, Ttl = request.Ttl };
		long begun = _timeProvider.GetTimestamp();

		for (int attempt = 0; ; attempt++)
		{
			ThrowIfDisposed();

			// The signal of a release is read before the store is asked, so a release that frees the slots after the answer wakes this wait and one before the answer is part of it.
			Task released = _released.Task;
			long asked = _timeProvider.GetTimestamp();
			TimeSpan? callLimit = RemainingOf(request.WaitTimeout, begun) is { } wait ? Max(wait, _minCallLimit) : null;
			DeviceLeaseAcquisition? answer;
			try
			{
				answer = await BoundedAsync(token => _store.TryAcquireAsync(claim, token), callLimit, cancellationToken, ReleaseLateGrant).ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				throw;
			}
			catch (Exception failure) when (failure is not OutOfMemoryException)
			{
				return await StoreUnavailableAsync(request, key, begun, DeviceExceptionSanitizer.Describe(failure).ExceptionType, cancellationToken).ConfigureAwait(false);
			}

			if (answer is { Status: DeviceLeaseAcquisitionStatus.Granted, Grant: { } grant } && IsUsable(grant, claim))
			{
				return Hold(key, request.FailurePolicy, grant, asked);
			}

			if (answer is not { Status: DeviceLeaseAcquisitionStatus.Busy })
			{
				if (answer?.Grant is { } unusable)
				{
					await ReleaseQuietlyAsync(unusable).ConfigureAwait(false);
				}

				return await StoreUnavailableAsync(request, key, begun, INVALID_ANSWER, cancellationToken).ConfigureAwait(false);
			}

			TimeSpan? remaining = RemainingOf(request.WaitTimeout, begun);
			if (remaining is { } left && left <= TimeSpan.Zero)
			{
				throw Busy(key, request);
			}

			await WaitAsync(released, DelayOf(attempt, answer.RetryAfter, remaining), cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Stops the heartbeat of every lease that is still held, and wakes the requests that wait, which then fail with an <see cref="ObjectDisposedException"/>.</summary>
	/// <remarks>The leases that are still held are not released in the store: they lapse by their time-to-live. A lease that is disposed later still releases its grant.</remarks>
	public void Dispose()
	{
		if (Interlocked.Exchange(ref _disposed, 1) != 0)
		{
			return;
		}

		foreach (Heartbeat heartbeat in _heartbeats.Keys)
		{
			heartbeat.Stop();
		}

		Signal();
	}

	private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

	private static bool IsUsable(DeviceLeaseGrant grant, DeviceLeaseClaim claim) => grant.Slots >= 1 && grant.Slots <= claim.Slots && grant.Ttl > TimeSpan.Zero && grant.FenceToken >= 1;

	private static TimeSpan Max(TimeSpan first, TimeSpan second) => first >= second ? first : second;

	private static DeviceBusyException Busy(string key, DeviceLeaseRequest request) =>
		new(
			(request.Slots > 1
				? $"The device '{key}' is busy: {request.Slots} of its {request.Capacity} session slot(s) are needed at once (a file transfer holds the shell and the file channel) and they are not all free."
				: $"The device '{key}' is busy: all {request.Capacity} session slot(s) are in use.") +
			(request.WaitTimeout > TimeSpan.Zero ? $" Gave up waiting after {request.WaitTimeout.TotalSeconds:0.###} seconds." : string.Empty));

	// How long to wait before asking the store again: the poll interval of this attempt, shortened to what the store says when asking again can help (but never below a floor, so a store cannot make the wait spin) and to
	// what is left of the wait limit.
	private static TimeSpan DelayOf(int attempt, TimeSpan? hint, TimeSpan? remaining)
	{
		TimeSpan delay = TimeSpan.FromMilliseconds(Math.Min(POLL_INITIAL_MILLISECONDS << Math.Min(attempt, POLL_DOUBLINGS), POLL_MAX_MILLISECONDS));
		if (hint is { } suggested)
		{
			delay = TimeSpan.FromTicks(Math.Min(delay.Ticks, Math.Max(suggested.Ticks, TimeSpan.FromMilliseconds(MIN_DELAY_MILLISECONDS).Ticks)));
		}

		return remaining is { } left && left < delay ? left : delay;
	}

	private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

	// What is left of a wait limit, or null for a wait without a limit.
	private TimeSpan? RemainingOf(TimeSpan waitTimeout, long begun) =>
		waitTimeout == Timeout.InfiniteTimeSpan ? null : waitTimeout - _timeProvider.GetElapsedTime(begun);

	// Waits for a release in this process or for the delay, whichever comes first, on the clock of the coordinator. The timer of the delay is disposed as soon as the release wins.
	private async Task WaitAsync(Task released, TimeSpan delay, CancellationToken cancellationToken)
	{
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		Task elapsed = Task.Delay(delay, _timeProvider, stop.Token);
		_ = await Task.WhenAny(released, elapsed).ConfigureAwait(false);
		await stop.CancelAsync().ConfigureAwait(false);
		cancellationToken.ThrowIfCancellationRequested();
	}

	// Wakes the requests that wait: slots were freed in this process.
	private void Signal()
	{
		TaskCompletionSource previous = Interlocked.Exchange(ref _released, NewSignal());
		_ = previous.TrySetResult();
	}

	private DeviceLease Hold(string key, DeviceLeaseFailurePolicy policy, DeviceLeaseGrant grant, long acquiredAt)
	{
		Heartbeat heartbeat = new(this, grant, policy, acquiredAt);
		_ = _heartbeats.TryAdd(heartbeat, 0);
		if (Volatile.Read(ref _disposed) != 0)
		{
			heartbeat.Stop();
		}

		return new DeviceLease(key, grant.Slots, grant.FenceToken, heartbeat.ReleaseAsync, heartbeat.LostToken);
	}

	// The store is unavailable: refuse, or continue under the limit of this process, as the policy of the request says. The wait that is left is spent on the local limit.
	private async ValueTask<DeviceLease> StoreUnavailableAsync(DeviceLeaseRequest request, string key, long begun, string exceptionType, CancellationToken cancellationToken)
	{
		if (_logger is not null)
		{
			NetTillerLog.LeaseStoreUnavailable(_logger, request.FailurePolicy, exceptionType);
		}

		if (request.FailurePolicy != DeviceLeaseFailurePolicy.FailOpen)
		{
			throw new DeviceLeaseStoreException(STORE_UNAVAILABLE_MESSAGE);
		}

		TimeSpan? remaining = RemainingOf(request.WaitTimeout, begun);
		DeviceLeaseRequest local = remaining is { } left ? request with { WaitTimeout = left < TimeSpan.Zero ? TimeSpan.Zero : left } : request;
		DeviceLease inner = await _local.AcquireAsync(local, cancellationToken).ConfigureAwait(false);
		return new DeviceLease(
			key,
			inner.Slots,
			LOCAL_FENCE_TOKEN,
			async () =>
			{
				await inner.DisposeAsync().ConfigureAwait(false);
				Signal();
			});
	}

	// Awaits a call to the store that may never return. Without a limit and a token that can be cancelled the call is awaited as it is. Otherwise the wait ends with a TimeoutException when the limit has passed on the clock of the
	// coordinator, or with the cancellation of the caller, whether or not the store looks at the token; in both cases the token the call was given is cancelled so that a store that looks at it stops, and the call itself is
	// abandoned. What an abandoned call ends with later is handed to onAbandoned (an answer nobody waits for), and a failure it ends with is observed. A call that completes at once, as the one of the in-memory store, costs no timer.
	[SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "The task is the store call that this method started, converted to a task so that its wait can be bounded.")]
	private async ValueTask<T> BoundedAsync<T>(Func<CancellationToken, ValueTask<T>> call, TimeSpan? limit, CancellationToken cancellationToken, Action<T>? onAbandoned = null)
	{
		if (limit is null && !cancellationToken.CanBeCanceled)
		{
			return await call(cancellationToken).ConfigureAwait(false);
		}

		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		ValueTask<T> pending = call(stop.Token);
		if (pending.IsCompleted)
		{
			return await pending.ConfigureAwait(false);
		}

		Task<T> abandonable = pending.AsTask();
		try
		{
			return await abandonable.WaitAsync(limit ?? Timeout.InfiniteTimeSpan, _timeProvider, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is TimeoutException or OperationCanceledException)
		{
			// The call is abandoned: tell it to stop, and see to it that what it ends with later is not lost.
			await stop.CancelAsync().ConfigureAwait(false);
			_ = abandonable.ContinueWith(
				task =>
				{
					if (task.IsCompletedSuccessfully)
					{
						onAbandoned?.Invoke(task.Result);
					}
					else
					{
						_ = task.Exception;
					}
				},
				CancellationToken.None,
				TaskContinuationOptions.ExecuteSynchronously,
				TaskScheduler.Default);
			throw;
		}
	}

	// A claim was abandoned (it ran out of time, or the caller cancelled it) and the store answered it after all: the grant it carries belongs to nobody, so it is given back at once and not left to lapse.
	private void ReleaseLateGrant(DeviceLeaseAcquisition? late)
	{
		if (late?.Grant is { } grant)
		{
			_ = ReleaseQuietlyAsync(grant).AsTask();
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A release that fails must not be the failure of the caller: the grant lapses by its time-to-live.")]
	private async ValueTask ReleaseQuietlyAsync(DeviceLeaseGrant grant)
	{
		try
		{
			TimeSpan limit = grant.Ttl > TimeSpan.Zero && grant.Ttl < _releaseLimit ? grant.Ttl : _releaseLimit;
			_ = await BoundedAsync(
				async token =>
				{
					await _store.ReleaseAsync(grant, token).ConfigureAwait(false);
					return true;
				},
				limit,
				CancellationToken.None).ConfigureAwait(false);
		}
		catch (Exception failure) when (failure is not OutOfMemoryException)
		{
			if (_logger is not null)
			{
				NetTillerLog.LeaseReleaseFailed(_logger, DeviceExceptionSanitizer.Describe(failure).ExceptionType);
			}
		}
	}

	/// <summary>The renewal of one granted lease: the timer, the lost token and the state that decides when the lease is lost.</summary>
	private sealed class Heartbeat : IDisposable
	{
		private readonly StoreBackedDeviceLeaseCoordinator _owner;

		private readonly DeviceLeaseGrant _grant;

		private readonly DeviceLeaseFailurePolicy _policy;

		private readonly CancellationTokenSource _lost = new();

		private readonly CancellationTokenSource _stopSource = new();

		private readonly ITimer _timer;

		// The timestamp at which the last renewal that worked started (the claim, until one has): the store counts the term from the moment it handled the call, which is not before this.
		private long _lastRenewed;

		private int _beating;

		private int _stopped;

		private int _lostFlag;

		public Heartbeat(StoreBackedDeviceLeaseCoordinator owner, DeviceLeaseGrant grant, DeviceLeaseFailurePolicy policy, long acquiredAt)
		{
			_owner = owner;
			_grant = grant;
			_policy = policy;
			_lastRenewed = acquiredAt;

			TimeSpan interval = TimeSpan.FromTicks(Math.Max(1, Math.Min(grant.Ttl.Ticks / 3, _longestHeartbeat.Ticks)));
			_timer = owner._timeProvider.CreateTimer(static state => ((Heartbeat)state!).Beat(), this, interval, interval);
		}

		public CancellationToken LostToken => _lost.Token;

		public void Dispose()
		{
			_timer.Dispose();
			_stopSource.Dispose();
			_lost.Dispose();
		}

		/// <summary>Stops the timer and abandons a renewal that is in flight; the lost token is left alone.</summary>
		public void Stop()
		{
			if (Interlocked.Exchange(ref _stopped, 1) != 0)
			{
				return;
			}

			_timer.Dispose();
			_ = _owner._heartbeats.TryRemove(this, out _);
			CancelQuietly(_stopSource);
		}

		/// <summary>Releases the grant in the store and wakes the waiters of this process; it is the release action of the lease.</summary>
		/// <returns>A task that completes when the grant is released, or the release failed and was logged.</returns>
		[SuppressMessage("Reliability", "CA2012:Use ValueTasks correctly", Justification = "The task of the release is awaited at once.")]
		public async ValueTask ReleaseAsync()
		{
			Stop();
			try
			{
				await _owner.ReleaseQuietlyAsync(_grant).ConfigureAwait(false);
			}
			finally
			{
				Dispose();
				_owner.Signal();
			}
		}

		// The timer callback: lose a lease whose term is spent under the policy that fails closed, else renew unless a renewal is still in flight.
		private void Beat()
		{
			if (Volatile.Read(ref _stopped) != 0 || Volatile.Read(ref _lostFlag) != 0)
			{
				return;
			}

			if (_policy == DeviceLeaseFailurePolicy.FailClosed && _owner._timeProvider.GetElapsedTime(Volatile.Read(ref _lastRenewed)) >= _grant.Ttl)
			{
				Lose();
				return;
			}

			if (Interlocked.Exchange(ref _beating, 1) == 0)
			{
				_ = RenewAsync();
			}
		}

		// Runs inline on the timer callback until the first call that does not complete at once, so a store that answers at once (the in-memory store) is renewed on the thread that advances the clock.
		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A renewal runs on a timer, where an exception would end the process: any failure of the store is a failed renewal.")]
		private async Task RenewAsync()
		{
			long started = _owner._timeProvider.GetTimestamp();
			try
			{
				bool renewed = await _owner._store.RenewAsync(_grant, _stopSource.Token).ConfigureAwait(false);
				if (renewed)
				{
					Volatile.Write(ref _lastRenewed, started);
				}
				else
				{
					Lose();
				}
			}
			catch (Exception failure) when (failure is not OutOfMemoryException)
			{
				if (Volatile.Read(ref _stopped) != 0)
				{
					// The lease was released or the coordinator disposed while the renewal was in flight (the stop token of a released lease can throw here too): that is the end of the heartbeat and not a failure of the store.
					return;
				}

				if (_owner._logger is not null)
				{
					NetTillerLog.LeaseRenewalFailed(_owner._logger, _policy, DeviceExceptionSanitizer.Describe(failure).ExceptionType);
				}

				if (_policy == DeviceLeaseFailurePolicy.FailClosed && _owner._timeProvider.GetElapsedTime(Volatile.Read(ref _lastRenewed)) >= _grant.Ttl)
				{
					Lose();
				}
			}
			finally
			{
				Volatile.Write(ref _beating, 0);
			}
		}

		// Cancels the lost token once and stops the heartbeat. A callback of the host that throws must not reach the timer, and the token may be disposed by a release that runs at the same time.
		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A callback of the host runs inside the cancellation; whatever it throws must not reach the timer thread.")]
		private void Lose()
		{
			// A lease that is being released is not lost: a store that handled the release before a renewal that was in flight answers that renewal false, and a renewal that fails after the release began is no failure of the lease.
			if (Volatile.Read(ref _stopped) != 0 || Interlocked.Exchange(ref _lostFlag, 1) != 0)
			{
				return;
			}

			_timer.Dispose();
			try
			{
				_lost.Cancel();
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				// Swallowed on purpose: the token is cancelled, which is the signal.
			}
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The source may be disposed by a release that runs at the same time; the renewal it would have ended is over then.")]
		private static void CancelQuietly(CancellationTokenSource source)
		{
			try
			{
				source.Cancel();
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				// Swallowed on purpose: a registration of the store threw, or the source is gone.
			}
		}
	}
}
