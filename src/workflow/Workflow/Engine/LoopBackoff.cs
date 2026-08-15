// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Tracks one dispatch loop's own exponential backoff delay, independent of every other loop the same
/// <see cref="WorkItemPump{T}"/> runs.
/// </summary>
/// <remarks>
/// Deliberately not shared pump-wide: a single shared delay every loop read from meant a failure surfaced by one
/// <see cref="WorkItemPump{T}.DispatcherCount"/> loop — or by a processing task it spawned — widened the delay
/// every other, otherwise-healthy loop also slept for. One instance per loop, created once at the top of its
/// dispatch loop and threaded into every processing task that loop spawns, confines a failure's effect to the
/// loop that produced it.
/// <para>
/// Internal rather than a nested private type so its exponential-growth, cap, and reset behavior can be proven
/// directly — without racing a real <see cref="Task.Delay(TimeSpan, TimeProvider, CancellationToken)"/> timer, the
/// way the pump's own tests deliberately avoid doing (see <c>WorkItemPumpTests</c>' class remarks).
/// </para>
/// </remarks>
/// <param name="maxDelay">The delay this backoff never grows past.</param>
internal sealed class LoopBackoff(TimeSpan maxDelay)
{
	private readonly Lock _lock = new();
	private TimeSpan _current = TimeSpan.Zero;

	/// <summary>Gets the delay a dispatch loop should currently wait before its next fetch.</summary>
	public TimeSpan CurrentDelay
	{
		get
		{
			lock (_lock)
			{
				return _current;
			}
		}
	}

	/// <summary>Records a failure and returns the delay to apply next.</summary>
	/// <param name="requestedSeconds">The caller-computed delay for this specific failure, or zero/negative if this failure should not back off at all.</param>
	/// <returns>The delay a dispatch loop should now wait before its next fetch.</returns>
	/// <remarks>
	/// A positive request doubles the running delay — floored at <paramref name="requestedSeconds"/> the first
	/// time, capped at the constructor's <c>maxDelay</c> forever after — so repeated failures back off further apart
	/// rather than retrying at the same fixed interval forever. Zero or negative resets the delay exactly like
	/// <see cref="RecordSuccess"/>: two of the callers this exists for (a lost lease, a configuration error) return
	/// zero because waiting can never fix either, which makes them successes from a backoff standpoint even though
	/// the call that reported them failed.
	/// </remarks>
	public TimeSpan RecordFailure(int requestedSeconds)
	{
		if (requestedSeconds <= 0)
		{
			RecordSuccess();
			return TimeSpan.Zero;
		}

		lock (_lock)
		{
			TimeSpan requested = TimeSpan.FromSeconds(requestedSeconds);
			_current = _current <= TimeSpan.Zero ? requested : _current + _current;
			if (_current > maxDelay)
			{
				_current = maxDelay;
			}

			return _current;
		}
	}

	/// <summary>Resets the delay to zero.</summary>
	public void RecordSuccess()
	{
		lock (_lock)
		{
			_current = TimeSpan.Zero;
		}
	}
}
