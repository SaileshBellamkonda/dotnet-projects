// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// Hermetic tests of <see cref="ThreadPoolFloor"/>: that the assembly raised the floor of the thread pool before its first test, and that work queued behind blocked threads still starts at once.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ThreadPoolFloorTests
{
	/// <summary>
	/// Verifies that the assembly fixture ran: the pool creates at least <see cref="ThreadPoolFloor.WORKER_THREADS"/> worker threads without delay.
	/// </summary>
	[Fact]
	public void Floor_WhenTheAssemblyStarted_IsRaised()
	{
		// Arrange
		// Act
		ThreadPool.GetMinThreads(out int workerThreads, out _);

		// Assert
		Assert.True(workerThreads >= ThreadPoolFloor.WORKER_THREADS, $"The pool creates {workerThreads} worker threads without delay.");
	}

	/// <summary>
	/// Verifies what the floor is for: with many times the default minimum of worker threads blocked on a latch, a work item queued behind them still starts at once, because the pool creates a
	/// thread for each of them instead of adding one about every half second. Without the floor this item waits for the blocked ones to be released, or for the pool to catch up, which takes
	/// about a minute on a machine of this size. The blocked threads wait on an operating system event, as the SSH library does (a wait the pool is not told about, so it does not add threads
	/// for it quickly), and use no CPU.
	/// </summary>
	[Fact]
	public async Task Queue_BehindManyBlockedThreads_StillStartsAtOnce()
	{
		// Arrange
		// Every item goes to the global queue (preferLocal: false), which is first in, first out: an item queued from a pool thread would go to the local queue of that thread, which it runs first.
		using ManualResetEvent release = new(false);
		int blocked = Math.Max(Environment.ProcessorCount * 4, 64);
		using CountdownEvent parked = new(blocked);
		for (int index = 0; index < blocked; index++)
		{
			_ = ThreadPool.QueueUserWorkItem<object?>(
				_ =>
				{
					_ = parked.Signal();
					_ = release.WaitOne(TimeSpan.FromSeconds(60));
				},
				null,
				preferLocal: false);
		}

		TaskCompletionSource later = new();
		try
		{
			// Act
			_ = ThreadPool.QueueUserWorkItem<object?>(_ => later.SetResult(), null, preferLocal: false);
			Task finished = await Task.WhenAny(later.Task, Task.Delay(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));

			// Assert
			Assert.Same(later.Task, finished);
		}
		finally
		{
			release.Set();
			_ = parked.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
		}
	}
}
