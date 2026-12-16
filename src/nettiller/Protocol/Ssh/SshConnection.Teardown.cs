// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using Renci.SshNet;

namespace GoldBull.NetTiller.Protocol.Ssh;

internal sealed partial class SshConnection
{
	/// <summary>Starts the teardown on a thread of its own and returns at once.</summary>
	/// <remarks>Idempotent, never blocks, never throws; safe to call from the library's message-loop thread.</remarks>
	internal void Abort() => _ = StartTeardown();

	/// <summary>Logs, once, that the connection failed, and starts the teardown on a thread of its own.</summary>
	/// <param name="reason">The failure the library reported. Only its type name is logged: its message may carry text from the device.</param>
	/// <remarks>
	/// Nothing is logged when the teardown has already started, because a failure the library reports then is a consequence of the close and not a loss. Idempotent, never blocks, never throws; safe to call
	/// from the library's message-loop thread.
	/// </remarks>
	internal void Abort(Exception reason)
	{
		ArgumentNullException.ThrowIfNull(reason);

		if (!IsClosing && Interlocked.Exchange(ref _lossReported, 1) == 0)
		{
			string kind = reason.GetType().Name;
			SshLog.ConnectionLost(Logger, Host, Port, kind);
		}

		Abort();
	}

	/// <summary>Tears the connection down and waits for it, bounded by the close limit.</summary>
	/// <returns>A <see cref="ValueTask"/> that completes when the teardown finished or was abandoned after the close limit.</returns>
	/// <remarks>
	/// Idempotent and never throws. An abandoned teardown is reported once (log and callback of the request); the resources it never reached are disposed from other threads, so a
	/// blocked library call leaks its threads but not the device connection.
	/// </remarks>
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

	private async Task WaitForTeardownAsync(Task teardown, TaskCompletionSource completion)
	{
		try
		{
			bool finished = await Closer.RunAsync(() => teardown).ConfigureAwait(false);
			if (!finished)
			{
				_ = _sequence?.ForceCloseRemaining(Closer);
			}
		}
		finally
		{
			_ = completion.TrySetResult();
		}
	}

	private bool TryAdd(IDisposable resource, List<IDisposable> list)
	{
		ArgumentNullException.ThrowIfNull(resource);

		lock (_gate)
		{
			if (_teardown is not null)
			{
				return false;
			}

			list.Add(resource);
			return true;
		}
	}

	private Task StartTeardown()
	{
		lock (_gate)
		{
			if (_teardown is not null)
			{
				return _teardown;
			}

			Volatile.Write(ref _closing, 1);

			// The loopback sockets of forwarded channels (they must close before the client waits for them), then the client, then the shell stream and every registered channel, then the
			// forwarded port, the bastion and the authentication contexts (see the remarks of the type).
			List<IDisposable?> order = [.. _beforeClient, Client, Shell, .. _resources];
			order.AddRange(_tunnel?.Resources() ?? []);
			order.Add(_deviceContext);
			order.Add(_tunnel?.Context);
			DisposalSequence sequence = new(order.Where(static resource => resource is not null));
			_sequence = sequence;
			_teardown = SshTeardown.Start(sequence, out Thread? thread);
			CloseThread = thread;
			return _teardown;
		}
	}
}
