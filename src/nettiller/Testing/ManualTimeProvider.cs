// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// A hand-written <see cref="TimeProvider"/> whose clock only moves when a test (or a scripted or fake device) advances it.
/// </summary>
/// <remarks>
/// <para>
/// Timestamps and UTC time advance together, so <see cref="TimeProvider.GetElapsedTime(long)"/> and
/// <see cref="TimeProvider.GetUtcNow"/> always agree. Timers created through <see cref="CreateTimer"/> fire, in due
/// order, while the clock is advanced: <see cref="Advance"/> moves the clock from one due timer to the next, so a callback sees the clock at the time its timer was due, and a
/// timer that a callback creates or re-arms (a periodic timer) can fire again within the same advance. Timers that are due at the same time fire in the order they became armed: a timer
/// counts from the moment it got a due time (when it was created with one, or when <see cref="ITimer.Change"/> switched it on after it had none or had fired for the last time);
/// changing the due time of a timer that stays armed does not change its place.
/// </para>
/// <para>
/// <see cref="LiveTimerCount"/> is the number of timers that were created and not disposed (a timer that has fired but was not disposed still counts), so a test can prove that the code
/// under test released the timers it created. Like <see cref="TimeProvider.CreateTimer"/>, <see cref="CreateTimer"/> and <see cref="ITimer.Change"/> refuse a negative due time or
/// period other than <see cref="Timeout.InfiniteTimeSpan"/>. It is the one fake clock of the test-support package: the fake device of the package, and the scripted devices of a package's own tests, advance it when they wait, so a test
/// controls every timeout of a session without sleeping, and a consumer of the package can drive its own sessions and timers with it. Its semantics are pinned by <c>ManualTimeProviderTests</c> and <c>ManualTimeProviderTimerTests</c>.
/// </para>
/// <para>
/// The provider is thread-safe: a scripted or fake device advances it from the session's read path while tests create and dispose timers on other threads. One lock guards the
/// clock, the timer list and the schedule of every timer, so a timer is registered and given its due time in one step (an advance can neither skip it nor fire it twice) and the
/// clock never runs backwards. A timer's callback always runs outside the lock, on the thread that advanced the clock, and may call back into the provider (a nested
/// <see cref="Advance"/> from inside a callback, for example through an inline continuation, moves the clock from the time the timer fired). Like a real timer, a callback that
/// was already claimed by an advance can still run once after <see cref="IDisposable.Dispose"/> returned.
/// </para>
/// </remarks>
/// <param name="start">The initial UTC time, or <see langword="null"/> for 2026-01-01T00:00:00Z.</param>
public sealed class ManualTimeProvider(DateTimeOffset? start = null) : TimeProvider
{
	private static readonly TimeSpan _completionGrace = TimeSpan.FromSeconds(5);

	private readonly DateTimeOffset _start = start ?? new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

	private readonly Lock _gate = new();

	// The timers that are armed (have a due time). A timer that fired for the last time, was switched off or was disposed is not in the list, so scans stay short however many
	// timers a test creates.
	private readonly List<ManualTimer> _timers = [];

	private long _elapsedTicks;

	// Created and not yet disposed: a timer that has fired but was not disposed still counts.
	private int _liveTimers;

	/// <summary>Gets the number of timers that were created and not disposed.</summary>
	public int LiveTimerCount
	{
		get
		{
			lock (_gate)
			{
				return _liveTimers;
			}
		}
	}

	/// <summary>Gets the time advanced since construction.</summary>
	public TimeSpan Elapsed => TimeSpan.FromTicks(ReadElapsedTicks());

	/// <inheritdoc/>
	public override long TimestampFrequency => TimeSpan.TicksPerSecond;

	/// <inheritdoc/>
	public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

	/// <inheritdoc/>
	public override long GetTimestamp() => ReadElapsedTicks();

	/// <inheritdoc/>
	public override DateTimeOffset GetUtcNow() => _start + Elapsed;

	/// <summary>Moves the clock forward and fires every timer that becomes due.</summary>
	/// <param name="by">The amount to advance; must not be negative.</param>
	/// <remarks>The target is the time of the clock when the call starts plus <paramref name="by"/>. Advances that run at the same time on several threads each move the clock to their own target; they do not add up, and the clock never moves back.</remarks>
	public void Advance(TimeSpan by)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(by, TimeSpan.Zero);

		long target;
		lock (_gate)
		{
			target = _elapsedTicks + by.Ticks;
		}

