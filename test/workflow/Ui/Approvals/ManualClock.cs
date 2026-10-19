// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Approvals;

/// <summary>
/// A clock that moves only when a test says so, and then fires each timer that has fallen due, once, on the thread that
/// moves it.
/// </summary>
/// <param name="start">The instant the clock shows at first.</param>
internal sealed class ManualClock(DateTimeOffset start) : TimeProvider
{
	private readonly Lock _gate = new();
	private readonly List<ManualTimer> _timers = [];
	private DateTimeOffset _now = start;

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

	/// <summary>Moves the clock forward and fires what has fallen due.</summary>
	/// <param name="by">How far to move.</param>
	public void Advance(TimeSpan by)
	{
		ManualTimer[] due;

		lock (_gate)
		{
			_now += by;
			due = [.. _timers.Where(timer => timer.Due <= _now)];
		}

		foreach (ManualTimer timer in due)
		{
			timer.Fire();
		}
	}

	private sealed class ManualTimer(ManualClock clock, TimerCallback callback, object? state) : ITimer
	{
		public DateTimeOffset Due { get; private set; }

		public bool Change(TimeSpan dueTime, TimeSpan period)
		{
			lock (clock._gate)
			{
				clock._timers.Remove(this);

				if (dueTime != Timeout.InfiniteTimeSpan)
				{
					Due = clock._now + dueTime;
					clock._timers.Add(this);
				}
			}

			return true;
		}

		public void Fire() => callback(state);

		public void Dispose()
		{
			lock (clock._gate)
			{
				clock._timers.Remove(this);
			}
		}

		public ValueTask DisposeAsync()
		{
			Dispose();
			return ValueTask.CompletedTask;
		}
	}
}
