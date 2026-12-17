// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkItemPumpTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StopAsync_Graceful_WaitsForTheDispatchLoopsToExit()
	{
		// Regression test: a graceful stop used to return as soon as the shutdown token was cancelled and no work item
		// was in flight, with the loops still unwinding. Disposing the pump straight after it then disposed the gate
		// under a loop about to release a slot into it, which faulted the loop and logged a critical failure.
		CancellationToken ct = TestContext.Current.CancellationToken;
		TaskCompletionSource fetchEntered = new();
		TaskCompletionSource letFetchReturn = new();
		ProblemLogger problems = new();

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			async (_, _) =>
			{
				fetchEntered.TrySetResult();

				// Not the shutdown token: the fetch outlasts the cancellation, as one unwinding from a store call does.
				await letFetchReturn.Task.ConfigureAwait(false);
				return null;
			},
			static _ => Task.CompletedTask)
		{
			MaxConcurrentWorkItems = 1,
			Logger = problems,
		};

		await pump.StartAsync(ct);
		await fetchEntered.Task.WaitAsync(_assertionTimeout, ct);

		Task stopTask = pump.StopAsync(forced: false, ct);

		// Everything up to the stop's first blocking await runs synchronously, so by now it has reached the wait for the
		// loop, which cannot exit before the line below lets its fetch return — no timing involved.
		Assert.False(stopTask.IsCompleted);

		letFetchReturn.TrySetResult();
		await stopTask.WaitAsync(_assertionTimeout, ct);

		// The loop is gone, so nothing is left to touch what this takes away.
		pump.Dispose();
		Assert.True(problems.IsEmpty, problems.Report);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StopAsync_Graceful_WaitsForAnItemsReleaseHookToFinish()
	{
		// Regression test: an item used to stop counting as in flight the moment its processing ended, so a graceful stop
		// could return while the item was still giving back its slot and handing its claim back through the hooks, and
		// the pump could then be disposed under it.
		CancellationToken ct = TestContext.Current.CancellationToken;
		TaskCompletionSource releaseEntered = new();
		TaskCompletionSource letReleaseFinish = new();
		TaskCompletionSource letFetchReturn = new();
		ProblemLogger problems = new();
		int fetchCount = 0;

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			async (_, _) =>
			{
				if (Interlocked.Increment(ref fetchCount) == 1)
				{
					return "item-1";
				}

				// The store has nothing more: the loop waits in its fetch rather than spinning on it, so the stop below
				// has nothing but the item to wait for.
				await letFetchReturn.Task.ConfigureAwait(false);
				return null;
			},
			static _ => Task.CompletedTask)
		{
			// Room for the item and the loop, so neither ever waits on the gate.
			MaxConcurrentWorkItems = 2,
			Logger = problems,
			ReleaseWorkItem = async _ =>
			{
				releaseEntered.TrySetResult();
				await letReleaseFinish.Task.ConfigureAwait(false);
			},
		};

		await pump.StartAsync(ct);

		// Processing has ended by the time the hook runs, so only the hook is left of the item.
		await releaseEntered.Task.WaitAsync(_assertionTimeout, ct);

		Task stopTask = pump.StopAsync(forced: false, ct);
		Assert.False(stopTask.IsCompleted);

		letReleaseFinish.TrySetResult();
		letFetchReturn.TrySetResult();
		await stopTask.WaitAsync(_assertionTimeout, ct);

		pump.Dispose();
		Assert.True(problems.IsEmpty, problems.Report);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StopAsync_GracefulCallerTokenCancelled_DoesNotWaitForALoopAnyLonger()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		TaskCompletionSource fetchEntered = new();
		TaskCompletionSource letFetchReturn = new();

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			async (_, _) =>
			{
				fetchEntered.TrySetResult();
				await letFetchReturn.Task.ConfigureAwait(false);
				return null;
			},
			static _ => Task.CompletedTask)
		{
			MaxConcurrentWorkItems = 1,

			// Long enough that only the caller's own token, not this timeout, can end the wait.
			GracefulStopTimeout = TimeSpan.FromSeconds(30),
		};

		await pump.StartAsync(ct);
		await fetchEntered.Task.WaitAsync(_assertionTimeout, ct);

		using CancellationTokenSource callerCancellation = new();
		Task stopTask = pump.StopAsync(forced: false, callerCancellation.Token);
		Assert.False(stopTask.IsCompleted);

		await callerCancellation.CancelAsync();

		// Returns, rather than throwing, though the loop is still held in its fetch.
		await stopTask.WaitAsync(_assertionTimeout, ct);

		letFetchReturn.TrySetResult();
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StopAsync_GracefulWithALoopThatNeverExits_ReturnsOnceGracefulStopTimeoutElapses()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		TaskCompletionSource fetchEntered = new();
		TaskCompletionSource letFetchReturn = new();

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			async (_, _) =>
			{
				fetchEntered.TrySetResult();
				await letFetchReturn.Task.ConfigureAwait(false);
				return null;
			},
			static _ => Task.CompletedTask)
		{
			MaxConcurrentWorkItems = 1,
			GracefulStopTimeout = TimeSpan.FromMilliseconds(50),
		};

		await pump.StartAsync(ct);
		await fetchEntered.Task.WaitAsync(_assertionTimeout, ct);

		// The loop is held for the whole call, so the stop can only end by giving up on it.
		await pump.StopAsync(forced: false, ct).WaitAsync(_assertionTimeout, ct);

		letFetchReturn.TrySetResult();
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispose_WhileAWorkItemIsStillInFlight_StillReleasesTheItemAndLogsNoFailure()
	{
		// Regression test: a forced stop returns with work still in flight, so the pump can be disposed under it. The
		// item then finished against a disposed gate, and the exception from releasing its slot skipped the release hook
		// (stranding the item until its lease lapsed) and logged a critical failure.
		CancellationToken ct = TestContext.Current.CancellationToken;
		TaskCompletionSource itemClaimed = new();
		TaskCompletionSource finishItem = new();
		TaskCompletionSource<string> released = new();
		ProblemLogger problems = new();
		int fetchCount = 0;

		WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			(_, _) => Task.FromResult(Interlocked.Increment(ref fetchCount) == 1 ? "item-1" : null),
			async _ =>
			{
				itemClaimed.TrySetResult();
				await finishItem.Task.ConfigureAwait(false);
			})
		{
			MaxConcurrentWorkItems = 1,
			Logger = problems,
			ReleaseWorkItem = item =>
			{
				released.TrySetResult(item);
				return Task.CompletedTask;
			},
		};

		await pump.StartAsync(ct);
		await itemClaimed.Task.WaitAsync(_assertionTimeout, ct);
		await pump.StopAsync(forced: true, ct);
		pump.Dispose();

		finishItem.TrySetResult();

		// Whichever comes first ends the item: the release hook, which is the last thing it does, or the critical log
		// that stands in for it when finishing the item failed.
		Task ended = await Task.WhenAny(released.Task, problems.Critical).WaitAsync(_assertionTimeout, ct);

		Assert.True(ReferenceEquals(ended, released.Task), problems.Report);
		Assert.Equal("item-1", await released.Task.WaitAsync(_assertionTimeout, ct));
		Assert.True(problems.IsEmpty, problems.Report);
	}

	/// <summary>Keeps every warning and worse, whole with its exception, and signals the first critical one.</summary>
	private sealed class ProblemLogger : ILogger
	{
		private readonly ConcurrentQueue<string> _problems = new();
		private readonly TaskCompletionSource _critical = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public bool IsEmpty => _problems.IsEmpty;

		public Task Critical => _critical.Task;

		public string Report => string.Join(Environment.NewLine, _problems);

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull
			=> null;

		public bool IsEnabled(LogLevel logLevel) => logLevel is >= LogLevel.Warning and not LogLevel.None;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			if (!IsEnabled(logLevel))
			{
				return;
			}

			string message = formatter(state, exception);
			_problems.Enqueue(exception is null ? message : $"{message}{Environment.NewLine}{exception}");

			if (logLevel == LogLevel.Critical)
			{
				_critical.TrySetResult();
			}
		}
	}
}
