// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Proves <see cref="WorkItemPump{T}"/>'s concurrency-gated fetch/dispatch loop: the concurrency slot acquired
/// before a fetch is released on every path that does not hand a work item to processing (an idle fetch, a
/// throwing fetch, a shutdown race), and that graceful drain genuinely waits for in-flight processing to finish.
/// </summary>
/// <remarks>
/// Deliberately does not attempt to verify the exact timing of a backoff delay via a fake <see cref="TimeProvider"/>:
/// doing so races the producer (the dispatch loop registering its <see cref="Task.Delay(TimeSpan, TimeProvider, CancellationToken)"/>
/// timer) against the consumer (the test thread advancing the fake clock) with no race-free synchronization point
/// available from outside the pump, since the signal a test could use (the fetch delegate throwing) necessarily
/// fires <em>before</em> the delay is registered, not after. Backoff is instead proven at the level that matters —
/// <see cref="WorkItemPump{T}.GetFetchBackoffSeconds"/>/<see cref="WorkItemPump{T}.GetProcessBackoffSeconds"/> are
/// invoked with the triggering exception — without depending on wall-clock or fake-clock timing.
/// </remarks>
public sealed partial class WorkItemPumpTests
{
	private static readonly TimeSpan _assertionTimeout = TimeSpan.FromSeconds(30);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_NullOrWhiteSpaceName_ThrowsArgumentException()
	{
		Assert.Throws<ArgumentException>(() => new WorkItemPump<string>(" ", static s => s, static (_, _) => Task.FromResult<string?>(null), static _ => Task.CompletedTask));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_NullIdentify_ThrowsArgumentNullException()
	{
		Assert.Throws<ArgumentNullException>(() => new WorkItemPump<string>("pump", null!, static (_, _) => Task.FromResult<string?>(null), static _ => Task.CompletedTask));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_NullFetch_ThrowsArgumentNullException()
	{
		Assert.Throws<ArgumentNullException>(() => new WorkItemPump<string>("pump", static s => s, null!, static _ => Task.CompletedTask));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_NullProcess_ThrowsArgumentNullException()
	{
		Assert.Throws<ArgumentNullException>(() => new WorkItemPump<string>("pump", static s => s, static (_, _) => Task.FromResult<string?>(null), (Func<string, Task>)null!));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Constructor_NullAbortAwareProcess_ThrowsArgumentNullException()
	{
		Assert.Throws<ArgumentNullException>(() => new WorkItemPump<string>("pump", static s => s, static (_, _) => Task.FromResult<string?>(null), (Func<string, CancellationToken, Task>)null!));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartAsync_FetchesAndProcessesAWorkItem()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		TaskCompletionSource<string> processed = new();
		int fetchCount = 0;

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			(_, _) => Task.FromResult(Interlocked.Increment(ref fetchCount) == 1 ? "item-1" : null),
			item =>
			{
				processed.TrySetResult(item);
				return Task.CompletedTask;
			});

		await pump.StartAsync(ct);

		string result = await processed.Task.WaitAsync(_assertionTimeout, ct);

		Assert.Equal("item-1", result);
		await pump.StopAsync(forced: true, ct);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StartAsync_CalledAgainAfterFullyStarted_IsANoOp()
	{
		// Double-checked-lock shape: the InvalidOperationException guards the narrow
		// concurrent-start race (two callers both pass the outer `isStarted` check before either acquires the
		// lock), not every repeated call — once the first StartAsync() has fully completed, a later call sees
		// `isStarted` already true at the outer check and returns without ever reaching the lock or the throw.
		CancellationToken ct = TestContext.Current.CancellationToken;

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			static (_, _) => Task.FromResult<string?>(null),
			static _ => Task.CompletedTask);

		await pump.StartAsync(ct);
		await pump.StartAsync(ct);

		await pump.StopAsync(forced: true, ct);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task IdleFetches_DoNotStarveConcurrency()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		const int idleFetchesBeforeRealItem = 6; // well above MaxConcurrentWorkItems = 1
		int fetchCount = 0;
		TaskCompletionSource<string> processed = new();

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			(_, _) => Task.FromResult(Interlocked.Increment(ref fetchCount) > idleFetchesBeforeRealItem ? "item-1" : null),
			item =>
			{
				processed.TrySetResult(item);
				return Task.CompletedTask;
			})
		{
			MaxConcurrentWorkItems = 1,
		};

		await pump.StartAsync(ct);

		string result = await processed.Task.WaitAsync(_assertionTimeout, ct);

		Assert.Equal("item-1", result);
		await pump.StopAsync(forced: true, ct);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ThrowingFetch_DoesNotStarveConcurrency()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		const int failuresBeforeRealItem = 6; // well above MaxConcurrentWorkItems = 1
		int fetchCount = 0;
		TaskCompletionSource<string> processed = new();

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			(_, _) =>
			{
				if (Interlocked.Increment(ref fetchCount) <= failuresBeforeRealItem)
				{
					throw new InvalidOperationException("Simulated transient fetch failure.");
				}

				return Task.FromResult<string?>("item-1");
			},
			item =>
			{
				processed.TrySetResult(item);
				return Task.CompletedTask;
			})
		{
			MaxConcurrentWorkItems = 1,
		};

		await pump.StartAsync(ct);

		string result = await processed.Task.WaitAsync(_assertionTimeout, ct);

		Assert.Equal("item-1", result);
		await pump.StopAsync(forced: true, ct);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task FetchException_InvokesGetFetchBackoffSecondsWithTheException()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		InvalidOperationException thrown = new("boom");
		TaskCompletionSource<Exception> observed = new();

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			(_, _) => throw thrown,
			static _ => Task.CompletedTask)
		{
			GetFetchBackoffSeconds = exception =>
			{
				observed.TrySetResult(exception);
				return 0;
			},
		};

		await pump.StartAsync(ct);

		Exception result = await observed.Task.WaitAsync(_assertionTimeout, ct);

		Assert.Same(thrown, result);
		await pump.StopAsync(forced: true, ct);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ProcessException_InvokesGetProcessBackoffSecondsWithTheException()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		InvalidOperationException thrown = new("boom");
		TaskCompletionSource<Exception> observed = new();
		int fetchCount = 0;

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			(_, _) => Task.FromResult(Interlocked.Increment(ref fetchCount) == 1 ? "item-1" : null),
			_ => throw thrown)
		{
			GetProcessBackoffSeconds = exception =>
			{
				observed.TrySetResult(exception);
				return 0;
			},
		};

