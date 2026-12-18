// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the endpoint model is experimental; NetTiller.Core implements it

using GoldBull.NetTiller.Core.Health;

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// Keeps the connections of the endpoint requests that ask for reuse while no caller holds them. An idle connection keeps its slot, as a pooled command-line session does.
/// </summary>
/// <remarks>
/// <para>
/// A connection is served only to a request with the same <see cref="EndpointPoolKey"/>. It is closed when it was idle for longer than the pool allows, when its lease is lost, when its carrier is dead, when the pool is full, when a caller needs its slot
/// and when the pool is disposed.
/// </para>
/// <para>All members are thread-safe, and no close runs while the gate of the pool is held.</para>
/// </remarks>
internal sealed class EndpointPool : IAsyncDisposable
{
	internal const int MAX_IDLE = 256;

	private const int MAX_CLOSES_PER_SWEEP = 16;

	private static readonly TimeSpan _minSweepPeriod = TimeSpan.FromSeconds(1);

	private static readonly TimeSpan _maxSweepPeriod = TimeSpan.FromSeconds(30);

	private readonly TimeSpan _idleTimeout;

	private readonly TimeProvider _timeProvider;

	private readonly NetTillerHealthCounters _counters;

	private readonly Lock _gate = new();

	private readonly List<PooledEndpoint> _idle = [];

	// The callers that are asking for a slot, by the key of the lease: a connection that comes back for that key is closed and not pooled, so the caller gets the slot.
	private readonly Dictionary<string, int> _waiting = new(StringComparer.OrdinalIgnoreCase);

	// The closes that are running, so that the disposal ends after them.
	private readonly List<Task> _closing = [];

	private ITimer? _sweepTimer;

	private bool _disposed;

	internal EndpointPool(TimeSpan idleTimeout, TimeProvider timeProvider, NetTillerHealthCounters counters)
	{
		ArgumentNullException.ThrowIfNull(timeProvider);
		ArgumentNullException.ThrowIfNull(counters);

		_idleTimeout = idleTimeout;
		_timeProvider = timeProvider;
		_counters = counters;
	}

	/// <summary>Takes the idle connection of a key out of the pool, closing the ones of the key that can no longer serve.</summary>
	/// <param name="key">The key of the request.</param>
	/// <returns>A task that returns the connection, which the caller gives back with <see cref="ReturnAsync"/>, or <see langword="null"/> when there is none.</returns>
	internal async ValueTask<PooledEndpoint?> TryTakeAsync(EndpointPoolKey key)
	{
		while (true)
		{
			PooledEndpoint found;
			Task close;
			lock (_gate)
			{
				int index = _idle.FindLastIndex(entry => entry.Key == key);
				if (index < 0)
				{
					return null;
				}

				found = _idle[index];
				if (!IsStale(found))
				{
					Remove(found);
					_counters.EndpointPoolInUseChanged(1);
					_counters.EndpointPoolHit();
					return found;
				}

				close = Evict(found);
			}

			await close.ConfigureAwait(false);
		}
	}

	/// <summary>Records a connection that was opened for the pool and is held by its caller now.</summary>
	internal void Opened()
	{
		_counters.EndpointPoolMiss();
		_counters.EndpointPoolInUseChanged(1);
	}

	/// <summary>Gives a connection back: it is kept when it can serve another caller and nobody waits for its slot, and closed otherwise.</summary>
	/// <param name="entry">The connection.</param>
	/// <param name="reusable">Whether the caller left it fit for another call.</param>
	/// <returns>A task that ends when the connection is pooled or closed.</returns>
	internal async ValueTask ReturnAsync(PooledEndpoint entry, bool reusable)
	{
		ArgumentNullException.ThrowIfNull(entry);

		_counters.EndpointPoolInUseChanged(-1);
		Task evicted = Task.CompletedTask;
		bool kept = false;
		if (reusable && !entry.Slot.LostToken.IsCancellationRequested && entry.Session.IsAlive)
		{
			lock (_gate)
			{
				if (!_disposed && !_waiting.ContainsKey(entry.Endpoint.PoolKey))
				{
					if (_idle.Count >= MAX_IDLE)
					{
						evicted = Evict(_idle[0]);
					}

					entry.IdleSince = _timeProvider.GetTimestamp();
					_idle.Add(entry);
					_counters.EndpointPoolIdleChanged(1);
					kept = true;
					_sweepTimer ??= CreateSweepTimer();

					// A lease that is lost already runs the callback here, inside the gate, which the thread holds and may enter again.
					entry.LostRegistration = entry.Slot.LostToken.Register(() => Drop(entry));
				}
			}
		}

		await evicted.ConfigureAwait(false);
		if (!kept)
		{
			_counters.EndpointPoolDiscarded();
			await entry.Session.DisposeAsync().ConfigureAwait(false);
		}
	}

	/// <summary>Gets whether an idle connection holds a slot under a lease key.</summary>
	/// <param name="leaseKey">The key of the lease.</param>
	/// <returns><see langword="true"/> when one does.</returns>
	internal bool HasIdleOf(string leaseKey)
	{
		lock (_gate)
		{
			return _idle.Exists(entry => Holds(entry, leaseKey));
		}
	}

