// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>A clock that moves only when the test moves it, and fires the timers that become due.</summary>
internal sealed class ManualTimeProvider : TimeProvider
{
	private readonly Lock _gate = new();
	private readonly List<ManualTimer> _timers = [];
	private long _now;

	public override long TimestampFrequency => TimeSpan.TicksPerSecond;

	public override long GetTimestamp()
	{
		lock (_gate)
		{
			return _now;
		}
	}

	public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddTicks(GetTimestamp());

	public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
	{
		ManualTimer timer = new(this, callback, state);

		lock (_gate)
		{
			_timers.Add(timer);
		}

		timer.Change(dueTime, period);

		return timer;
	}

	public void Advance(TimeSpan time)
	{
		long end = GetTimestamp() + time.Ticks;

		while (true)
		{
			ManualTimer? next;

			lock (_gate)
			{
				next = _timers.Where(timer => timer.Due <= end).MinBy(static timer => timer.Due);
				_now = Math.Max(_now, next?.Due ?? end);
				next?.Fired();
			}

			if (next is null)
			{
				return;
			}

			next.Invoke();
		}
	}

	private sealed class ManualTimer(ManualTimeProvider clock, TimerCallback callback, object? state) : ITimer
	{
		private long _period;

		public long Due { get; private set; } = long.MaxValue;

		public bool Change(TimeSpan dueTime, TimeSpan period)
		{
			lock (clock._gate)
			{
				Due = dueTime == Timeout.InfiniteTimeSpan ? long.MaxValue : clock._now + dueTime.Ticks;
				_period = period == Timeout.InfiniteTimeSpan ? 0 : period.Ticks;
			}

			return true;
		}

		public void Fired() => Due = _period > 0 ? Due + _period : long.MaxValue;

		public void Invoke() => callback(state);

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
