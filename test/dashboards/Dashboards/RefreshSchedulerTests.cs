// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

namespace GoldBull.Dashboards;

/// <summary>The cases of refresh scheduling, on a manual clock.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RefreshSchedulerTests : IDisposable
{
	private static readonly TimeSpan _minute = TimeSpan.FromMinutes(1);

	private readonly ManualTimeProvider _clock = new();
	private readonly CancellationTokenSource _stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly Channel<int> _started = Channel.CreateUnbounded<int>();
	private Func<Task<DataResult>> _answer = static () => Task.FromResult(DataResult.Success([], [], Fixtures.Now));
	private int _rounds;

	private async Task<IReadOnlyList<DataResult>> RefreshAsync(CancellationToken cancellationToken)
	{
		_started.Writer.TryWrite(++_rounds);

		return [await _answer().ConfigureAwait(true)];
	}

	private async Task<(RefreshScheduler Scheduler, Task Running)> StartAsync(double jitter = 0, bool waits = true)
	{
		RefreshScheduler scheduler = new(_clock, () => jitter);
		Task running = await Task.Run(() => Task.FromResult(scheduler.RunPeriodicAsync(_minute, RefreshAsync, _stop.Token))).ConfigureAwait(true);
		await NextRoundAsync().ConfigureAwait(true);

		if (waits)
		{
			await _clock.NextTimerAsync().ConfigureAwait(true);
		}

		return (scheduler, running);
	}

	private async Task NextRoundAsync()
	{
		using CancellationTokenSource timeout = new(TimeSpan.FromSeconds(5));
		await _started.Reader.ReadAsync(timeout.Token).ConfigureAwait(true);
	}

	// A round that fell due: it starts, and then registers its next wait.
	private async Task RoundAsync()
	{
		await NextRoundAsync().ConfigureAwait(true);
		await _clock.NextTimerAsync().ConfigureAwait(true);
	}

	/// <summary>No more than four queries are in flight.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-013")]
	public async Task Queries_RunFourAtATime()
	{
		using RefreshScheduler scheduler = new(_clock);
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		int running = 0;
		int most = 0;
		Lock gate = new();

		async ValueTask<DataResult> SlowAsync(CancellationToken cancellationToken)
		{
			lock (gate)
			{
				most = Math.Max(most, ++running);
			}

			await release.Task.ConfigureAwait(true);

			lock (gate)
			{
				running--;
			}

			return DataResult.Success([], [], Fixtures.Now);
		}

		Task<IReadOnlyList<DataResult>> all = scheduler.RunAsync([.. Enumerable.Repeat<Func<CancellationToken, ValueTask<DataResult>>>(SlowAsync, 10)], _stop.Token);
		int before = running;
		release.SetResult();

		Assert.Equal(10, (await all.ConfigureAwait(true)).Count);
		Assert.Equal(4, before);
		Assert.Equal(4, most);
	}

	/// <summary>A query that throws is a failed result, not a failed refresh.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-015")]
	public async Task ThrowingQuery_IsAFailedResult()
	{
		using RefreshScheduler scheduler = new(_clock);

		IReadOnlyList<DataResult> results = await scheduler.RunAsync([static _ => throw new InvalidOperationException("broken")], _stop.Token);

		Assert.Equal(DataStatus.Failed, Assert.Single(results).Status);
	}

	/// <summary>A refresh that takes longer than the interval is not overtaken.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-014")]
	public async Task SlowRefresh_IsNotOverlapped()
	{
		TaskCompletionSource<DataResult> slow = new();
		_answer = () => slow.Task;
		(RefreshScheduler scheduler, _) = await StartAsync(waits: false);

		await _clock.AdvanceAsync(_minute * 3);

		Assert.Equal(1, _rounds);
		_answer = static () => Task.FromResult(DataResult.Success([], [], Fixtures.Now));
		await Task.Run(() => slow.SetResult(DataResult.Success([], [], Fixtures.Now)), _stop.Token);
		Assert.Equal(1, _rounds);
		await _clock.NextTimerAsync();
		await _clock.AdvanceAsync(_minute);
		await NextRoundAsync();
		scheduler.Dispose();
	}

	/// <summary>Throttled and failed results lengthen the wait, a success resets it.</summary>
	/// <param name="status">The failure.</param>
	[Theory]
	[Trait("Case", "TC-ENGINE-015")]
	[InlineData(DataStatus.Throttled)]
	[InlineData(DataStatus.Failed)]
	public async Task Failures_BackOff(DataStatus status)
	{
		_answer = () => Task.FromResult(DataResult.Failure(status, Fixtures.Now));
		(RefreshScheduler scheduler, _) = await StartAsync();

		await _clock.AdvanceAsync(_minute);
		Assert.Equal(1, _rounds);
		await _clock.AdvanceAsync(_minute);
		await RoundAsync();
		await _clock.AdvanceAsync(_minute * 3);
		Assert.Equal(2, _rounds);
		_answer = static () => Task.FromResult(DataResult.Success([], [], Fixtures.Now));
		await _clock.AdvanceAsync(_minute);
		await RoundAsync();
		Assert.Equal(3, _rounds);
		await _clock.AdvanceAsync(_minute);
		await RoundAsync();
		Assert.Equal(4, _rounds);
		scheduler.Dispose();
	}

	/// <summary>A source that names a wait is not asked earlier.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-015")]
	public async Task RetryAfter_IsHonoured()
	{
		_answer = static () => Task.FromResult(DataResult.Failure(DataStatus.Throttled, Fixtures.Now, TimeSpan.FromMinutes(5)));
		(RefreshScheduler scheduler, _) = await StartAsync();

		await _clock.AdvanceAsync(_minute * 4);
		Assert.Equal(1, _rounds);
		await _clock.AdvanceAsync(_minute);
		await NextRoundAsync();
		Assert.Equal(2, _rounds);
		scheduler.Dispose();
	}

	/// <summary>Nothing is retried once a sign-in is required.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-016")]
	public async Task SignInRequired_Stops()
	{
		_answer = static () => Task.FromResult(DataResult.Failure(DataStatus.SignInRequired, Fixtures.Now));
		(RefreshScheduler scheduler, Task running) = await StartAsync(waits: false);

		await running.WaitAsync(TimeSpan.FromSeconds(5), _stop.Token);
		await _clock.AdvanceAsync(_minute * 10);

		Assert.Equal(1, _rounds);
		scheduler.Dispose();
	}

	/// <summary>A hidden page is not refreshed, and is refreshed at once when it is due on return.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-021")]
	public async Task Paused_DoesNotRefreshUntilResumed()
	{
		(RefreshScheduler scheduler, _) = await StartAsync();
		scheduler.Pause();

		await _clock.AdvanceAsync(_minute * 5);

		// Nothing tells that a loop is holding, so give one that does not hold the time to show itself.
		await Task.Delay(TimeSpan.FromMilliseconds(200), _stop.Token);
		Assert.Equal(1, _rounds);
		scheduler.Resume();
		await NextRoundAsync();

		Assert.Equal(2, _rounds);
		scheduler.Dispose();
	}

	/// <summary>Jitter lengthens a wait by at most a tenth, and a refresh can be asked for.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-022")]
	public async Task Jitter_AndRefreshNow()
	{
		(RefreshScheduler scheduler, _) = await StartAsync(jitter: 1);

		await _clock.AdvanceAsync(_minute);
		Assert.Equal(1, _rounds);
		await _clock.AdvanceAsync(TimeSpan.FromSeconds(6));
		await RoundAsync();
		scheduler.RefreshNow();
		await NextRoundAsync();

		Assert.Equal(3, _rounds);
		scheduler.Dispose();
	}

	/// <summary>Stops a loop a test left running.</summary>
	public void Dispose()
	{
		_stop.Cancel();
		_stop.Dispose();
	}
}
