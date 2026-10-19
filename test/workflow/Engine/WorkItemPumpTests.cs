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
public sealed class WorkItemPumpTests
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
	public async Task StopAsync_Forced_DoesNotWaitForInFlightWork()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		TaskCompletionSource itemClaimed = new();
		TaskCompletionSource neverCompletes = new();
		int fetchCount = 0;

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			(_, _) => Task.FromResult(Interlocked.Increment(ref fetchCount) == 1 ? "item-1" : null),
			async _ =>
			{
				itemClaimed.TrySetResult();
				await neverCompletes.Task.ConfigureAwait(false);
			})
		{
			MaxConcurrentWorkItems = 1,
		};

		await pump.StartAsync(ct);
		await itemClaimed.Task.WaitAsync(_assertionTimeout, ct);

		await pump.StopAsync(forced: true, ct).WaitAsync(_assertionTimeout, ct);

		// The forced stop must not have waited for `neverCompletes` — it's still pending, proving the return above
		// was not gated on the in-flight work item finishing.
		Assert.False(neverCompletes.Task.IsCompleted);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StopAsync_Graceful_WaitsForInFlightWorkToComplete()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		TaskCompletionSource itemClaimed = new();
		TaskCompletionSource releaseItem = new();
		int fetchCount = 0;

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			(_, _) => Task.FromResult(Interlocked.Increment(ref fetchCount) == 1 ? "item-1" : null),
			async _ =>
			{
				itemClaimed.TrySetResult();
				await releaseItem.Task.ConfigureAwait(false);
			})
		{
			MaxConcurrentWorkItems = 1,
		};

		await pump.StartAsync(ct);
		await itemClaimed.Task.WaitAsync(_assertionTimeout, ct);

		Task stopTask = pump.StopAsync(forced: false, ct);

		// StopAsync's internal lock is uncontended and everything up to its blocking drain-await runs
		// synchronously, so by the time StopAsync(...) hands back a Task, it has already reached that await —
		// no timing race, no sleep/spin needed to observe this.
		Assert.False(stopTask.IsCompleted);

		releaseItem.TrySetResult();

		await stopTask.WaitAsync(_assertionTimeout, ct);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StopAsync_Forced_CancelsTheAbortTokenObservedByInFlightProcessing()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		TaskCompletionSource itemClaimed = new();
		TaskCompletionSource abortObserved = new();
		int fetchCount = 0;

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			(_, _) => Task.FromResult(Interlocked.Increment(ref fetchCount) == 1 ? "item-1" : null),
			async (_, abortToken) =>
			{
				itemClaimed.TrySetResult();
				using CancellationTokenRegistration registration = abortToken.Register(() => abortObserved.TrySetResult());
				await Task.Delay(Timeout.Infinite, abortToken).ConfigureAwait(false);
			})
		{
			MaxConcurrentWorkItems = 1,
		};

		await pump.StartAsync(ct);
		await itemClaimed.Task.WaitAsync(_assertionTimeout, ct);

		await pump.StopAsync(forced: true, ct).WaitAsync(_assertionTimeout, ct);

		await abortObserved.Task.WaitAsync(_assertionTimeout, ct);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StopAsync_GracefulTimesOut_EscalatesToAbortingTheAbortToken()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		TaskCompletionSource itemClaimed = new();
		TaskCompletionSource abortObserved = new();
		int fetchCount = 0;

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			(_, _) => Task.FromResult(Interlocked.Increment(ref fetchCount) == 1 ? "item-1" : null),
			async (_, abortToken) =>
			{
				itemClaimed.TrySetResult();
				using CancellationTokenRegistration registration = abortToken.Register(() => abortObserved.TrySetResult());
				await Task.Delay(Timeout.Infinite, abortToken).ConfigureAwait(false);
			})
		{
			MaxConcurrentWorkItems = 1,
			GracefulStopTimeout = TimeSpan.FromMilliseconds(50),
		};

		await pump.StartAsync(ct);
		await itemClaimed.Task.WaitAsync(_assertionTimeout, ct);

		// The work item never finishes on its own, so the graceful drain can only end by GracefulStopTimeout
		// elapsing — proving the escalation path, not merely that StartAsync's forced counterpart works.
		await pump.StopAsync(forced: false, ct).WaitAsync(_assertionTimeout, ct);

		await abortObserved.Task.WaitAsync(_assertionTimeout, ct);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StopAsync_GracefulCallerTokenCancelled_EscalatesToAbortingTheAbortToken()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		TaskCompletionSource itemClaimed = new();
		TaskCompletionSource abortObserved = new();
		int fetchCount = 0;

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			(_, _) => Task.FromResult(Interlocked.Increment(ref fetchCount) == 1 ? "item-1" : null),
			async (_, abortToken) =>
			{
				itemClaimed.TrySetResult();
				using CancellationTokenRegistration registration = abortToken.Register(() => abortObserved.TrySetResult());
				await Task.Delay(Timeout.Infinite, abortToken).ConfigureAwait(false);
			})
		{
			MaxConcurrentWorkItems = 1,

			// Long enough that only the caller's own token, not this timeout, can end the drain early.
			GracefulStopTimeout = TimeSpan.FromSeconds(30),
		};

		await pump.StartAsync(ct);
		await itemClaimed.Task.WaitAsync(_assertionTimeout, ct);

		using CancellationTokenSource callerCancellation = new(TimeSpan.FromMilliseconds(50));
		await pump.StopAsync(forced: false, callerCancellation.Token).WaitAsync(_assertionTimeout, ct);

		await abortObserved.Task.WaitAsync(_assertionTimeout, ct);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ProcessThrowsOperationCanceledExceptionCausedByTheAbortToken_ReleasesInsteadOfAbandoning_WithNoBackoffPenalty()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		TaskCompletionSource itemClaimed = new();
		TaskCompletionSource<string> released = new();
		TaskCompletionSource abandonWasCalled = new();
		TaskCompletionSource backoffWasCalled = new();
		int fetchCount = 0;

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			(_, _) => Task.FromResult(Interlocked.Increment(ref fetchCount) == 1 ? "item-1" : null),
			async (_, abortToken) =>
			{
				itemClaimed.TrySetResult();
				TaskCompletionSource abortRequested = new();
				using CancellationTokenRegistration registration = abortToken.Register(() => abortRequested.TrySetResult());
				await abortRequested.Task.ConfigureAwait(false);
				abortToken.ThrowIfCancellationRequested();
			})
		{
			MaxConcurrentWorkItems = 1,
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
			GetProcessBackoffSeconds = exception =>
			{
				backoffWasCalled.TrySetResult();
				return 0;
			},
		};

		await pump.StartAsync(ct);
		await itemClaimed.Task.WaitAsync(_assertionTimeout, ct);

		await pump.StopAsync(forced: true, ct).WaitAsync(_assertionTimeout, ct);

		string result = await released.Task.WaitAsync(_assertionTimeout, ct);

		Assert.Equal("item-1", result);

		// Neither hook fires for an abort: it is "told to stop," not a processing failure, so abandoning it would
		// apply a backoff penalty for a failure that never happened.
		Assert.False(abandonWasCalled.Task.IsCompleted);
		Assert.False(backoffWasCalled.Task.IsCompleted);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StopAsync_NeverStarted_IsANoOp()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			static (_, _) => Task.FromResult<string?>(null),
			static _ => Task.CompletedTask);

		await pump.StopAsync(forced: false, ct).WaitAsync(_assertionTimeout, ct);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StopAsync_CalledTwice_SecondCallIsANoOp()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;

		using WorkItemPump<string> pump = new(
			"pump",
			static s => s,
			static (_, _) => Task.FromResult<string?>(null),
			static _ => Task.CompletedTask);

		await pump.StartAsync(ct);
		await pump.StopAsync(forced: true, ct);

		await pump.StopAsync(forced: true, ct).WaitAsync(_assertionTimeout, ct);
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
