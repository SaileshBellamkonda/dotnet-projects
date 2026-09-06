// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <content>
/// What a close does when an operation is still running: it waits for the operation, cancels it, and decides what the connection is fit for afterwards.
/// </content>
public sealed partial class DeviceSession
{
	// The share of the close timeout the running operation gets to finish by itself, and the share it gets, after being cancelled, to let go of the connection.
	// What is left (at least four tenths) goes to the cleanup, so the three phases together never exceed one timeout.
	private const int DRAIN_DIVISOR = 2;

	private const int GRACE_DIVISOR = 10;

	/// <summary>What a close found out about the operation that was running when it started.</summary>
	private enum OperationHandover
	{
		/// <summary>No operation was running, or it ended by itself in time: the connection is quiet and the session is as it was.</summary>
		Quiet,

		/// <summary>The operation was cancelled by the close and let go of the connection: the engine may hold half of a reply, and the shell is not known.</summary>
		Interrupted,

		/// <summary>The operation did not let go of the connection even when it was cancelled: nothing may be read or written.</summary>
		Stuck,
	}

	/// <summary>Waits for the running operation to end, cancels it when it does not in time, and waits a little longer for it to let go of the connection.</summary>
	/// <returns>What became of the operation.</returns>
	private async ValueTask<OperationHandover> DrainOperationAsync()
	{
		Task ended = _state.OperationEnded;
		TimeSpan limit = _closer.Limit;

		if (await WaitForAsync(ended, limit / DRAIN_DIVISOR).ConfigureAwait(false))
		{
			return OperationHandover.Quiet;
		}

		// The operation was interrupted, so the engine can no longer vouch for the shell. The mark comes first: the operation fails with the cancellation, and the close decides from the mark.
		// The callbacks that the transport registered on the token run on the thread pool and are not waited for, so a callback that blocks cannot hold the close beyond its bound.
		_ = _state.Poison();
		_cancelling = Task.Run(CancelOperation, CancellationToken.None);

		return await WaitForAsync(ended, limit / GRACE_DIVISOR).ConfigureAwait(false) ? OperationHandover.Interrupted : OperationHandover.Stuck;
	}

	/// <summary>Cancels the token that every operation of the session observes.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Disposal must never throw: a callback of the cancellation that fails is logged and ignored.")]
	private void CancelOperation()
	{
		try
		{
			_closing.Cancel();
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			NetTillerLog.IgnoredFailure(_logger, ex, DeviceType);
		}
	}

	/// <summary>Waits for a task that never fails, at most for a time measured on the clock of the session.</summary>
	/// <param name="task">The task.</param>
	/// <param name="limit">The longest wait.</param>
	/// <returns><see langword="true"/> when the task completed in time.</returns>
	private async ValueTask<bool> WaitForAsync(Task task, TimeSpan limit)
	{
		if (task.IsCompleted)
		{
			return true;
		}

		try
		{
			await task.WaitAsync(limit, _context.TimeProvider).ConfigureAwait(false);
			return true;
		}
		catch (TimeoutException)
		{
			// The task may have completed in the instant between the timer firing and this handler running.
			return task.IsCompleted;
		}
	}

	/// <summary>Finds the prompt again after an operation was interrupted, before the cleanup of the driver runs.</summary>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>A task that completes when the device showed a prompt.</returns>
	/// <remarks>The interrupted operation left half of a reply in the engine and a prompt in the state of the session that is not where the shell is: the text is dropped, Enter is sent, and the prompt that comes back is read.</remarks>
	private async ValueTask FindPromptAfterInterruptionAsync(CancellationToken cancellationToken)
	{
		_context.ForgetPrompt();
		_ = await _context.FindPromptAsync(clear: true, rebase: false, cancellationToken).ConfigureAwait(false);
	}
}
