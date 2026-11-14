// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The observation of work that was abandoned on the thread pool: a failure of such a task is read by the observer, so the runtime never reports it as an unobserved task exception.
/// </summary>
[Collection(SshExclusiveCollection.NAME)]
public sealed class SshTaskObserverTests
{
	private const string FAILURE_TEXT = "The call was freed after the caller gave up.";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task ObserveFailure_OfAbandonedWorkThatFailsLater_IsNotReportedAsUnobserved()
	{
		// Arrange
		ConcurrentQueue<Exception> unobserved = new();

		// Act
		await AbandonAndCollectAsync(observe: true, unobserved);

		// Assert
		Assert.True(unobserved.IsEmpty, "Unobserved task exceptions: " + string.Join(", ", unobserved.Select(static failure => failure.GetType().Name)));
	}

	[Fact]
	public async Task AbandonedWorkThatFailsLater_WithoutTheObserver_IsReportedAsUnobserved()
	{
		// This proves that the check above can fail: the same scenario without the observer is reported.

		// Arrange
		ConcurrentQueue<Exception> unobserved = new();

		// Act
		await AbandonAndCollectAsync(observe: false, unobserved);

		// Assert
		Assert.Single(unobserved);
	}

	// The caller waits for work on the thread pool and gives up while it is still running; the work fails after that. Nothing here keeps a reference to the task afterwards, as in a write that was cancelled.
	[MethodImpl(MethodImplOptions.NoInlining)]
	private static async Task AbandonAsync(bool observe, ManualResetEventSlim fail)
	{
		using CancellationTokenSource giveUp = new();
		Task work = Task.Run(
			() =>
			{
				fail.Wait();
				throw new InvalidOperationException(FAILURE_TEXT);
			},
			CancellationToken.None);
		if (observe)
		{
			SshTaskObserver.ObserveFailure(work);
		}

		Task waiting = work.WaitAsync(giveUp.Token);
		await giveUp.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await waiting);
	}

	private static async Task AbandonAndCollectAsync(bool observe, ConcurrentQueue<Exception> unobserved)
	{
		// A task that faulted and was dropped reports its exception when it is finalized, so the garbage of earlier tests is collected before the scenario starts.
		Flush();
		void OnUnobserved(object? sender, UnobservedTaskExceptionEventArgs e)
		{
			// The event is raised for every task of the process, so only the failure of this scenario is counted.
			foreach (Exception inner in e.Exception.InnerExceptions.Where(static inner => string.Equals(inner.Message, FAILURE_TEXT, StringComparison.Ordinal)))
			{
				unobserved.Enqueue(inner);
			}
		}

		TaskScheduler.UnobservedTaskException += OnUnobserved;
		try
		{
			using ManualResetEventSlim fail = new(initialState: false);
			await AbandonAsync(observe, fail);
			fail.Set();
			await Task.Delay(300, Ct);
			Flush();
		}
		finally
		{
			TaskScheduler.UnobservedTaskException -= OnUnobserved;
		}
	}

	private static void Flush()
	{
		for (int i = 0; i < 3; i++)
		{
			GC.Collect();
			GC.WaitForPendingFinalizers();
		}
	}
}
