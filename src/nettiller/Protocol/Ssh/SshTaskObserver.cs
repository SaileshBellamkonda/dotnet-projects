// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Observes the outcome of work that was started on the thread pool and that nobody waits for any more.
/// </summary>
/// <remarks>
/// A blocking call of the SSH library runs on the thread pool so that the caller never blocks and can give up on it; when the caller gives up (cancellation, timeout) the call keeps running
/// until the teardown of the connection frees it. Whatever it throws then must not surface as an unobserved task exception.
/// </remarks>
internal static class SshTaskObserver
{
	/// <summary>Reads the exception of a task, if it faults, so that nobody has to await it.</summary>
	/// <param name="task">The task, which may still be running.</param>
	internal static void ObserveFailure(Task task)
	{
		ArgumentNullException.ThrowIfNull(task);

		_ = task.ContinueWith(static finished => _ = finished.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
	}
}
