// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Shared;

/// <summary>
/// Runs work on several threads that start together and gives each test a bounded wait: a deadlock in the code under test fails the
/// test instead of hanging the run.
/// </summary>
internal static class ThreadRunner
{
	/// <summary>The longest a test waits for its threads.</summary>
	internal static readonly TimeSpan TIMEOUT = TimeSpan.FromSeconds(60);

	/// <summary>Runs the work on <paramref name="count"/> threads that start at the same moment and waits for all of them.</summary>
	/// <param name="count">The number of threads.</param>
	/// <param name="work">The work, called with the index of its thread; an exception it throws fails the test.</param>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Failures of the worker threads are collected and reported by the calling test.")]
	internal static void Run(int count, Action<int> work)
	{
		ArgumentNullException.ThrowIfNull(work);
		ConcurrentBag<string> failures = [];
		using Barrier barrier = new(count);
		Thread[] threads = new Thread[count];
		for (int t = 0; t < count; t++)
		{
			int index = t;
			threads[t] = new Thread(() =>
			{
				try
				{
					barrier.SignalAndWait(TIMEOUT);
					work(index);
				}
				catch (Exception exception)
				{
					failures.Add(exception.ToString());
				}
			})
			{
				IsBackground = true,
			};
			threads[t].Start();
		}

		foreach (Thread thread in threads)
		{
			Assert.True(thread.Join(TIMEOUT), "A thread did not finish in time.");
		}

		Assert.Empty(failures);
	}
}
