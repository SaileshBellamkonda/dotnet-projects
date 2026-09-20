// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Leasing.InMemory;

/// <summary>
/// An <see cref="IDeviceLeaseStore"/> that keeps its grants in the memory of the process: the first backend of the lease store seam, and the reference that every other backend is checked against.
/// </summary>
/// <remarks>
/// <para>
/// The store is not redundant with the in-process lease coordinator. That coordinator counts the sessions with semaphores, ignores the time-to-live and the failure policy, and cannot lose a lease. A store-backed
/// coordinator over this store honours all three, so it is the testable model of a coordinator over a store that lives elsewhere (a database, a cache): leases lapse when their time-to-live runs out on the clock of the
/// store, a holder must renew, and a lease that was not renewed in time is lost. The limit is local to the store instance, so two service providers that share one instance (<see cref="LeaseStoreBuilderExtensions.UseLeaseStore(INetTillerBuilder, IDeviceLeaseStore)"/>)
/// limit the sessions together, as two workers that share a store do.
/// </para>
/// <para>
/// A key exists only while a grant of it is held: a key whose grants were all released leaves the table at once, and the grants that lapsed are dropped when the store is used, on a sweep that runs at most once a minute
/// of the clock of the store, so the table cannot grow without bound. The fencing token is one counter for the whole store, so it grows with every grant and therefore for every key. Time is kept on the monotonic timestamp
/// of the <see cref="TimeProvider"/> of the constructor, so a change of the wall clock does not lapse a grant. The store is safe for concurrent calls; one lock guards the table, and no call waits for room.
/// </para>
/// </remarks>
public sealed class InMemoryLeaseStore : IDeviceLeaseStore
{
	private static readonly TimeSpan _sweepInterval = TimeSpan.FromMinutes(1);

	private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

	private readonly Lock _sync = new();

	private readonly TimeProvider _timeProvider;

	private long _lastFence;

	private long _nextSweep;

	/// <summary>Initializes a new instance of the <see cref="InMemoryLeaseStore"/> class.</summary>
	/// <param name="timeProvider">The clock the grants expire on, or <see langword="null"/> for <see cref="TimeProvider.System"/>. A coordinator that renews the grants of this store must be given the same clock, or the renewals and the expiry disagree on the time.</param>
	public InMemoryLeaseStore(TimeProvider? timeProvider = null)
	{
		_timeProvider = timeProvider ?? TimeProvider.System;
	}

	/// <summary>Gets the number of keys that currently have a grant held.</summary>
	/// <value>Zero when the store is idle. A key whose grants lapsed is counted until the store is used again after the next sweep.</value>
	internal int TrackedKeyCount
	{
		get
		{
			lock (_sync)
			{
				return _entries.Count;
			}
		}
	}

	/// <summary>Asks for the slots of a device without waiting for them.</summary>
	/// <param name="claim">What to take.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the grant, or busy with the time until the earliest grant of the key lapses when the claim does not fit. The task is complete when the method returns.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="claim"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="claim"/> is not valid; see <see cref="DeviceLeaseClaim.Validate"/>.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled before the call; nothing is taken then.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	public ValueTask<DeviceLeaseAcquisition> TryAcquireAsync(DeviceLeaseClaim claim, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(claim);
		IReadOnlyList<string> problems = claim.Validate();
		if (problems.Count > 0)
		{
			throw new ArgumentException("The lease claim is invalid: " + string.Join(" ", problems), nameof(claim));
		}

		cancellationToken.ThrowIfCancellationRequested();