	/// <summary>Closes the idle connections that hold a slot under a lease key, whatever their credentials.</summary>
	/// <param name="leaseKey">The key of the lease.</param>
	/// <returns>A task that ends when their slots are given back.</returns>
	internal async ValueTask CloseIdleOfAsync(string leaseKey)
	{
		Task[] closes;
		lock (_gate)
		{
			PooledEndpoint[] held = [.. _idle.Where(entry => Holds(entry, leaseKey))];
			closes = [.. held.Select(Evict)];
		}

		await Task.WhenAll(closes).ConfigureAwait(false);
	}

	/// <summary>Registers a caller that is about to ask for a slot, until the returned object is disposed.</summary>
	/// <param name="leaseKey">The key of the lease.</param>
	/// <returns>The registration.</returns>
	internal IDisposable BeginWait(string leaseKey)
	{
		lock (_gate)
		{
			_waiting[leaseKey] = _waiting.GetValueOrDefault(leaseKey) + 1;
		}

		return new Waiter(this, leaseKey);
	}

	/// <summary>Closes the idle connections that can no longer serve, at most sixteen of them.</summary>
	/// <returns>A task that ends when they are closed.</returns>
	internal async Task SweepAsync()
	{
		Task[] closes;
		lock (_gate)
		{
			PooledEndpoint[] due = [.. _idle.Where(IsStale).Take(MAX_CLOSES_PER_SWEEP)];
			closes = [.. due.Select(Evict)];
		}

		await Task.WhenAll(closes).ConfigureAwait(false);
	}

	/// <summary>Closes every idle connection; a connection that comes back afterwards is closed. It does not throw.</summary>
	/// <returns>A task that ends when the connections that were closing are closed.</returns>
	public async ValueTask DisposeAsync()
	{
		ITimer? timer;
		Task[] closing;
		lock (_gate)
		{
			_disposed = true;
			timer = _sweepTimer;
			_sweepTimer = null;
			PooledEndpoint[] idle = [.. _idle];
			foreach (PooledEndpoint entry in idle)
			{
				_ = Evict(entry);
			}

			closing = [.. _closing];
		}

		if (timer is not null)
		{
			await timer.DisposeAsync().ConfigureAwait(false);
		}

		await Task.WhenAll(closing).ConfigureAwait(false);
	}

	private static bool Holds(PooledEndpoint entry, string leaseKey) => string.Equals(entry.Endpoint.PoolKey, leaseKey, StringComparison.OrdinalIgnoreCase);

	// Called inside the gate. Unregister does not wait for a callback that is running, which may be waiting for the gate.
	private void Remove(PooledEndpoint entry)
	{
		_ = _idle.Remove(entry);
		_ = entry.LostRegistration.Unregister();
		_counters.EndpointPoolIdleChanged(-1);
	}

	// Called inside the gate: takes an idle connection out and starts its close away from the gate. The close is noted here, so a disposal that comes in between waits for it. The disposal of a session does not throw.
	private Task Evict(PooledEndpoint entry)
	{
		Remove(entry);
		_counters.EndpointPoolEvicted();
		Task close = Task.Run(() => entry.Session.DisposeAsync().AsTask(), CancellationToken.None);
		_ = _closing.RemoveAll(static task => task.IsCompleted);
		_closing.Add(close);
		return close;
	}

	// The callback of a lost lease: the connection is closed without holding up the thread that reported the loss.
	private void Drop(PooledEndpoint entry)
	{
		lock (_gate)
		{
			if (_idle.Contains(entry))
			{
				_ = Evict(entry);
			}
		}
	}

	private bool IsStale(PooledEndpoint entry) =>
		entry.Slot.LostToken.IsCancellationRequested || _timeProvider.GetElapsedTime(entry.IdleSince) >= _idleTimeout || !entry.Session.IsAlive;

	private ITimer CreateSweepTimer()
	{
		TimeSpan period = TimeSpan.FromTicks(Math.Clamp((_idleTimeout / 2).Ticks, _minSweepPeriod.Ticks, _maxSweepPeriod.Ticks));
		return _timeProvider.CreateTimer(static state => _ = ((EndpointPool)state!).SweepAsync(), this, period, period);
	}

	private void EndWait(string leaseKey)
	{
		lock (_gate)
		{
			if (_waiting.TryGetValue(leaseKey, out int count) && count > 1)
			{
				_waiting[leaseKey] = count - 1;
			}
			else
			{
				_ = _waiting.Remove(leaseKey);
			}
		}
	}

	private sealed class Waiter(EndpointPool pool, string leaseKey) : IDisposable
	{
		public void Dispose() => pool.EndWait(leaseKey);
	}
}

/// <summary>
/// A connection that the pool lends and keeps: its key, where it goes, the slot it counts in and the open connection.
/// </summary>
internal sealed class PooledEndpoint(EndpointPoolKey key, ResolvedEndpoint endpoint, DeviceLease slot, EndpointSession session)
{
	internal EndpointPoolKey Key => key;

	internal ResolvedEndpoint Endpoint => endpoint;

	internal DeviceLease Slot => slot;

	internal EndpointSession Session => session;

	internal long IdleSince { get; set; }

	internal CancellationTokenRegistration LostRegistration { get; set; }
}
