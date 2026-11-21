// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Tests of the thread-safety of <see cref="ManualTimeProvider"/>: the scripted transport advances it on the session's read path while other threads create and dispose timers,
/// so a race in the double would make the tests that use it flaky. Each test asserts an invariant that holds under every interleaving, never a timing.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ManualTimeProviderTests
{
	private readonly ManualTimeProvider _time = new();

	/// <summary>
	/// Runs <paramref name="body"/> on dedicated threads that all start together, so the bodies overlap as much as they can.
	/// </summary>
	private static async Task RunConcurrentlyAsync(int workers, Action<int> body)
	{
		using Barrier start = new(workers);
		Task[] tasks = [.. Enumerable.Range(0, workers).Select(worker => Task.Factory.StartNew(
			() =>
			{
				start.SignalAndWait();
				body(worker);
			},
			TestContext.Current.CancellationToken,
			TaskCreationOptions.LongRunning,
			TaskScheduler.Default))];
		await Task.WhenAll(tasks);
	}

	#region Races

	/// <summary>
	/// Verifies that a timer created while another thread advances the clock is never left overdue: it either fires during that advance, or it is measured from the clock after it
	/// and so is not yet due. The bug this guards against computed the due time from the clock first and listed the timer afterwards, so an advance in between skipped it and it
	/// only fired on the next, unrelated advance (a test that advanced once and then waited for the timer hung).
	/// </summary>
	[Fact]
	public async Task CreateTimer_WhileAnotherThreadAdvances_NeverLeavesAnOverdueTimer()
	{
		// Arrange
		const int TIMERS = 50_000;
		int fired = 0;

		// Act
		await RunConcurrentlyAsync(2, worker =>
		{
			for (int i = 0; i < TIMERS; i++)
			{
				if (worker == 0)
				{
					_ = _time.CreateTimer(_ => Interlocked.Increment(ref fired), null, TimeSpan.FromMilliseconds(1), Timeout.InfiniteTimeSpan);
				}
				else
				{
					_time.Advance(TimeSpan.FromMilliseconds(1));
				}
			}
		});

		int firedBeforeQuiescentAdvance = Volatile.Read(ref fired);
		_time.Advance(TimeSpan.Zero); // Nothing is running any more: a timer that is due now is one that was lost.

		// Assert
		Assert.Equal(firedBeforeQuiescentAdvance, Volatile.Read(ref fired));
	}

	/// <summary>
	/// Verifies that when several threads advance the clock at once, every timer fires exactly once: the bug this guards against let two advances pick the same timer, so it fired twice
	/// or the second advance failed while reading the due time the first had already cleared.
	/// </summary>
	[Fact]
	public async Task Advance_FromSeveralThreads_FiresEveryTimerExactlyOnce()
	{
		// Arrange
		int[] fired = new int[500];
		for (int index = 0; index < fired.Length; index++)
		{
			int slot = index;
			_ = _time.CreateTimer(_ => Interlocked.Increment(ref fired[slot]), null, TimeSpan.FromMilliseconds((slot % 100) + 1), Timeout.InfiniteTimeSpan);
		}

		// Act: every advancer alone would move the clock past the last due time (25 x 4 ms = 100 ms).
		await RunConcurrentlyAsync(4, _ =>
		{
			for (int i = 0; i < 25; i++)
			{
				_time.Advance(TimeSpan.FromMilliseconds(4));
			}
		});

		// Assert
		Assert.All(fired, count => Assert.Equal(1, count));
	}

	/// <summary>
	/// Verifies that a timer that is disposed while the clock is being advanced on another thread neither fails the advance nor is left scheduled: the bug this guards against read a
	/// nullable due time after leaving the lock, so a concurrent <c>Dispose</c> made <c>Advance</c> throw <see cref="InvalidOperationException"/>.
	/// </summary>
	[Fact]
	public async Task Dispose_WhileAnotherThreadAdvances_NeverFailsTheAdvance()
	{
		// Arrange
		const int ROUNDS = 20_000;

		// Act
		Exception? failure = await Record.ExceptionAsync(() => RunConcurrentlyAsync(2, worker =>
		{
			for (int i = 0; i < ROUNDS; i++)
			{
				if (worker == 0)
				{
					using ITimer timer = _time.CreateTimer(_ => { }, null, TimeSpan.FromMilliseconds(1), Timeout.InfiniteTimeSpan);
				}
				else
				{
					_time.Advance(TimeSpan.FromMilliseconds(1));
				}
			}
		}));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a reader never sees the clock run backwards while several threads advance it: each advance moves the clock to its own target, and an advance that finishes last
	/// must not pull it back to an earlier one.
	/// </summary>
	[Fact]
	public async Task Advance_FromSeveralThreads_NeverMovesTheClockBackwards()
	{
		// Arrange
		const int ADVANCERS = 3;
		int finished = 0;
		long lowestStep = 0;
		using CancellationTokenSource deadline = new(TimeSpan.FromSeconds(60));

		// Act
		await RunConcurrentlyAsync(ADVANCERS + 1, worker =>
		{
			if (worker == 0)
			{
				// Bounded: an advancer that fails still counts as finished (below), and a hang ends at the deadline instead of hanging the run.
				long previous = _time.GetTimestamp();
				while (Volatile.Read(ref finished) < ADVANCERS && !deadline.IsCancellationRequested)
				{
					long current = _time.GetTimestamp();
					lowestStep = Math.Min(lowestStep, current - previous);
					previous = current;
				}

				return;
			}

			try
			{
				for (int i = 0; i < 20_000; i++)
				{
					_time.Advance(TimeSpan.FromTicks(worker));
				}
			}
			finally
			{
				_ = Interlocked.Increment(ref finished);
			}
		});

		// Assert
		Assert.Equal(ADVANCERS, Volatile.Read(ref finished));
		Assert.Equal(0, lowestStep);
	}

	#endregion

	#region Semantics

	/// <summary>
	/// Verifies that a timer callback runs outside the lock: a callback that waits for another thread to read the clock would deadlock if the advance still held the provider's lock.
	/// </summary>
	[Fact]
	public void Advance_WithACallbackThatWaitsForAnotherThreadToUseTheProvider_DoesNotDeadlock()
	{
		// Arrange
		using ManualResetEventSlim observed = new();
		bool completed = false;
		using ITimer timer = _time.CreateTimer(
			_ =>
			{
				_ = ThreadPool.UnsafeQueueUserWorkItem(_ => { _ = _time.GetTimestamp(); observed.Set(); }, null);
				completed = observed.Wait(TimeSpan.FromSeconds(30));
			},
			null,
			TimeSpan.FromSeconds(1),
			Timeout.InfiniteTimeSpan);

		// Act
		_time.Advance(TimeSpan.FromSeconds(1));

		// Assert
		Assert.True(completed, "The callback could not read the clock from another thread: the provider's lock is held while callbacks run.");
	}

	/// <summary>
	/// Verifies that an advance made from inside a timer callback (for example by an inline continuation of a delay that just completed) moves the clock from the time the timer fired,
	/// not from the end of the outer advance, and that the outer advance still ends where it was going.
	/// </summary>
	[Fact]
	public void Advance_FromInsideACallback_MovesTheClockFromTheTimeTheTimerFired()
	{
		// Arrange
		List<string> log = [];
		using ITimer nested = _time.CreateTimer(_ => log.Add($"nested@{_time.Elapsed.TotalSeconds:0}"), null, TimeSpan.FromSeconds(3), Timeout.InfiniteTimeSpan);
		using ITimer first = _time.CreateTimer(
			_ =>
			{
				log.Add($"first@{_time.Elapsed.TotalSeconds:0}");
				_time.Advance(TimeSpan.FromSeconds(2));
			},
			null,
			TimeSpan.FromSeconds(1),
			Timeout.InfiniteTimeSpan);

		// Act
		_time.Advance(TimeSpan.FromSeconds(10));

		// Assert
		Assert.Equal(["first@1", "nested@3"], log);
		Assert.Equal(TimeSpan.FromSeconds(10), _time.Elapsed);
	}

	/// <summary>
	/// Verifies that a disposed timer never fires and cannot be re-armed: like <see cref="Timer.Change(TimeSpan, TimeSpan)"/>, <c>Change</c> on a disposed timer returns <see langword="false"/>.
	/// </summary>
	[Fact]
	public void Change_OnADisposedTimer_ReturnsFalseAndTheTimerNeverFires()
	{
		// Arrange
		int fired = 0;
		ITimer timer = _time.CreateTimer(_ => fired++, null, TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan);
		timer.Dispose();

		// Act
		bool changed = timer.Change(TimeSpan.FromSeconds(1), Timeout.InfiniteTimeSpan);
		_time.Advance(TimeSpan.FromSeconds(5));

		// Assert
		Assert.False(changed);
		Assert.Equal(0, fired);
	}

	/// <summary>
	/// Verifies that <c>Change</c> re-arms a live timer from the current time of the clock.
	/// </summary>
	[Fact]
	public void Change_OnALiveTimer_RearmsItFromTheCurrentTime()
	{
		// Arrange
		int fired = 0;
		using ITimer timer = _time.CreateTimer(_ => fired++, null, TimeSpan.FromSeconds(10), Timeout.InfiniteTimeSpan);
		_time.Advance(TimeSpan.FromSeconds(4));

		// Act
		bool changed = timer.Change(TimeSpan.FromSeconds(2), Timeout.InfiniteTimeSpan);
		_time.Advance(TimeSpan.FromSeconds(1));
		int firedTooEarly = fired;
		_time.Advance(TimeSpan.FromSeconds(1));

		// Assert
		Assert.True(changed);
		Assert.Equal(0, firedTooEarly);
		Assert.Equal(1, fired);
	}

	#endregion

	#region Waiting on a task

	/// <summary>
	/// Verifies that the clock reports itself as a UTC clock, so a time zone conversion in the code under test gives the same answer on every machine.
	/// </summary>
	[Fact]
	public void LocalTimeZone_IsUtc()
	{
		// Arrange
		ManualTimeProvider clock = new();

		// Act
		TimeZoneInfo zone = clock.LocalTimeZone;

		// Assert
		Assert.Equal("UTC", zone.Id);
	}

	/// <summary>
	/// Verifies that <c>AdvanceUntilCompletedAsync</c> advances the clock one step at a time and stops as soon as the task that waits on a timer has completed: with a timer that is due in five seconds and steps of two, it takes three steps, and the clock reads six seconds.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AdvanceUntilCompletedAsync_WithATimerDueLater_AdvancesStepByStepAndStopsWhenItHasFired()
	{
		// Arrange
		TaskCompletionSource fired = new(TaskCreationOptions.RunContinuationsAsynchronously);
		using ITimer timer = _time.CreateTimer(_ => fired.TrySetResult(), null, TimeSpan.FromSeconds(5), Timeout.InfiniteTimeSpan);

		// Act
		await _time.AdvanceUntilCompletedAsync(fired.Task, TimeSpan.FromSeconds(2));

		// Assert
		Assert.True(fired.Task.IsCompletedSuccessfully);
		Assert.Equal(TimeSpan.FromSeconds(6), _time.Elapsed);
	}

	/// <summary>
	/// Verifies that <c>AdvanceUntilCompletedAsync</c> fails with a timeout that names the budget and the advanced time when the task never completes, advancing the clock by exactly one step for each, and does not advance it at all for a task that is already complete.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AdvanceUntilCompletedAsync_WhenTheTaskDoesNotComplete_ThrowsAfterTheMostSteps()
	{
		// Arrange
		TaskCompletionSource never = new();

		// Act
		await _time.AdvanceUntilCompletedAsync(Task.CompletedTask, TimeSpan.FromSeconds(1));
		TimeSpan afterACompleteTask = _time.Elapsed;
		TimeoutException failure = await Assert.ThrowsAsync<TimeoutException>(() => _time.AdvanceUntilCompletedAsync(never.Task, TimeSpan.FromSeconds(1), maxSteps: 3));

		// Assert
		Assert.Equal(TimeSpan.Zero, afterACompleteTask);
		Assert.Equal(TimeSpan.FromSeconds(3), _time.Elapsed);
		Assert.Equal("The task did not complete within 3 steps, in which the clock was advanced by 00:00:03.", failure.Message);
		Assert.False(never.Task.IsCompleted);
	}

	/// <summary>
	/// Verifies that <c>AdvanceUntilCompletedAsync</c> does not fail for a task that finishes on another thread shortly after the last step.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AdvanceUntilCompletedAsync_WhenTheTaskCompletesShortlyAfterTheLastStep_DoesNotThrow()
	{
		// Arrange
		Task late = Task.Delay(TimeSpan.FromMilliseconds(100), TestContext.Current.CancellationToken);

		// Act
		await _time.AdvanceUntilCompletedAsync(late, TimeSpan.FromSeconds(1), maxSteps: 1);

		// Assert
		Assert.True(late.IsCompletedSuccessfully);
	}

	/// <summary>
	/// Verifies that <c>AdvanceUntilCompletedAsync</c> refuses a missing task with an argument exception that names the parameter.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AdvanceUntilCompletedAsync_WithoutATask_Throws()
	{
		// Arrange
		Task task = null!;

		// Act
		ArgumentNullException failure = await Assert.ThrowsAsync<ArgumentNullException>(() => _time.AdvanceUntilCompletedAsync(task, TimeSpan.FromSeconds(1)));

		// Assert
		Assert.Equal("task", failure.ParamName);
	}

	#endregion

	#region Placement

	/// <summary>
	/// Verifies that the fake clock belongs to the test-support package that a consumer installs, and not to the shared test library of this repository: it is a public type of the same assembly as the verbs of the package and has the namespace of the package.
	/// </summary>
	[Fact]
	public void ManualTimeProvider_IsAPublicTypeOfTheTestSupportPackage()
	{
		// Arrange
		Type clock = typeof(ManualTimeProvider);

		// Act
		string? clockNamespace = clock.Namespace;

		// Assert
		Assert.Equal("GoldBull.NetTiller.Testing", clockNamespace);
		Assert.Same(typeof(TestProtocolBuilderExtensions).Assembly, clock.Assembly);
		Assert.True(clock.IsPublic);
	}

	#endregion
}
