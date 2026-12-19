// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

internal sealed partial class StoreBackedDeviceLeaseCoordinator
{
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

		/// <summary>Loses a lease that the coordinator stops renewing while it is held, and stops its heartbeat.</summary>
		public void Abandon()
		{
			Lose();
			Stop();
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