		while (TryClaimDueTimer(target, out TimerCallback? callback, out object? state))
		{
			callback(state);
		}
	}

	/// <summary>
	/// Advances the clock step by step, yielding between steps, until a task that is waiting on a timer completes. Use it when a timer is
	/// created by code that runs on another thread, so a single <see cref="Advance"/> could run before the timer exists.
	/// </summary>
	/// <param name="task">The task that completes when its timer fires.</param>
	/// <param name="step">The amount to advance per step; at least as long as the timer's due time.</param>
	/// <param name="maxSteps">The most steps to take before giving up, so a regression fails the test instead of hanging it.</param>
	/// <returns>A task that completes when <paramref name="task"/> has completed. It does not observe a failure or a cancellation of <paramref name="task"/>; await the task for that.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="task"/> is <see langword="null"/>.</exception>
	/// <exception cref="TimeoutException"><paramref name="task"/> is still not complete after <paramref name="maxSteps"/> steps.</exception>
	/// <remarks>When the steps are used up, the method gives the task five seconds of real time to finish what the steps released on other threads, without moving the clock, before it throws. A task that needs more fake time still fails.</remarks>
	public async Task AdvanceUntilCompletedAsync(Task task, TimeSpan step, int maxSteps = 100_000)
	{
		ArgumentNullException.ThrowIfNull(task);

		TimeSpan start = Elapsed;
		for (int i = 0; i < maxSteps && !task.IsCompleted; i++)
		{
			Advance(step);
			await Task.Yield();
		}

		if (!task.IsCompleted)
		{
			TimeSpan advanced = Elapsed - start;

			// The clock stays where it is. Nothing is thrown here, so a failure of the task stays with the task.
			await task.WaitAsync(_completionGrace, TimeProvider.System).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			if (!task.IsCompleted)
			{
				throw new TimeoutException(string.Create(CultureInfo.InvariantCulture, $"The task did not complete within {maxSteps} steps, in which the clock was advanced by {advanced}."));
			}
		}
	}

	/// <inheritdoc/>
	public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
	{
		ArgumentNullException.ThrowIfNull(callback);
		ValidateSchedule(dueTime, period);

		ManualTimer timer = new(this, callback, state);
		lock (_gate)
		{
			// One step: the due time is computed from the clock and the timer is listed under the same lock an advance takes, so no advance can slip in between and miss it.
			_liveTimers++;
			timer.ScheduleLocked(dueTime, period);
		}

		return timer;
	}

	// The checks of the real timer: the only negative value it accepts is "never".
	private static void ValidateSchedule(TimeSpan dueTime, TimeSpan period)
	{
		if (dueTime < TimeSpan.Zero && dueTime != Timeout.InfiniteTimeSpan)
		{
			throw new ArgumentOutOfRangeException(nameof(dueTime), dueTime, "The due time must not be negative, other than Timeout.InfiniteTimeSpan.");
		}

		if (period < TimeSpan.Zero && period != Timeout.InfiniteTimeSpan)
		{
			throw new ArgumentOutOfRangeException(nameof(period), period, "The period must not be negative, other than Timeout.InfiniteTimeSpan.");
		}
	}

	private long ReadElapsedTicks()
	{
		lock (_gate)
		{
			return _elapsedTicks;
		}
	}

	/// <summary>
	/// Claims the earliest timer that is due by <paramref name="target"/>: moves the clock to its due time, reschedules it, and hands its callback out to be run outside the lock. When
	/// none is left, the clock moves to <paramref name="target"/> in the same critical section as the last look at the timer list, so a timer created afterwards is measured from the
	/// new time and one created before was seen.
	/// </summary>
	private bool TryClaimDueTimer(long target, [NotNullWhen(true)] out TimerCallback? callback, out object? state)
	{
		lock (_gate)
		{
			ManualTimer? next = null;
			foreach (ManualTimer timer in _timers)
			{
				if (timer.DueTicks is { } due && due <= target && (next is null || due < next.DueTicks))
				{
					next = timer;
				}
			}

			if (next is null)
			{
				_elapsedTicks = Math.Max(_elapsedTicks, target);
				callback = null;
				state = null;
				return false;
			}

			_elapsedTicks = Math.Max(_elapsedTicks, next.DueTicks!.Value);
			(callback, state) = next.ClaimLocked();
			return true;
		}
	}

	private sealed class ManualTimer(ManualTimeProvider owner, TimerCallback callback, object? state) : ITimer
	{
		// Everything below is guarded by owner._gate.
		private long _periodTicks;

		private bool _disposed;

		private bool _listed;

		public long? DueTicks { get; private set; }

		public bool Change(TimeSpan dueTime, TimeSpan period)
		{
			ValidateSchedule(dueTime, period);
			lock (owner._gate)
			{
				if (_disposed)
				{
					return false;
				}

				ScheduleLocked(dueTime, period);
				return true;
			}
		}

		public void ScheduleLocked(TimeSpan dueTime, TimeSpan period)
		{
			DueTicks = dueTime == Timeout.InfiniteTimeSpan ? null : owner._elapsedTicks + dueTime.Ticks;
			_periodTicks = period == Timeout.InfiniteTimeSpan ? 0 : period.Ticks;
			SyncListingLocked();
		}

		public (TimerCallback Callback, object? State) ClaimLocked()
		{
			DueTicks = _periodTicks > 0 ? DueTicks + _periodTicks : null;
			SyncListingLocked();
			return (callback, state);
		}

		public void Dispose()
		{
			lock (owner._gate)
			{
				if (_disposed)
				{
					return;
				}

				_disposed = true;
				DueTicks = null;
				owner._liveTimers--;
				SyncListingLocked();
			}
		}

		public ValueTask DisposeAsync()
		{
			Dispose();
			return ValueTask.CompletedTask;
		}

		private void SyncListingLocked()
		{
			if (DueTicks is not null && !_listed)
			{
				owner._timers.Add(this);
				_listed = true;
			}
			else if (DueTicks is null && _listed)
			{
				_ = owner._timers.Remove(this);
				_listed = false;
			}
		}
	}
}
