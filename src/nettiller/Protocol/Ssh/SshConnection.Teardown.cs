// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Channels;
using GoldBull.Ssh.Models;

namespace GoldBull.NetTiller.Protocol.Ssh;

internal sealed partial class SshConnection
{
	/// <summary>Starts the teardown and returns at once.</summary>
	/// <remarks>Idempotent, never blocks, never throws.</remarks>
	internal void Abort() => _ = StartTeardown();

	/// <summary>Logs, once, that the connection failed, and starts the teardown.</summary>
	/// <param name="reason">The failure. Only its type name is logged: its message may carry text from the device.</param>
	/// <remarks>
	/// Nothing is logged when the teardown has already started, because a failure seen then is a consequence of the close and not a loss. Idempotent, never blocks, never throws.
	/// </remarks>
	internal void Abort(Exception reason)
	{
		ArgumentNullException.ThrowIfNull(reason);

		if (!IsClosing && Interlocked.Exchange(ref _lossReported, 1) == 0)
		{
			string kind = reason.GetType().Name;
			SshLog.ConnectionLost(Logger, Host, Port, kind);
			_ = _lost.TrySetResult();
		}

		Abort();
	}

	/// <summary>Tears the connection down and waits for it, bounded by the close limit.</summary>
	/// <returns>A <see cref="ValueTask"/> that completes when the teardown finished or was abandoned after the close limit.</returns>
	/// <remarks>Idempotent and never throws. An abandoned teardown is reported once (log and callback of the request), and both connections are then dropped without a farewell.</remarks>
	public ValueTask DisposeAsync()
	{
		Task teardown = StartTeardown();
		Task? disposal = Volatile.Read(ref _disposeTask);
		if (disposal is null)
		{
			TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
			disposal = Interlocked.CompareExchange(ref _disposeTask, completion.Task, null);
			if (disposal is null)
			{
				disposal = completion.Task;
				_ = WaitForTeardownAsync(teardown, completion);
			}
		}

		return new ValueTask(disposal);
	}

	// Watches the connection until it ends, however it does.
	private void Watch() =>
		_ = Client.Closed.ContinueWith(
			static (_, state) => ((SshConnection)state!).OnEnded(),
			this,
			CancellationToken.None,
			TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default);

	private void OnEnded()
	{
		SshDisconnect? end = (Client as ISshDroppableConnection)?.Disconnection;
		// A close on purpose, by this side or by an orderly disconnect of the server, is no loss.
		if (IsClosing || end is { Reason: SshDisconnectReason.ByApplication })
		{
			return;
		}

		Abort(new SshDisconnectedException("The connection was lost.") { DisconnectReason = end?.Reason });
	}

	private async Task WaitForTeardownAsync(Task teardown, TaskCompletionSource completion)
	{
		try
		{
			bool finished = await Closer.RunAsync(() => teardown).ConfigureAwait(false);
			if (!finished)
			{
				Drop(Client, _jump);
			}
		}
		finally
		{
			_ = completion.TrySetResult();
		}
	}

	private Task StartTeardown()
	{
		IDisposable[] resources;
		TaskCompletionSource completion;
		lock (_gate)
		{
			if (_teardown is not null)
			{
				return _teardown;
			}

			Volatile.Write(ref _closing, 1);
			resources = [.. _resources];
			completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			_teardown = completion.Task;
		}

		// On the pool: the caller may be a continuation of the library, and closing may have to wait for the device.
		_ = Task.Run(() => TearDownAsync(resources, completion, CancellationToken.None), CancellationToken.None);
		return completion.Task;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "Releasing must never throw: every resource is released even when an earlier one fails, and the failures carry no information the caller can act on.")]
	private async Task TearDownAsync(IDisposable[] resources, TaskCompletionSource completion, CancellationToken cancellationToken = default)
	{
		try
		{
			await _stop.CancelAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
			foreach (IDisposable resource in resources)
			{
				try
				{
					resource.Dispose();
				}
				catch (Exception ex) when (ex is not OutOfMemoryException)
				{
					_ = ex;
				}
			}

			await CloseAsync(Client, _jump, cancellationToken).ConfigureAwait(false);
			_stop.Dispose();
		}
		finally
		{
			_ = completion.TrySetResult();
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "Closing must never throw: the second connection is closed even when the first fails.")]
	private static async Task CloseAsync(ISshConnection? client, ISshConnection? jump, CancellationToken cancellationToken = default)
	{
		foreach (ISshConnection? connection in (ISshConnection?[])[client, jump])
		{
			try
			{
				if (connection is not null)
				{
					await connection.DisposeAsync().AsTask().WaitAsync(cancellationToken).ConfigureAwait(false);
				}
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				_ = ex;
			}
		}
	}

	// Gives up on a close that did not finish: both carriers are closed without telling the peer, which also ends the waits of the close.
	private static void Drop(ISshConnection? client, ISshConnection? jump)
	{
		foreach (ISshConnection? connection in (ISshConnection?[])[client, jump])
		{
			if (connection is ISshDroppableConnection droppable)
			{
				SshTaskObserver.ObserveFailure(droppable.DropAsync().AsTask());
			}
		}
	}
}
