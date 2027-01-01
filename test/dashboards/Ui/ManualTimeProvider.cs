// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

namespace GoldBull.Dashboards.Ui.Tests;

/// <summary>A clock that moves only when a test moves it, and fires the timers that fall due.</summary>
internal sealed class ManualTimeProvider : TimeProvider
{
	private readonly Lock _gate = new();
	private readonly List<ManualTimer> _timers = [];
	private readonly Channel<TimeSpan> _created = Channel.CreateUnbounded<TimeSpan>();
	private DateTimeOffset _now = Fixtures.Now;

	// Says when the next wait has been registered, so that a test does not move the clock before it.
	public async Task NextTimerAsync()
	{
		using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
		await _created.Reader.ReadAsync(timeout.Token).ConfigureAwait(true);
	}

	public override DateTimeOffset GetUtcNow()
	{
		lock (_gate)
		{
			return _now;
		}
	}

	public override long GetTimestamp() => GetUtcNow().UtcTicks;

	public override long TimestampFrequency => TimeSpan.TicksPerSecond;

	public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
	{
		lock (_gate)
		{
			ManualTimer timer = new(this, callback, state) { Due = _now + dueTime };
			_timers.Add(timer);
			_created.Writer.TryWrite(dueTime);

			return timer;
		}
	}

	// Run on a thread pool thread, so that what waits for a timer continues before this returns.
	public Task AdvanceAsync(TimeSpan by) => Task.Run(() =>
	{
		List<ManualTimer> due;

		lock (_gate)
		{
			_now += by;
			due = [.. _timers.Where(timer => timer.Due <= _now)];
			_timers.RemoveAll(due.Contains);
		}

		due.ForEach(static timer => timer.Fire());
	});

	private sealed class ManualTimer(ManualTimeProvider owner, TimerCallback callback, object? state) : ITimer
	{
		public DateTimeOffset Due { get; set; }

		public void Fire() => callback(state);

		public bool Change(TimeSpan dueTime, TimeSpan period) => false;

		public void Dispose()
		{
			lock (owner._gate)
			{
				owner._timers.Remove(this);
			}
		}

		public ValueTask DisposeAsync()
		{
			Dispose();

			return ValueTask.CompletedTask;
		}
	}
}
