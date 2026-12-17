// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

public sealed partial class WorkItemPumpTests
{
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
}
