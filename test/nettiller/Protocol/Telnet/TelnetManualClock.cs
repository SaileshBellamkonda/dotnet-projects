// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// A clock that moves only when a test says so, with one-shot timers: it lets a test pass the seconds of a safety limit without waiting for them.
/// </summary>
/// <remarks>The timers fire on the thread that advances the clock. A period is ignored: every timer of the transport under test is a one-shot.</remarks>
internal sealed class TelnetManualClock : TimeProvider
{
	private readonly Lock _gate = new();

	private readonly List<ManualTimer> _timers = [];

	private long _ticks;

	private int _timersCreated;

	/// <summary>Gets the number of timers that are armed.</summary>
	/// <value>The number of timers that wait for the clock to reach their due time.</value>
	internal int TimerCount
	{
		get
		{
			lock (_gate)
			{
				return _timers.Count;
			}
		}
	}

	/// <summary>Gets the number of timers that were created, whether they are armed, fired or disposed.</summary>
	/// <value>A count that only grows: it tells a test that a waiter armed a timer, which <see cref="TimerCount"/> cannot when another timer is disposed at the same time.</value>
	internal int TimersCreated
	{
		get
		{
			lock (_gate)
			{
				return _timersCreated;
			}
		}
	}

	/// <inheritdoc/>
	public override long TimestampFrequency => TimeSpan.TicksPerSecond;

	/// <inheritdoc/>
	public override long GetTimestamp()
	{
		lock (_gate)
		{
			return _ticks;
		}
	}

	/// <inheritdoc/>
	public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
	{
		ArgumentNullException.ThrowIfNull(callback);

		ManualTimer timer = new(this, callback, state);
		lock (_gate)
		{
			_timersCreated++;
		}

		_ = timer.Change(dueTime, period);
		return timer;
	}

	/// <summary>Moves the clock forward and fires every timer that becomes due.</summary>
	/// <param name="by">The amount to advance.</param>
	internal void Advance(TimeSpan by)
	{
		long target;
		lock (_gate)
		{
			target = _ticks + by.Ticks;
		}

		while (true)
		{
			ManualTimer? due;
			lock (_gate)
			{
				due = _timers.Where(timer => timer.DueTicks <= target).MinBy(static timer => timer.DueTicks);
				if (due is null)
				{
					_ticks = target;
					return;
				}

				_ticks = Math.Max(_ticks, due.DueTicks);
				due.Disarm();
			}

			due.Fire();
		}
	}

	/// <summary>Advances the clock step by step, yielding between steps, until a task that waits on a timer of this clock has completed.</summary>
	/// <param name="task">The task.</param>
	/// <param name="step">The amount to advance per step.</param>
	/// <param name="maxSteps">The most steps to take, so that a regression fails the test instead of hanging it.</param>
	/// <returns>A task that completes when <paramref name="task"/> has completed or the steps are used up.</returns>
	internal async Task AdvanceUntilCompletedAsync(Task task, TimeSpan step, int maxSteps = 1000)
	{
		ArgumentNullException.ThrowIfNull(task);

		for (int i = 0; i < maxSteps && !task.IsCompleted; i++)
		{
			Advance(step);
			await Task.Yield();
		}
	}

	private sealed class ManualTimer(TelnetManualClock clock, TimerCallback callback, object? state) : ITimer
	{
		internal long DueTicks { get; private set; } = long.MaxValue;

		public bool Change(TimeSpan dueTime, TimeSpan period)
		{
			lock (clock._gate)
			{
				_ = clock._timers.Remove(this);
				if (dueTime < TimeSpan.Zero)
				{
					DueTicks = long.MaxValue;
					return true;
				}

				DueTicks = clock._ticks + dueTime.Ticks;
				clock._timers.Add(this);
			}

			return true;
		}

		public void Dispose()
		{
			lock (clock._gate)
			{
				_ = clock._timers.Remove(this);
				DueTicks = long.MaxValue;
			}
		}

		public ValueTask DisposeAsync()
		{
			Dispose();
			return ValueTask.CompletedTask;
		}

		// Called with the lock of the clock held.
		internal void Disarm()
		{
			_ = clock._timers.Remove(this);
			DueTicks = long.MaxValue;
		}

		internal void Fire() => callback(state);
	}
}
