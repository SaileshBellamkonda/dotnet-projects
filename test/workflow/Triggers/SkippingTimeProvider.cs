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
	private readonly ConcurrentQueue<Action> _kept = new();
	private long _ticks;

	/// <summary>Gets or sets whether a wait ends only when <see cref="Fire"/> is called.</summary>
	public bool Keeps { get; set; }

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

		if (Keeps)
		{
			_kept.Enqueue(() => callback(state));
		}
		else
		{
			// Not inside this call: the waiter is not ready for its callback before it has the timer.
			ThreadPool.QueueUserWorkItem(_ => callback(state));
		}

		return new SpentTimer();
	}

	/// <summary>Ends the waits that are kept now. A wait asked for afterwards is kept for the next call.</summary>
	public void Fire()
	{
		for (int left = _kept.Count; left > 0 && _kept.TryDequeue(out Action? end); left--)
		{
			ThreadPool.QueueUserWorkItem(_ => end());
		}
	}

	/// <summary>Completes when the given number of waits has been asked for.</summary>
	/// <param name="count">The number of waits.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task completing then.</returns>
	public async Task WaitedAsync(int count, CancellationToken cancellationToken)
	{
		while (_waits.Count < count)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(1), cancellationToken).ConfigureAwait(false);
		}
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
