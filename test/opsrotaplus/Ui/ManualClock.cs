// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Ui;

/// <summary>A clock in UTC whose timers fire only when the test says so.</summary>
internal sealed class ManualClock(DateTimeOffset now) : TimeProvider
{
	private readonly Lock _gate = new();
	private readonly List<ManualTimer> _timers = [];

	public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

	/// <summary>Gets how often each running timer asks to fire.</summary>
	public IReadOnlyList<TimeSpan> Timers
	{
		get
		{
			lock (_gate)
			{
				return [.. _timers.Select(static timer => timer.Period)];
			}
		}
	}

	public override DateTimeOffset GetUtcNow() => now;

	public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
	{
		ManualTimer timer = new(this, callback, state, period);

		lock (_gate)
		{
			_timers.Add(timer);
		}

		return timer;
	}

	/// <summary>Fires every running timer once.</summary>
	public void Tick()
	{
		ManualTimer[] timers;

		lock (_gate)
		{
			timers = [.. _timers];
		}

		foreach (ManualTimer timer in timers)
		{
			timer.Fire();
		}
	}

	private sealed class ManualTimer(ManualClock clock, TimerCallback callback, object? state, TimeSpan period) : ITimer
	{
		public TimeSpan Period => period;

		public void Fire() => callback(state);

		public bool Change(TimeSpan dueTime, TimeSpan newPeriod) => true;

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
