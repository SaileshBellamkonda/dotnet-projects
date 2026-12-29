// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.Workflow.Triggers;

/// <summary>A clock that jumps over every wait, so that minutes pass at once, and records what was waited.</summary>
internal sealed class SkippingTimeProvider : TimeProvider
{
	private readonly ConcurrentQueue<TimeSpan> _waits = new();
	private long _ticks;

	/// <summary>Gets the waits asked for so far, in order.</summary>
	public IReadOnlyCollection<TimeSpan> Waits => _waits;

	/// <inheritdoc/>
	public override long TimestampFrequency => TimeSpan.TicksPerSecond;

	/// <inheritdoc/>
	public override long GetTimestamp() => Interlocked.Read(ref _ticks);

	/// <inheritdoc/>
	public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
	{
		_waits.Enqueue(dueTime);
		Interlocked.Add(ref _ticks, dueTime.Ticks);

		// Not inside this call: the waiter is not ready for its callback before it has the timer.
		ThreadPool.QueueUserWorkItem(_ => callback(state));
		return new SpentTimer();
	}

	private sealed class SpentTimer : ITimer
	{
		public bool Change(TimeSpan dueTime, TimeSpan period) => false;

		public void Dispose()
		{
		}

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}