		await pump.StartAsync(ct);

		Exception result = await observed.Task.WaitAsync(_assertionTimeout, ct);

		Assert.Same(thrown, result);
		await pump.StopAsync(forced: true, ct);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ProcessException_InvokesAbandonWorkItem()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		TaskCompletionSource<string> abandoned = new();
		int fetchCount = 0;

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			(_, _) => Task.FromResult(Interlocked.Increment(ref fetchCount) == 1 ? "item-1" : null),
			_ => throw new InvalidOperationException("boom"))
		{
			AbandonWorkItem = item =>
			{
				abandoned.TrySetResult(item);
				return Task.CompletedTask;
			},
		};

		await pump.StartAsync(ct);

		string result = await abandoned.Task.WaitAsync(_assertionTimeout, ct);

		Assert.Equal("item-1", result);
		await pump.StopAsync(forced: true, ct);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ProcessSuccess_DoesNotInvokeAbandonWorkItem()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		TaskCompletionSource<string> released = new();
		TaskCompletionSource abandonWasCalled = new();
		int fetchCount = 0;

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			(_, _) => Task.FromResult(Interlocked.Increment(ref fetchCount) == 1 ? "item-1" : null),
			static _ => Task.CompletedTask)
		{
			AbandonWorkItem = _ =>
			{
				abandonWasCalled.TrySetResult();
				return Task.CompletedTask;
			},
			ReleaseWorkItem = item =>
			{
				released.TrySetResult(item);
				return Task.CompletedTask;
			},
		};

		await pump.StartAsync(ct);

		string result = await released.Task.WaitAsync(_assertionTimeout, ct);

		Assert.Equal("item-1", result);
		Assert.False(abandonWasCalled.Task.IsCompleted);
		await pump.StopAsync(forced: true, ct);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ProcessCompletes_AlwaysInvokesReleaseWorkItemEvenAfterFailure()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		TaskCompletionSource<string> released = new();
		int fetchCount = 0;

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			(_, _) => Task.FromResult(Interlocked.Increment(ref fetchCount) == 1 ? "item-1" : null),
			_ => throw new InvalidOperationException("boom"))
		{
			ReleaseWorkItem = item =>
			{
				released.TrySetResult(item);
				return Task.CompletedTask;
			},
		};

		await pump.StartAsync(ct);

		string result = await released.Task.WaitAsync(_assertionTimeout, ct);

		Assert.Equal("item-1", result);
		await pump.StopAsync(forced: true, ct);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ShutdownRace_FetchReturnsAfterStop_ReleasesInsteadOfProcessing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		TaskCompletionSource fetchEntered = new();
		TaskCompletionSource letFetchReturn = new();
		TaskCompletionSource<string> released = new();
		bool processInvoked = false;

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			async (_, _) =>
			{
				fetchEntered.TrySetResult();
				await letFetchReturn.Task.ConfigureAwait(false);
				return "item-1";
			},
			_ =>
			{
				processInvoked = true;
				return Task.CompletedTask;
			})
		{
			MaxConcurrentWorkItems = 1,
			ReleaseWorkItem = item =>
			{
				released.TrySetResult(item);
				return Task.CompletedTask;
			},
		};

		await pump.StartAsync(ct);
		await fetchEntered.Task.WaitAsync(_assertionTimeout, ct);

		await pump.StopAsync(forced: true, ct);

		letFetchReturn.TrySetResult();

		string result = await released.Task.WaitAsync(_assertionTimeout, ct);

		Assert.Equal("item-1", result);
		Assert.False(processInvoked);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StoppedThenRestarted_DoesNotOverPermitConcurrencyFromTheOldGeneration()
	{
		// Regression test: every dispatch loop and in-flight work item must close over the exact SemaphoreSlim
		// current at the moment it was launched, never re-read the mutable field at release time — otherwise a
		// straggler from a stopped generation releases a permit against a semaphore it never acquired one from
		// (the new generation's), silently over-permitting concurrency past MaxConcurrentWorkItems.
		CancellationToken ct = TestContext.Current.CancellationToken;
		TaskCompletionSource firstItemClaimed = new();
		TaskCompletionSource releaseFirstItem = new();
		TaskCompletionSource allPostRestartItemsClaimed = new();
		int concurrentAfterRestart = 0;
		int maxConcurrentObservedAfterRestart = 0;
		int itemsClaimedAfterRestart = 0;
		int fetchCount = 0;
		const int postRestartItemCount = 3;

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			(_, _) =>
			{
				int count = Interlocked.Increment(ref fetchCount);
				return Task.FromResult(count switch
				{
					1 => "item-1",
					<= 1 + postRestartItemCount => $"item-{count}",
					_ => null,
				});
			},
			async item =>
			{
				if (item == "item-1")
				{
					firstItemClaimed.TrySetResult();
					await releaseFirstItem.Task.ConfigureAwait(false);
					return;
				}

				int concurrent = Interlocked.Increment(ref concurrentAfterRestart);
				InterlockedMax(ref maxConcurrentObservedAfterRestart, concurrent);

				// Held open long enough that, if the gate were over-permitted, a second post-restart item would
				// have room to be claimed and start processing concurrently within this window.
				await Task.Delay(TimeSpan.FromMilliseconds(100), ct).ConfigureAwait(false);

				Interlocked.Decrement(ref concurrentAfterRestart);
				if (Interlocked.Increment(ref itemsClaimedAfterRestart) == postRestartItemCount)
				{
					allPostRestartItemsClaimed.TrySetResult();
				}
			})
		{
			MaxConcurrentWorkItems = 1,
		};

		await pump.StartAsync(ct);
		await firstItemClaimed.Task.WaitAsync(_assertionTimeout, ct);

		// Forced stop returns immediately without waiting for item-1's processing to finish — that straggling
		// ProcessWorkItemAsync call is still running, about to release its captured (first-generation) gate,
		// when the pump is restarted below.
		await pump.StopAsync(forced: true, ct);
		await pump.StartAsync(ct);

		// Let the first-generation straggler release its gate only after the new generation is already running
		// and fetching — this is the exact interleaving that would over-permit the new gate if release-time code
		// read the mutable field instead of the captured instance.
		releaseFirstItem.TrySetResult();

		await allPostRestartItemsClaimed.Task.WaitAsync(_assertionTimeout, ct);
		await pump.StopAsync(forced: true, ct);

		Assert.Equal(1, maxConcurrentObservedAfterRestart);

		static void InterlockedMax(ref int target, int value)
		{
			int initial;
			do
			{
				initial = target;
				if (value <= initial)
				{
					return;
				}
			}
			while (Interlocked.CompareExchange(ref target, value, initial) != initial);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Dispose_AfterStopAsync_IsIdempotentAndDoesNotThrow()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			static (_, _) => Task.FromResult<string?>(null),
			static _ => Task.CompletedTask);

		await pump.StartAsync(ct);
		await pump.StopAsync(forced: true, ct);

		pump.Dispose();
		pump.Dispose();
	}
}
