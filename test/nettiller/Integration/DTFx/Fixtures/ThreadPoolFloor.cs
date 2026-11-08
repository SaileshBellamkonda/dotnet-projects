// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// Raises the number of worker threads the thread pool creates at once, for the whole test process. The suite runs one host per core of the machine at the same time (a host is an
/// ASP.NET Core server, a worker, a client and its devices). Above its minimum the pool adds a thread only about every half second, and on a many-core machine the burst at the start of a
/// run left up to about 650 work items queued for up to 10 s while a dedicated thread kept time and the CPU stayed below 51 %: the pool threads were waiting for something other than the CPU,
/// which is consistent with the synchronous waits of the SSH library of the clients on pool threads while the scripted server needs a pool thread to answer (not proven). In one such run
/// an activity took 17 s against a 15 s lock. The pool creates threads only when work waits, so a high floor costs nothing when it is not needed.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit creates an assembly fixture through its public constructor, which forces the type to be public.")]
public sealed class ThreadPoolFloor
{
	/// <summary>The number of worker threads the pool creates without delay.</summary>
	internal const int WORKER_THREADS = 1024;

	/// <summary>Initializes a new instance of the <see cref="ThreadPoolFloor"/> class and raises the floor when it is lower.</summary>
	public ThreadPoolFloor()
	{
		ThreadPool.GetMinThreads(out int workerThreads, out int completionPortThreads);
		if (workerThreads < WORKER_THREADS)
		{
			_ = ThreadPool.SetMinThreads(WORKER_THREADS, completionPortThreads);
		}
	}
}
