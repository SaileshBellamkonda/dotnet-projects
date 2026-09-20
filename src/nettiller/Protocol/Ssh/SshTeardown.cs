// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Runs the disposal of a connection's resources on a thread that is allowed to block.
/// </summary>
/// <remarks>
/// <para>
/// Disposing the client of the SSH library ends in a wait without a timeout for its message-loop thread, so a disposal that gets stuck leaks the thread that runs it. That thread must therefore be
/// one of its own: a thread-pool thread lost to a stuck disposal would starve every other operation of the process, one thread per stuck close. The thread is a background thread, named
/// <c>nt-ssh-close</c>, and exists only for the length of the disposal.
/// </para>
/// </remarks>
internal static class SshTeardown
{
	/// <summary>The name of the thread that runs a teardown.</summary>
	internal const string THREAD_NAME = "nt-ssh-close";

	/// <summary>Starts disposing a sequence of resources, in order, on a thread of its own.</summary>
	/// <param name="sequence">The resources to dispose.</param>
	/// <param name="thread">The thread that runs the disposal, or <see langword="null"/> when no thread could be started and the thread pool runs it.</param>
	/// <returns>A task that completes when every resource was disposed (a resource that throws does not stop the ones after it). It never faults.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "Starting the teardown must never throw; if no thread can be started the disposal runs on a pool thread instead.")]
	internal static Task Start(DisposalSequence sequence, out Thread? thread)
	{
		ArgumentNullException.ThrowIfNull(sequence);

		TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);

		void Run()
		{
			try
			{
				sequence.DisposeInOrder();
			}
			finally
			{
				_ = completion.TrySetResult();
			}
		}

		Thread worker = new(Run)
		{
			IsBackground = true,
			Name = THREAD_NAME,
		};

		try
		{
			worker.Start();
			thread = worker;
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			thread = null;
			_ = Task.Run(Run, CancellationToken.None);
		}

		return completion.Task;
	}
}
