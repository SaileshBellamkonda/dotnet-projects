// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils.Processes;

/// <summary>Writes to and closes the pipes of a program that <see cref="ProcessRunner"/> runs.</summary>
internal static class ProcessPipe
{
	/// <summary>Writes the input to the program and closes the pipe.</summary>
	/// <param name="standardInput">The pipe, which is disposed.</param>
	/// <param name="input">The input, or <see langword="null"/> for none.</param>
	/// <param name="abandon">Canceled to give the pipe up.</param>
	/// <returns>A <see cref="Task"/> that completes when nothing more is waited for.</returns>
	public static async Task FeedAsync(Stream standardInput, byte[]? input, CancellationToken abandon)
	{
		Task? writing = null;
		try
		{
			try
			{
				if (input is not null)
				{
					writing = WriteAsync(standardInput, input, abandon);
					await writing.WaitAsync(abandon).ConfigureAwait(false);
				}
			}
			finally
			{
				await CloseAsync(standardInput, writing).ConfigureAwait(false);
			}
		}
		catch (IOException)
		{
			// The program ended, or closed its input, without reading all of it.
		}
		catch (OperationCanceledException) when (abandon.IsCancellationRequested)
		{
			// A child still holds the input and does not read it.
		}

		static async Task WriteAsync(Stream pipe, byte[] bytes, CancellationToken cancellationToken)
		{
			await pipe.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
			await pipe.FlushAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	/// <summary>Closes a pipe without waiting for a read or write that is still pending on it.</summary>
	/// <param name="pipe">The pipe.</param>
	/// <param name="pending">The last read or write of the pipe, or <see langword="null"/> when there was none.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the pipe is closed, or at once when its closing has to wait.</returns>
	/// <remarks>
	/// On Windows the pipe of a program is a buffered file stream over a synchronous handle: a pending read or write does
	/// not observe a token, and disposing the stream waits for it, for as long as another process holds the other end. Such
	/// a pipe is closed once the operation ends.
	/// </remarks>
	public static ValueTask CloseAsync(Stream pipe, Task? pending)
	{
		if (pending is null || pending.IsCompleted)
		{
			// An operation that failed after it was given up has nobody else to observe it.
			_ = pending?.Exception;
			return pipe.DisposeAsync();
		}

		_ = pending.ContinueWith(
			static (ended, state) =>
			{
				_ = ended.Exception;
				try
				{
					((Stream)state!).Dispose();
				}
				catch (IOException)
				{
					// What was still buffered has no reader left.
				}
			},
			pipe,
			CancellationToken.None,
			TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default);
		return ValueTask.CompletedTask;
	}
}
