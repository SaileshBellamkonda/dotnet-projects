// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Health;

/// <summary>
/// The counters behind the health checks of the device slots, fed by <see cref="ObservedDeviceLeaseCoordinator"/> at the one place every lease passes.
/// </summary>
/// <remarks>
/// <para>
/// The table of held slots lists the devices that have a slot held, with the slots held and the capacity the first holder saw, so it is as large as the number of devices in use and no larger: an entry goes when its last slot is
/// released. The device key is the identity of a device (a host and port, or the key of the caller), so it stays inside this class; <see cref="Read"/> returns counts only. The other values are interlocked totals and
/// two <see cref="RollingEventCounter"/>s, which keep the events of the last hour in a fixed amount of memory.
/// </para>
/// <para>
/// Progress is the time of the last grant or release, or of the moment a caller began to wait when nobody waited before. A caller that waits while slots are granted and released all the time is waiting its turn;
/// a caller that waits while nothing moves is the sign of a gate that is stuck.
/// </para>
/// </remarks>
/// <param name="timeProvider">The clock of the windows and of the progress.</param>
internal sealed class NetTillerLeaseCounters(TimeProvider timeProvider)
{
	private readonly Lock _gate = new();

	private readonly Dictionary<string, Held> _held = new(StringComparer.OrdinalIgnoreCase);

	private readonly RollingEventCounter _busyWindow = new(timeProvider);

	private readonly RollingEventCounter _lostWindow = new(timeProvider);

	private long _waiters;

	private long _granted;

	private long _busy;

	private long _lost;

	private long _progress = timeProvider.GetTimestamp();

	/// <summary>Notes that an acquisition did not complete at once and now waits.</summary>
	internal void WaitStarted()
	{
		if (Interlocked.Increment(ref _waiters) == 1)
		{
			NoteProgress();
		}
	}

	/// <summary>Notes that a waiting acquisition ended, whether it was granted, rejected or cancelled.</summary>
	internal void WaitEnded() => _ = Interlocked.Decrement(ref _waiters);

	/// <summary>Notes a granted lease.</summary>
	/// <param name="key">The identity of the device.</param>
	/// <param name="capacity">The capacity of the device the request named.</param>
	/// <param name="slots">The slots the lease holds.</param>
	internal void Granted(string key, int capacity, int slots)
	{
		lock (_gate)
		{
			if (!_held.TryGetValue(key, out Held? held))
			{
				held = new Held(capacity);
				_held.Add(key, held);
			}

			held.Slots += slots;
		}

		_ = Interlocked.Increment(ref _granted);
		NoteProgress();
	}

	/// <summary>Notes a released lease.</summary>
	/// <param name="key">The identity of the device.</param>
	/// <param name="slots">The slots the lease held.</param>
	internal void Released(string key, int slots)
	{
		lock (_gate)
		{
			if (_held.TryGetValue(key, out Held? held))
			{
				held.Slots -= slots;
				if (held.Slots <= 0)
				{
					_ = _held.Remove(key);
				}
			}
		}

		NoteProgress();
	}

	/// <summary>Notes an acquisition that failed because the slots did not become free in time.</summary>
	internal void Busy()
	{
		_ = Interlocked.Increment(ref _busy);
		_busyWindow.Add();
	}

	/// <summary>Notes a lease that the coordinator reported lost while a caller held it.</summary>
	internal void Lost()
	{
		_ = Interlocked.Increment(ref _lost);
		_lostWindow.Add();
	}

	/// <summary>Reads the counts.</summary>
	/// <param name="window">How far back the two window counts look.</param>
	/// <returns>The counts at this moment; each is read on its own, so one can be an operation ahead of another.</returns>
	internal NetTillerLeaseCounts Read(TimeSpan window)
	{
		int devices;
		int atCapacity = 0;
		long slots = 0;
		long capacity = 0;
		lock (_gate)
		{
			devices = _held.Count;
			foreach (Held held in _held.Values)
			{
				slots += held.Slots;
				capacity += held.Capacity;
				if (held.Slots >= held.Capacity)
				{
					atCapacity++;
				}
			}
		}

		return new NetTillerLeaseCounts(
			devices,
			atCapacity,
			slots,
			capacity,
			Interlocked.Read(ref _waiters),
			Interlocked.Read(ref _granted),
			Interlocked.Read(ref _busy),
			Interlocked.Read(ref _lost),
			_busyWindow.Sum(window),
			_lostWindow.Sum(window),
			timeProvider.GetElapsedTime(Interlocked.Read(ref _progress)));
	}

	private void NoteProgress() => _ = Interlocked.Exchange(ref _progress, timeProvider.GetTimestamp());

	private sealed class Held(int capacity)
	{
		public int Capacity { get; } = capacity;

		public int Slots { get; set; }
	}
}
