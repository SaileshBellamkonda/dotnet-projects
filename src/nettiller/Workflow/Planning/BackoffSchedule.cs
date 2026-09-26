// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// Computes the waits between attempts of a polling loop: geometric growth up to a cap, without jitter.
/// </summary>
/// <remarks>
/// <para>
/// The delay after attempt <c>n</c> (zero-based) is the initial delay multiplied by the coefficient <c>n</c> times, capped
/// at the maximum, and rounded to whole milliseconds at every step (so a coefficient too close to 1 to change the rounded
/// value leaves the delay where it is). Only multiplication and rounding of exactly
/// representable values are used, so the schedule is identical on every machine, which matters because a durable timer
/// computed from it must match the timer recorded in the orchestration history when the orchestration is replayed.
/// </para>
/// <para>
/// There is deliberately no jitter: jitter needs randomness, which an orchestration cannot use. Fleet-level spreading is
/// done by waves instead.
/// </para>
/// </remarks>
internal sealed class BackoffSchedule
{
	private readonly long _initialMilliseconds;
	private readonly long _maxMilliseconds;
	private readonly double _coefficient;

	/// <summary>
	/// Initializes a new instance of the <see cref="BackoffSchedule"/> class.
	/// </summary>
	/// <param name="initial">The delay after the first attempt. Rounded up to at least one millisecond.</param>
	/// <param name="coefficient">The factor applied after each attempt; at least 1.</param>
	/// <param name="maxInterval">The longest delay; when smaller than <paramref name="initial"/> every delay equals it.</param>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="initial"/> or <paramref name="maxInterval"/> is not positive, or <paramref name="coefficient"/> is
	/// below 1 or not finite.
	/// </exception>
	public BackoffSchedule(TimeSpan initial, double coefficient, TimeSpan maxInterval)
	{
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(initial, TimeSpan.Zero);
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxInterval, TimeSpan.Zero);
		if (!double.IsFinite(coefficient) || coefficient < 1.0)
		{
			throw new ArgumentOutOfRangeException(nameof(coefficient), coefficient, "The coefficient must be a finite number of at least 1.");
		}

		_coefficient = coefficient;
		_maxMilliseconds = Math.Max(1, (long)Math.Ceiling(maxInterval.TotalMilliseconds));
		_initialMilliseconds = Math.Min(_maxMilliseconds, Math.Max(1, (long)Math.Ceiling(initial.TotalMilliseconds)));
	}

	/// <summary>
	/// Gets the delay after an attempt.
	/// </summary>
	/// <param name="attemptIndex">The zero-based index of the attempt that just failed.</param>
	/// <returns>The delay to wait before the next attempt.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="attemptIndex"/> is negative.</exception>
	public TimeSpan DelayForAttempt(int attemptIndex)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(attemptIndex);

		long milliseconds = _initialMilliseconds;
		for (int step = 0; step < attemptIndex && milliseconds < _maxMilliseconds; step++)
		{
			double grown = Math.Round(milliseconds * _coefficient, MidpointRounding.AwayFromZero);
			long next = grown >= _maxMilliseconds ? _maxMilliseconds : (long)grown;
			if (next == milliseconds)
			{
				// A coefficient so close to 1 that rounding stalls the growth: the delay has reached a fixed point.
				break;
			}

			milliseconds = next;
		}

		return TimeSpan.FromMilliseconds(milliseconds);
	}

	/// <summary>
	/// Gets the delay to wait after an attempt without overshooting a deadline.
	/// </summary>
	/// <param name="attemptIndex">The zero-based index of the attempt that just failed.</param>
	/// <param name="elapsed">The time spent so far, measured from the start of the loop.</param>
	/// <param name="timeout">The total time allowed.</param>
	/// <returns>
	/// The delay, shortened so that the wait ends exactly at the deadline, or <see langword="null"/> when no time is left
	/// and the loop must give up. A last attempt is expected after the final wait.
	/// </returns>
	public TimeSpan? NextDelay(int attemptIndex, TimeSpan elapsed, TimeSpan timeout)
	{
		if (elapsed >= timeout)
		{
			return null;
		}

		TimeSpan remaining = timeout - elapsed;
		TimeSpan delay = DelayForAttempt(attemptIndex);
		return delay < remaining ? delay : remaining;
	}
}
