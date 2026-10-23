// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// A lease store over the public contract of <see cref="IDeviceLeaseStore"/> and nothing else, to back the store-backed lease coordinator in the tests of NetTiller.Core: it keeps its grants in memory, on the clock it is
/// given, and keeps every clause of the contract (the first claim of a free key fixes the capacity, the slots of a claim are granted together or not at all, the fencing token grows with every grant of the store, a grant
/// lapses when its time-to-live runs out and is renewed by the time-to-live the store holds for it, and a busy answer says when the earliest grant of the key lapses). The contract suite checks it in the control of the tests of
/// the suite itself (a store without a fault passes every scenario).
/// </summary>
/// <param name="timeProvider">The clock the grants expire on, or <see langword="null"/> for <see cref="TimeProvider.System"/>.</param>
internal sealed class SimpleLeaseStore(TimeProvider? timeProvider = null) : IDeviceLeaseStore
{
	private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

	private readonly Lock _sync = new();

	private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

	private long _lastFence;

	/// <inheritdoc/>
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
			if (!_entries.TryGetValue(claim.Key, out Entry? entry))
			{
				entry = new Entry();
				_entries.Add(claim.Key, entry);
			}

			_ = entry.Holders.RemoveAll(holder => holder.ExpiresAt <= now);
			if (entry.Holders.Count == 0)
			{
				entry.Capacity = claim.Capacity;
			}

			int wanted = Math.Min(claim.Slots, entry.Capacity);
			if (entry.Capacity - entry.Holders.Sum(static holder => holder.Slots) >= wanted)
			{
				Holder holder = new(++_lastFence, wanted, claim.Ttl, After(now, claim.Ttl));
				entry.Holders.Add(holder);
				DeviceLeaseGrant grant = new() { Key = claim.Key, Slots = wanted, FenceToken = holder.Fence, Ttl = claim.Ttl };
				return ValueTask.FromResult(new DeviceLeaseAcquisition { Status = DeviceLeaseAcquisitionStatus.Granted, Grant = grant });
			}

			long earliest = entry.Holders.Min(static holder => holder.ExpiresAt);
			return ValueTask.FromResult(new DeviceLeaseAcquisition { Status = DeviceLeaseAcquisitionStatus.Busy, RetryAfter = _timeProvider.GetElapsedTime(now, earliest) });
		}
	}

	/// <inheritdoc/>
	public ValueTask<bool> RenewAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(grant);
		cancellationToken.ThrowIfCancellationRequested();

		long now = _timeProvider.GetTimestamp();
		lock (_sync)
		{
			if (!_entries.TryGetValue(grant.Key, out Entry? entry) || entry.Holders.Find(candidate => candidate.Fence == grant.FenceToken) is not { } holder)
			{
				return ValueTask.FromResult(false);
			}

			if (holder.ExpiresAt <= now)
			{
				_ = entry.Holders.Remove(holder);
				DropIfEmpty(grant.Key, entry);
				return ValueTask.FromResult(false);
			}

			holder.ExpiresAt = After(now, holder.Ttl);
			return ValueTask.FromResult(true);
		}
	}

	/// <inheritdoc/>
	public ValueTask ReleaseAsync(DeviceLeaseGrant grant, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(grant);
		cancellationToken.ThrowIfCancellationRequested();

		lock (_sync)
		{
			if (_entries.TryGetValue(grant.Key, out Entry? entry) && entry.Holders.Find(candidate => candidate.Fence == grant.FenceToken) is { } holder)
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

	private void DropIfEmpty(string key, Entry entry)
	{
		if (entry.Holders.Count == 0)
		{
			_ = _entries.Remove(key);
		}
	}

	private sealed class Holder(long fence, int slots, TimeSpan ttl, long expiresAt)
	{
		public long Fence { get; } = fence;

		public int Slots { get; } = slots;

		public TimeSpan Ttl { get; } = ttl;

		public long ExpiresAt { get; set; } = expiresAt;
	}

	private sealed class Entry
	{
		public int Capacity { get; set; }

		public List<Holder> Holders { get; } = [];
	}
}
