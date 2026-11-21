// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Tests of the timer semantics of <see cref="ManualTimeProvider"/> that every test project which references the test-support package relies on: the order in which due timers fire, what a callback may do while an advance is running, the schedule checks of the real
/// timer, and <see cref="ManualTimeProvider.LiveTimerCount"/>. The thread-safety of the double is covered by <see cref="ManualTimeProviderTests"/>.
/// </summary>
/// <remarks>
/// The tests pin the behaviour of the double, which steps from timer to timer.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ManualTimeProviderTimerTests
{
	private static readonly DateTimeOffset _start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

	private readonly ManualTimeProvider _time = new();

	#region Order

	/// <summary>
	/// Verifies that the timers that are due fire earliest due time first, whatever the order they were created in, that the clock stands at the due time of the timer whose callback runs,
	/// and that a timer that is not due yet does not fire; after the advance the clock is at the requested time.
	/// </summary>
	[Fact]
	public void Advance_WithSeveralTimers_FiresTheDueOnesEarliestFirstWithTheClockAtTheirDueTime()
	{
		// Arrange
		List<string> log = [];
		using ITimer later = _time.CreateTimer(_ => log.Add("later"), null, TimeSpan.FromSeconds(30), Timeout.InfiniteTimeSpan);
		using ITimer first = _time.CreateTimer(_ => log.Add($"first@{(_time.GetUtcNow() - _start).TotalSeconds:0}"), null, TimeSpan.FromSeconds(5), Timeout.InfiniteTimeSpan);
		using ITimer second = _time.CreateTimer(_ => log.Add($"second@{(_time.GetUtcNow() - _start).TotalSeconds:0}"), null, TimeSpan.FromSeconds(2), Timeout.InfiniteTimeSpan);

		// Act
		_time.Advance(TimeSpan.FromSeconds(10));

		// Assert
		Assert.Equal(["second@2", "first@5"], log);
		Assert.Equal(_start + TimeSpan.FromSeconds(10), _time.GetUtcNow());
	}

	/// <summary>
	/// Verifies that timers that are due at the same time fire in the order they became armed, not the order they were created in: a timer that was created with no due time and armed
	/// later, and one that was switched off and then armed again, count from the moment they were armed, so they fire after the ones that were already armed.
	/// </summary>
	[Fact]
	public void Advance_WithTimersDueAtTheSameTime_FiresThemInTheOrderTheyWereArmedNotCreated()
	{
		// Arrange
		List<string> log = [];
		using ITimer first = _time.CreateTimer(_ => log.Add("first"), null, TimeSpan.FromSeconds(3), Timeout.InfiniteTimeSpan);
		using ITimer second = _time.CreateTimer(_ => log.Add("second"), null, TimeSpan.FromSeconds(3), Timeout.InfiniteTimeSpan);
		using ITimer third = _time.CreateTimer(_ => log.Add("third"), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
		_ = third.Change(TimeSpan.FromSeconds(3), Timeout.InfiniteTimeSpan); // Armed third, though created last.
		_ = first.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
		_ = first.Change(TimeSpan.FromSeconds(3), Timeout.InfiniteTimeSpan); // Switched off and armed again: armed fourth, though created first.

		// Act
		_time.Advance(TimeSpan.FromSeconds(3));

		// Assert
		Assert.Equal(["second", "third", "first"], log);
	}

	/// <summary>
	/// Verifies that a timer with a period fires again one period after it fired, and fires once for every period that an advance covers: 1 s, 3 s, 5 s, 7 s and 9 s within ten seconds.
	/// </summary>
	[Fact]
	public void Advance_WithAPeriodicTimer_FiresItOncePerPeriodThatTheAdvanceCovers()
	{
		// Arrange
		List<double> firedAt = [];
		using ITimer timer = _time.CreateTimer(_ => firedAt.Add((_time.GetUtcNow() - _start).TotalSeconds), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));

		// Act
		_time.Advance(TimeSpan.FromSeconds(1));
		int afterFirst = firedAt.Count;
		_time.Advance(TimeSpan.FromSeconds(1));
		int beforeSecond = firedAt.Count;
		_time.Advance(TimeSpan.FromSeconds(8));

		// Assert
		Assert.Equal(1, afterFirst);
		Assert.Equal(1, beforeSecond);
		Assert.Equal([1d, 3d, 5d, 7d, 9d], firedAt);
	}

	/// <summary>
	/// Verifies that the clock only moves forward: a negative advance is refused, and the clock is not changed by it.
	/// </summary>
	[Fact]
	public void Advance_WithANegativeAmount_ThrowsAndLeavesTheClockAlone()
	{
		// Act
		Exception? failure = Record.Exception(() => _time.Advance(TimeSpan.FromSeconds(-1)));

		// Assert
		Assert.IsType<ArgumentOutOfRangeException>(failure);
		Assert.Equal(_start, _time.GetUtcNow());
	}

	#endregion

	#region Callbacks

	/// <summary>
	/// The deterministic reproduction of the bug that let two advances pick the same timer: a callback that advances the clock again makes two advances overlap on one thread. The
	/// inner advance fires the timers that are due, and the outer one must not fire them a second time (a one-shot timer, and a periodic timer that the inner advance already re-armed
	/// into the future).
	/// </summary>
	[Fact]
	public void Advance_WhenACallbackAdvancesTheClockAgain_FiresEveryTimerExactlyOnce()
	{
		// Arrange
		int oneShot = 0;
		int periodic = 0;
		using ITimer first = _time.CreateTimer(_ => _time.Advance(TimeSpan.Zero), null, TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan);
		using ITimer second = _time.CreateTimer(_ => oneShot++, null, TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan);
		using ITimer third = _time.CreateTimer(_ => periodic++, null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(10));

		// Act
		_time.Advance(TimeSpan.FromSeconds(1));

		// Assert
		Assert.Equal(1, oneShot);
		Assert.Equal(1, periodic);
	}

	/// <summary>
	/// The deterministic reproduction of the bug that enumerated a list another party was changing: the callback of a timer, which runs while the advance is going through its timers,
	/// disposes its own timer and another one that is due, and creates two more. The advance must not fail, the disposed timer that was due must not fire, the new ones must wait for the
	/// advance that reaches them, and the live count must follow.
	/// </summary>
	[Fact]
	public void Advance_WhenACallbackDisposesTimersAndCreatesOthers_DoesNotFailAndCountsTheTimersRight()
	{
		// Arrange
		List<string> log = [];
		List<ITimer> created = [];
		ITimer? first = null;
		ITimer? third = null;
		first = _time.CreateTimer(
			_ =>
			{
				log.Add("first");
				first?.Dispose();
				third?.Dispose();
				created.Add(_time.CreateTimer(_ => log.Add("new-1"), null, TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan));
				created.Add(_time.CreateTimer(_ => log.Add("new-2"), null, TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan));
			},
			null,
			TimeSpan.FromSeconds(1),
			Timeout.InfiniteTimeSpan);
		using ITimer second = _time.CreateTimer(_ => log.Add("second"), null, TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan);
		third = _time.CreateTimer(_ => log.Add("third"), null, TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan);

		// Act
		Exception? failure = Record.Exception(() => _time.Advance(TimeSpan.FromSeconds(1)));
		IReadOnlyList<string> afterTheFirstAdvance = [.. log];
		int liveAfterTheFirstAdvance = _time.LiveTimerCount;
		_time.Advance(TimeSpan.FromSeconds(1));
		foreach (ITimer timer in created)
		{
			timer.Dispose();
		}

		// Assert
		Assert.Null(failure);
		Assert.Equal(["first", "second"], afterTheFirstAdvance);
		Assert.Equal(3, liveAfterTheFirstAdvance); // second and the two new ones; first and third were disposed.
		Assert.Equal(["first", "second", "new-1", "new-2"], log);
		Assert.Equal(1, _time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that a timer that an earlier callback disposed in the same advance does not fire: like a real timer, it is gone once <c>Dispose</c> returned.
	/// </summary>
	[Fact]
	public void Advance_WhenACallbackDisposesAnotherTimerThatIsDue_TheDisposedTimerDoesNotFire()
	{
		// Arrange
		int secondFired = 0;
		ITimer? second = null;
		using ITimer first = _time.CreateTimer(_ => second?.Dispose(), null, TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan);
		second = _time.CreateTimer(_ => secondFired++, null, TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan);

		// Act
		_time.Advance(TimeSpan.FromSeconds(5));

		// Assert
		Assert.Equal(0, secondFired);
	}

	/// <summary>
	/// Verifies that a timer that is created from inside a callback is measured from the time the callback runs at, and is not lost: with a due time of zero it is due at once and fires
	/// during the advance that is running, once.
	/// </summary>
	[Fact]
	public void Advance_WithATimerDueNowCreatedFromACallback_FiresItDuringTheSameAdvanceOnce()
	{
		// Arrange
		int fired = 0;
		ITimer? created = null;
		using ITimer parent = _time.CreateTimer(
			_ => created = _time.CreateTimer(_ => fired++, null, TimeSpan.Zero, Timeout.InfiniteTimeSpan),
			null,
			TimeSpan.FromSeconds(2),
			Timeout.InfiniteTimeSpan);

		// Act
		_time.Advance(TimeSpan.FromSeconds(2));
		int duringTheAdvance = fired;
		_time.Advance(TimeSpan.FromSeconds(1));
		created?.Dispose();

		// Assert
		Assert.Equal(1, duringTheAdvance);
		Assert.Equal(1, fired);
	}

	/// <summary>
	/// Verifies that a timer that is created from inside a callback is measured from the time the callback runs at: a cleanup timer of thirty seconds that a five-minute timeout creates
	/// does not fire by the end of the advance that ran the timeout (which stopped one minute after it), and fires when the clock has reached thirty seconds after the timeout.
	/// </summary>
	[Fact]
	public void Advance_WithATimerCreatedFromACallback_MeasuresItFromTheTimeTheCallbackRunsAt()
	{
		// Arrange
		int cleanups = 0;
		ITimer? cleanup = null;
		using ITimer timeout = _time.CreateTimer(
			_ => cleanup = _time.CreateTimer(_ => cleanups++, null, TimeSpan.FromSeconds(30), Timeout.InfiniteTimeSpan),
			null,
			TimeSpan.FromMinutes(5),
			Timeout.InfiniteTimeSpan);

		// Act
		_time.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(29));
		int justBeforeItIsDue = cleanups;
		_time.Advance(TimeSpan.FromSeconds(1));
		cleanup?.Dispose();

		// Assert
		Assert.Equal(0, justBeforeItIsDue);
		Assert.Equal(1, cleanups);
	}

	#endregion

	#region Schedule checks

	/// <summary>
	/// Verifies that a timer refuses the negative due times and periods that the real timer refuses (<c>Timeout.InfiniteTimeSpan</c> is the only negative value it accepts), whether it
	/// is created or changed, and that a refused timer is not counted as live.
	/// </summary>
	/// <param name="dueMilliseconds">The due time, in milliseconds.</param>
	/// <param name="periodMilliseconds">The period, in milliseconds.</param>
	/// <param name="parameter">The parameter that is refused.</param>
	[Theory]
	[InlineData(-2, 0, "dueTime")]
	[InlineData(-1000, -1, "dueTime")]
	[InlineData(1000, -2, "period")]
	[InlineData(0, -1000, "period")]
	public void CreateTimer_AndChange_WithANegativeDueTimeOrPeriod_Throw(double dueMilliseconds, double periodMilliseconds, string parameter)
	{
		// Arrange
		TimeSpan due = TimeSpan.FromMilliseconds(dueMilliseconds);
		TimeSpan period = TimeSpan.FromMilliseconds(periodMilliseconds);
		using ITimer live = _time.CreateTimer(_ => { }, null, TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan);

		// Act
		Exception? onCreate = Record.Exception(() => _time.CreateTimer(_ => { }, null, due, period));
		Exception? onChange = Record.Exception(() => live.Change(due, period));

		// Assert
		Assert.Equal(parameter, Assert.IsType<ArgumentOutOfRangeException>(onCreate).ParamName);
		Assert.Equal(parameter, Assert.IsType<ArgumentOutOfRangeException>(onChange).ParamName);
		Assert.Equal(1, _time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that the values the real timer accepts are accepted: zero, and <c>Timeout.InfiniteTimeSpan</c> for the due time (never) and for the period (once).
	/// </summary>
	[Fact]
	public void CreateTimer_WithZeroAndInfiniteValues_IsAccepted()
	{
		// Arrange
		int fired = 0;

		// Act
		using ITimer now = _time.CreateTimer(_ => fired++, null, TimeSpan.Zero, Timeout.InfiniteTimeSpan);
		using ITimer never = _time.CreateTimer(_ => fired += 100, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
		_time.Advance(TimeSpan.Zero);

		// Assert
		Assert.Equal(1, fired);
		Assert.Equal(2, _time.LiveTimerCount);
	}

	#endregion

	#region LiveTimerCount

	/// <summary>
	/// Verifies that the live count is the timers that were created and not disposed, and that a timer that has fired but was not disposed still counts: the test that asserts a
	/// timeout timer was released must not pass because the timer fired.
	/// </summary>
	[Fact]
	public void LiveTimerCount_CountsTheTimersThatWereCreatedAndNotDisposed()
	{
		// Arrange
		ITimer first = _time.CreateTimer(_ => { }, null, TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan);
		ITimer fired = _time.CreateTimer(_ => { }, null, TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan);
		ITimer third = _time.CreateTimer(_ => { }, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
		int created = _time.LiveTimerCount;

		// Act
		first.Dispose();
		_time.Advance(TimeSpan.FromSeconds(5));
		int afterDisposeAndFire = _time.LiveTimerCount;
		fired.Dispose();
		third.Dispose();

		// Assert
		Assert.Equal(3, created);
		Assert.Equal(2, afterDisposeAndFire);
		Assert.Equal(0, _time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that disposing a timer twice (or through both <c>Dispose</c> and <c>DisposeAsync</c>) counts it once.
	/// </summary>
	[Fact]
	public async Task LiveTimerCount_WhenATimerIsDisposedTwice_CountsItOnce()
	{
		// Arrange
		ITimer timer = _time.CreateTimer(_ => { }, null, TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan);
		using ITimer other = _time.CreateTimer(_ => { }, null, TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan);

		// Act
		timer.Dispose();
		timer.Dispose();
		await timer.DisposeAsync().ConfigureAwait(true);

		// Assert
		Assert.Equal(1, _time.LiveTimerCount);
	}

	/// <summary>
	/// Verifies that the count survives timers that are created and disposed while another thread advances the clock: it ends at zero. This is a probabilistic stress test (the miscount
	/// needs two threads to interleave inside one update, and has no deterministic reproduction); the count itself is pinned by the two tests above.
	/// </summary>
	[Fact]
	public async Task LiveTimerCount_WhenTimersAreCreatedAndDisposedConcurrently_EndsAtZero()
	{
		// Arrange
		const int ROUNDS = 5_000;
		const int WORKERS = 4;
		using Barrier start = new(WORKERS);

		// Act
		Task[] tasks = [.. Enumerable.Range(0, WORKERS).Select(worker => Task.Factory.StartNew(
			() =>
			{
				start.SignalAndWait();
				for (int i = 0; i < ROUNDS; i++)
				{
					if (worker == 0)
					{
						_time.Advance(TimeSpan.FromMilliseconds(1));
					}
					else
					{
						_time.CreateTimer(_ => { }, null, TimeSpan.FromMilliseconds(1), Timeout.InfiniteTimeSpan).Dispose();
					}
				}
			},
			TestContext.Current.CancellationToken,
			TaskCreationOptions.LongRunning,
			TaskScheduler.Default))];
		await Task.WhenAll(tasks).ConfigureAwait(true);

		// Assert
		Assert.Equal(0, _time.LiveTimerCount);
	}

	#endregion
}
