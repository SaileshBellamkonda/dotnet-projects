// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Live;

/// <summary>
/// A clock that moves only when a test says so, and fires the timers that fall due on the way, on the thread that moves it.
/// </summary>
/// <param name="start">The instant the clock shows at first.</param>
internal sealed class ManualClock(DateTimeOffset start) : TimeProvider
{
	private readonly Lock _gate = new();
	private readonly List<ManualTimer> _pending = [];
	private DateTimeOffset _now = start;

	/// <summary>Gets when each timer that is waiting is due, which tells a test that the code under test has armed one.</summary>
	public IReadOnlyList<DateTimeOffset> DueTimes
	{
		get
		{
			lock (_gate)
			{
				return [.. _pending.Select(static timer => timer.Due)];
			}
		}
	}

	/// <summary>Gets how many timers are waiting to fire.</summary>
	public int PendingTimers
	{
		get
		{
			lock (_gate)
			{
				return _pending.Count;
			}
		}
	}

	/// <inheritdoc/>
	public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

	/// <inheritdoc/>
	public override DateTimeOffset GetUtcNow()
	{
		lock (_gate)
		{
			return _now;
		}
	}

	/// <inheritdoc/>
	public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
	{
		ArgumentNullException.ThrowIfNull(callback);

		ManualTimer timer = new(this, callback, state);
		timer.Change(dueTime, period);
		return timer;
	}

	/// <summary>Moves the clock forward, firing every timer that falls due, in order.</summary>
	/// <param name="by">How far to move.</param>
	public void Advance(TimeSpan by)
	{
		DateTimeOffset target = GetUtcNow() + by;

		while (true)
		{
			ManualTimer? next;

			lock (_gate)
			{
				next = _pending.Where(timer => timer.Due <= target).OrderBy(timer => timer.Due).FirstOrDefault();

				if (next is null)
				{
					_now = target;
					return;
				}

				_now = next.Due;
				next.MoveOn();
			}

			next.Fire();
		}
	}

	private sealed class ManualTimer(ManualClock clock, TimerCallback callback, object? state) : ITimer
	{
		private TimeSpan _period;

		public DateTimeOffset Due { get; private set; }

		public bool Change(TimeSpan dueTime, TimeSpan period)
		{
			lock (clock._gate)
			{
				clock._pending.Remove(this);
				_period = period;

				if (dueTime != Timeout.InfiniteTimeSpan)
				{
					Due = clock._now + dueTime;
					clock._pending.Add(this);
				}
			}

			return true;
		}

		// Called under the lock of the clock, just before the timer fires.
		public void MoveOn()
		{
			if (_period > TimeSpan.Zero)
			{
				Due += _period;
			}
			else
			{
				clock._pending.Remove(this);
			}
		}

		public void Fire() => callback(state);

		public void Dispose()
		{
			lock (clock._gate)
			{
				clock._pending.Remove(this);
			}
		}

		public ValueTask DisposeAsync()
		{
			Dispose();
			return ValueTask.CompletedTask;
		}
	}
}
