// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Providers;

/// <summary>
/// Runs a piece of work on several threads that all start at the same moment, so that a test can race the first use of a lazily built object.
/// </summary>
internal static class ConcurrentRunner
{
	/// <summary>Runs <paramref name="work"/> on <paramref name="threads"/> threads and returns what each returned.</summary>
	/// <typeparam name="T">The type of the result.</typeparam>
	/// <param name="threads">The number of threads.</param>
	/// <param name="work">The work; it receives the index of its thread.</param>
	/// <returns>The results by thread index.</returns>
	/// <exception cref="AggregateException">One or more threads threw; it holds their exceptions.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A thread cannot let an exception escape; every exception is collected and rethrown on the calling thread.")]
	internal static T[] Run<T>(int threads, Func<int, T> work)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(threads, 1);
		ArgumentNullException.ThrowIfNull(work);

		T[] results = new T[threads];
		ConcurrentQueue<Exception> failures = new();
		using ManualResetEventSlim start = new(false);
		List<Thread> running = [];
		for (int i = 0; i < threads; i++)
		{
			int index = i;
			Thread thread = new(() =>
			{
				start.Wait();
				try
				{
					results[index] = work(index);
				}
				catch (Exception exception)
				{
					failures.Enqueue(exception);
				}
			})
			{
				IsBackground = true,
			};
			thread.Start();
			running.Add(thread);
		}

		start.Set();
		foreach (Thread thread in running)
		{
			thread.Join();
		}

		if (!failures.IsEmpty)
		{
			throw new AggregateException(failures);
		}

		return results;
	}
}
