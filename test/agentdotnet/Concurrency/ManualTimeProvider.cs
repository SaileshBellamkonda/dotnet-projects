// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Concurrency;

/// <summary>
/// A clock that stands still until a test moves it; its timers fire only from <see cref="Advance"/>.
/// </summary>
internal sealed class ManualTimeProvider : TimeProvider
{
	private readonly List<ManualTimer> _timers = [];
	private TimeSpan _now;

	/// <summary>
	/// Moves the clock and fires the timers that are then due.
	/// </summary>
	/// <param name="by">How far to move.</param>
	public void Advance(TimeSpan by)
	{
		_now += by;

		foreach (ManualTimer timer in _timers.ToArray())
		{
			timer.FireIfDue();
		}
	}

	/// <inheritdoc/>
	public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
	{
		ManualTimer timer = new(this, callback, state);
		_ = timer.Change(dueTime, period);
		_timers.Add(timer);

		return timer;
	}

	private sealed class ManualTimer(ManualTimeProvider clock, TimerCallback callback, object? state) : ITimer
	{
		private TimeSpan? _due;

		public bool Change(TimeSpan dueTime, TimeSpan period)
		{
			_due = dueTime == Timeout.InfiniteTimeSpan ? null : clock._now + dueTime;

			return true;
		}

		public void FireIfDue()
		{
			if (_due <= clock._now)
			{
				_due = null;
				callback(state);
			}
		}

		public void Dispose() => _due = null;

		public ValueTask DisposeAsync()
		{
			Dispose();

			return ValueTask.CompletedTask;
		}
	}
}