		long now = _timeProvider.GetTimestamp();
		lock (_sync)
		{
			Sweep(now);

			if (!_entries.TryGetValue(claim.Key, out Entry? entry))
			{
				entry = new Entry();
				_entries.Add(claim.Key, entry);
			}

			entry.Purge(now);
			if (entry.Holders.Count == 0)
			{
				// No grant of the key is held (the key is new, or every grant of it lapsed), so this claim is the first one and fixes the capacity.
				entry.Capacity = claim.Capacity;
			}

			int wanted = Math.Min(claim.Slots, entry.Capacity);
			if (entry.Capacity - entry.Used >= wanted)
			{
				Holder holder = new(++_lastFence, wanted, claim.Ttl, After(now, claim.Ttl));
				entry.Holders.Add(holder);
				DeviceLeaseGrant grant = new() { Key = claim.Key, Slots = wanted, FenceToken = holder.Fence, Ttl = claim.Ttl };
				return ValueTask.FromResult(new DeviceLeaseAcquisition { Status = DeviceLeaseAcquisitionStatus.Granted, Grant = grant });
			}

			// The key has a holder, or the claim would have been granted: say when the earliest grant lapses, the soonest the answer can change without a release.
			return ValueTask.FromResult(new DeviceLeaseAcquisition { Status = DeviceLeaseAcquisitionStatus.Busy, RetryAfter = _timeProvider.GetElapsedTime(now, entry.EarliestExpiry) });
		}
	}

	/// <summary>Extends a grant by its time-to-live, counted from now on the clock of the store.</summary>
	/// <param name="grant">The grant to renew.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns <see langword="true"/> when the grant was extended; <see langword="false"/> when it lapsed, was released, or its slots went to another holder. The task is complete when the method returns.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="grant"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled before the call; nothing is changed then.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	public ValueTask<bool> RenewAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(grant);
		cancellationToken.ThrowIfCancellationRequested();

		long now = _timeProvider.GetTimestamp();
		lock (_sync)
		{
			if (!_entries.TryGetValue(grant.Key, out Entry? entry) || entry.Find(grant.FenceToken) is not { } holder)
			{
				return ValueTask.FromResult(false);
			}

			if (holder.ExpiresAt <= now)
			{
				// The grant lapsed before this renewal: it is gone, whether or not anyone else wants the slots.
				_ = entry.Holders.Remove(holder);
				DropIfEmpty(grant.Key, entry);
				return ValueTask.FromResult(false);
			}

			// The store renews by the time-to-live it holds for the grant: the one in the grant is what the caller says, and the clock and the term are the store's to judge.
			holder.ExpiresAt = After(now, holder.Ttl);
			return ValueTask.FromResult(true);
		}
	}

	/// <summary>Gives the slots of a grant back.</summary>
	/// <param name="grant">The grant to release.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the slots are free; it is complete when the method returns. Releasing a grant that was released or lapsed changes nothing.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="grant"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled before the call; nothing is changed then.</exception>
	/// <remarks>
	/// <para>
	/// This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.
	/// </para>
	/// </remarks>
	public ValueTask ReleaseAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(grant);
		cancellationToken.ThrowIfCancellationRequested();

		lock (_sync)
		{
			if (_entries.TryGetValue(grant.Key, out Entry? entry) && entry.Find(grant.FenceToken) is { } holder)
			{
				_ = entry.Holders.Remove(holder);
				DropIfEmpty(grant.Key, entry);
			}
		}

		return ValueTask.CompletedTask;
	}

	// Adds a duration to a timestamp of the clock without overflowing: a time-to-live that does not fit lasts for good.
	private long After(long now, TimeSpan duration)
	{
		double ticks = duration.TotalSeconds * _timeProvider.TimestampFrequency;
		return ticks >= long.MaxValue - now ? long.MaxValue : now + (long)ticks;
	}

	// Drops the grants that lapsed, in every key, at most once per interval of the clock of the store. Called with the lock held.
	private void Sweep(long now)
	{
		if (now < _nextSweep)
		{
			return;
		}

		foreach ((string key, Entry entry) in _entries)
		{
			entry.Purge(now);
			DropIfEmpty(key, entry);
		}

		_nextSweep = After(now, _sweepInterval);
	}

	private void DropIfEmpty(string key, Entry entry)
	{
		if (entry.Holders.Count == 0)
		{
			_ = _entries.Remove(key);
		}
	}

	/// <summary>One grant that is held: the slots it holds, the term it is renewed by, and when it lapses.</summary>
	private sealed class Holder(long fence, int slots, TimeSpan ttl, long expiresAt)
	{
		public long Fence { get; } = fence;

		public int Slots { get; } = slots;

		public TimeSpan Ttl { get; } = ttl;

		public long ExpiresAt { get; set; } = expiresAt;
	}

	/// <summary>The grants of one key, and the capacity that the claim that started them fixed.</summary>
	private sealed class Entry
	{
		public int Capacity { get; set; }

		public List<Holder> Holders { get; } = [];

		public int Used => Holders.Sum(static holder => holder.Slots);

		public long EarliestExpiry => Holders.Min(static holder => holder.ExpiresAt);

		public Holder? Find(long fence) => Holders.Find(holder => holder.Fence == fence);

		/// <summary>Drops the grants that lapsed by <paramref name="now"/>.</summary>
		/// <param name="now">The timestamp of the clock of the store.</param>
		public void Purge(long now) => _ = Holders.RemoveAll(holder => holder.ExpiresAt <= now);
	}
}
