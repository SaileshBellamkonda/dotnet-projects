// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Health;

/// <summary>
/// Counts events in buckets of ten seconds, so that a health check can ask how many happened within a recent window without keeping the events and without a state of its own.
/// </summary>
/// <remarks>
/// <para>
/// A total that only goes up cannot say whether a problem is happening now: one abandoned close an hour after the start would keep a threshold on the total crossed for as long as the process lives. This counter
/// records each event in the bucket of the moment it happens (on the <see cref="TimeProvider"/> given), and <see cref="Sum"/> adds the buckets of a window. Because the buckets belong to the counter, not to the reader,
/// two probes that read at different intervals see the same number.
/// </para>
/// <para>
/// The memory is fixed: <see cref="BUCKET_COUNT"/> buckets, which is <see cref="MaxWindow"/> of history. A bucket is reused once its slot of time has passed, so nothing grows however many events arrive. A window is
/// rounded up to whole buckets and includes the bucket that is running now, so a window of five minutes covers between 290 and 300 seconds.
/// </para>
/// </remarks>
/// <param name="timeProvider">The clock that decides which bucket an event belongs to.</param>
internal sealed class RollingEventCounter(TimeProvider timeProvider)
{
	/// <summary>The number of buckets.</summary>
	internal const int BUCKET_COUNT = 360;

	/// <summary>The time one bucket covers.</summary>
	internal static readonly TimeSpan BucketSpan = TimeSpan.FromSeconds(10);

	/// <summary>The longest window <see cref="Sum"/> can answer; a longer window is answered as this one.</summary>
	internal static readonly TimeSpan MaxWindow = TimeSpan.FromTicks(BucketSpan.Ticks * BUCKET_COUNT);

	private readonly Lock _gate = new();

	private readonly long[] _slots = new long[BUCKET_COUNT];

	private readonly long[] _counts = new long[BUCKET_COUNT];

	private readonly long _origin = timeProvider.GetTimestamp();

	/// <summary>Records events now.</summary>
	/// <param name="amount">How many events; one by default.</param>
	internal void Add(long amount = 1)
	{
		long slot = CurrentSlot();
		int index = (int)(slot % BUCKET_COUNT);
		lock (_gate)
		{
			if (_slots[index] != slot)
			{
				_slots[index] = slot;
				_counts[index] = 0;
			}

			_counts[index] += amount;
		}
	}

	/// <summary>Adds the events of a recent window.</summary>
	/// <param name="window">How far back to look; rounded up to whole buckets, at least one bucket and at most <see cref="MaxWindow"/>.</param>
	/// <returns>The number of events recorded within the window, including the bucket that is running now.</returns>
	internal long Sum(TimeSpan window)
	{
		long ticks = Math.Min(window.Ticks, MaxWindow.Ticks);
		long buckets = Math.Max(1, (ticks + BucketSpan.Ticks - 1) / BucketSpan.Ticks);
		long current = CurrentSlot();
		long total = 0;
		lock (_gate)
		{
			for (long back = 0; back < buckets && current - back >= 0; back++)
			{
				long slot = current - back;
				int index = (int)(slot % BUCKET_COUNT);
				if (_slots[index] == slot)
				{
					total += _counts[index];
				}
			}
		}

		return total;
	}

	private long CurrentSlot() => timeProvider.GetElapsedTime(_origin).Ticks / BucketSpan.Ticks;
}
