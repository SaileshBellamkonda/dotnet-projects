// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections;

/// <summary>
/// A clock that nobody waits on: a timer of up to <see cref="Skips"/> fires at once and moves the clock on, which covers the waits between attempts and
/// the short limits a test sets. A longer timer, such as a default limit, never fires.
/// </summary>
internal sealed class SkippingTimeProvider : TimeProvider
{
	public static readonly TimeSpan Skips = TimeSpan.FromSeconds(10);

	private readonly Lock _gate = new();
	private readonly List<TimeSpan> _waits = [];
	private DateTimeOffset _now = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

	/// <summary>Gets or sets a value indicating whether the timers set from now on stay unfired, so that what waits on them can be cancelled.</summary>
	public bool Paused { get; set; }

	/// <summary>Gets the lengths of the timers that fired, in the order they were set.</summary>
	public IReadOnlyList<TimeSpan> Waits
	{
		get
		{
			lock (_gate)
			{
				return [.. _waits];
			}
		}
	}

	public override long TimestampFrequency => TimeSpan.TicksPerSecond;

	public override DateTimeOffset GetUtcNow()
	{
		lock (_gate)
		{
			return _now;
		}
	}

	public override long GetTimestamp() => GetUtcNow().UtcTicks;

	public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
	{
		SkippingTimer timer = new(this, callback, state);
		_ = timer.Change(dueTime, period);
		return timer;
	}

	private sealed class SkippingTimer(SkippingTimeProvider clock, TimerCallback callback, object? state) : ITimer
	{
		private volatile bool _disposed;

		public bool Change(TimeSpan dueTime, TimeSpan period)
		{
			if (!clock.Paused && dueTime >= TimeSpan.Zero && dueTime <= Skips)
			{
				lock (clock._gate)
				{
					clock._waits.Add(dueTime);
					clock._now += dueTime;
				}

				_ = ThreadPool.QueueUserWorkItem(_ =>
				{
					if (!_disposed)
					{
						callback(state);
					}
				});
			}

			return true;
		}

		public void Dispose() => _disposed = true;

		public ValueTask DisposeAsync()
		{
			Dispose();
			return ValueTask.CompletedTask;
		}
	}
}
