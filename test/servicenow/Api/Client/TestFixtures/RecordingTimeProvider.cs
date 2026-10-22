// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Api.Client.TestFixtures;

/// <summary>
/// A <see cref="TimeProvider"/> whose timers fire immediately and remember the delay they were asked to wait.
/// </summary>
/// <remarks>
/// Lets a test assert the exact delay the retry strategy computed (for example a capped <c>Retry-After</c>) without
/// waiting for it. A timer created with an infinite due time never fires, like a real timer.
/// </remarks>
internal sealed class RecordingTimeProvider : TimeProvider
{
	private readonly Lock _gate = new();
	private readonly List<TimeSpan> _delays = [];

	/// <summary>
	/// Gets a snapshot of the due times of every timer created so far, in creation order.
	/// </summary>
	public IReadOnlyList<TimeSpan> Delays
	{
		get
		{
			lock (_gate)
			{
				return [.. _delays];
			}
		}
	}

	/// <inheritdoc/>
	public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
	{
		ArgumentNullException.ThrowIfNull(callback);

		lock (_gate)
		{
			_delays.Add(dueTime);
		}

		if (dueTime != Timeout.InfiniteTimeSpan)
		{
			callback(state);
		}

		return new FiredTimer();
	}

	/// <summary>
	/// A timer that has already fired and cannot be rescheduled.
	/// </summary>
	private sealed class FiredTimer : ITimer
	{
		/// <inheritdoc/>
		public bool Change(TimeSpan dueTime, TimeSpan period) => false;

		/// <inheritdoc/>
		public void Dispose()
		{
		}

		/// <inheritdoc/>
		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}
