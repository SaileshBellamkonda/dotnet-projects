// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Threading.Channels;

using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation.Remote;

// What the monitor sends of its own accord, and the streams and listeners that are known by what it said. Both are taken
// where the channel is read, so that nothing for one arrives before it is known.
// Specification: none (GoldBull design).
internal sealed partial class SshRemoteAuthority
{
	private readonly ConcurrentDictionary<uint, SshRemoteStream> _streams = new();
	private readonly ConcurrentDictionary<uint, Channel<SshMonitorIncoming>> _listeners = new();
	private readonly ConcurrentDictionary<uint, TaskCompletionSource<SshMonitorSessionExit?>> _exits = new();

	private void Register(SshMonitorMessage reply)
	{
		switch (reply)
		{
			case SshMonitorOpened opened:
				_streams[opened.Id] = Stream(opened.Id);
				break;
			// Before anything of the session is read, so that nothing of it is lost.
			case SshMonitorResumable resumable:
				_streams[resumable.SessionId] = Stream(resumable.SessionId, acknowledged: true);
				_ = _exits.GetOrAdd(resumable.SessionId, static _ => Exit());
				break;
			case SshMonitorAttached attached:
				_streams[attached.SessionId] = Stream(attached.SessionId, acknowledged: true);
				_ = _exits.GetOrAdd(attached.SessionId, static _ => Exit());
				break;
			case SshMonitorListening listening:
				_listeners[listening.ListenerId] = Channel.CreateUnbounded<SshMonitorIncoming>();
				break;
			default:
				break;
		}
	}

	private SshRemoteStream Stream(uint id, bool acknowledged = false) => new(id, _link.PostAsync, acknowledged);

	private ValueTask TakeAsync(SshMonitorMessage message, CancellationToken cancellationToken)
	{
		switch (message)
		{
			case SshMonitorData data when _streams.TryGetValue(data.StreamId, out SshRemoteStream? stream):
				stream.Deliver(data);
				break;
			case SshMonitorCredit credit when _streams.TryGetValue(credit.StreamId, out SshRemoteStream? stream):
				stream.Grant(credit.Bytes);
				break;
			case SshMonitorClose close when _streams.TryGetValue(close.StreamId, out SshRemoteStream? stream):
				if (close.Mode == SshMonitorCloseMode.CompleteWrites)
				{
					stream.CompleteInput();
				}
				else
				{
					stream.EndByMonitor();
					Exited(close.StreamId, exit: null);
				}

				break;
			case SshMonitorGlobalRequest asked:
				// Started here, so that the requests go to the client in the order they came; not waited for here.
				_ = AnswerAsync(asked, cancellationToken);
				break;
			case SshMonitorSessionExit exit:
				Exited(exit.SessionId, exit);
				break;
			case SshMonitorIncoming incoming:
				_streams[incoming.StreamId] = Stream(incoming.StreamId);

				if (!_listeners.TryGetValue(incoming.ListenerId, out Channel<SshMonitorIncoming>? listener)
					|| !listener.Writer.TryWrite(incoming))
				{
					// Not waited for here, where the channel is read.
					_ = CloseStreamAsync(incoming.StreamId).AsTask();
				}

				break;
			case SshMonitorDisconnect disconnect:
				_told = ((SshDisconnectReason)disconnect.Reason, disconnect.Description);
				// Not waited for here, where the channel is read.
				_disconnecting = DisconnectAsync((SshDisconnectReason)disconnect.Reason, disconnect.Description);
				_link.Abort();
				break;
			default:
				// For a stream that is gone.
				message.Erase();
				break;
		}

		return ValueTask.CompletedTask;
	}

	// An answer and the disconnect behind it arrive in order, but the answer is written to the client elsewhere.
	private async Task DisconnectAsync(SshDisconnectReason reason, string description)
	{
		await AnsweredAsync().ConfigureAwait(false);
		Disconnected?.Invoke(reason, description);
	}

	// A client that takes nothing does not hold the end of the connection for long.
	private Task AnsweredAsync() => _answered.IsCompleted
		? Task.CompletedTask
		: _answered.WaitAsync(AnswerTime).ContinueWith(static _ => { }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "However the request fails, the monitor is told that it did.")]
	private async Task AnswerAsync(SshMonitorGlobalRequest asked, CancellationToken cancellationToken)
	{
		SshMonitorGlobalReply answer = new() { RequestId = asked.RequestId };

		try
		{
			if (Requested is { } send)
			{
				SshRequestReply reply = await send(new SshRequest(asked.Name, asked.Data, asked.WantReply), cancellationToken).ConfigureAwait(false);

				if (reply.Data.Length <= SshMonitorMaximum.ROUND)
				{
					answer.Outcome = (byte)SshMonitorGlobalOutcome.Answered;
					answer.Succeeded = reply.Succeeded;
					answer.Data = reply.Data.ToArray();
				}
			}
		}
		catch (ArgumentException)
		{
			answer.Outcome = (byte)SshMonitorGlobalOutcome.TooLarge;
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// The connection ended.
		}

		try
		{
			await _link.PostAsync(answer, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is IOException or ObjectDisposedException or OperationCanceledException)
		{
			// Nobody is left to tell.
		}
		finally
		{
			answer.Erase();
		}
	}

	/// <summary>Tells the monitor of something this process measured; it does not wait and does not throw.</summary>
	public void Measured(SshMonitorSpan span) => _ = PostQuietlyAsync(span);

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A measurement that cannot be sent is left out.")]
	private async Task PostQuietlyAsync(SshMonitorMessage message)
	{
		try
		{
			await _link.PostAsync(message, CancellationToken.None).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// The connection is ending.
		}
	}

	private void Exited(uint id, SshMonitorSessionExit? exit)
	{
		if (_exits.TryGetValue(id, out TaskCompletionSource<SshMonitorSessionExit?>? waiting))
		{
			_ = waiting.TrySetResult(exit);
		}
	}

	private ValueTask CloseStreamAsync(uint id) => _streams.TryRemove(id, out SshRemoteStream? stream) ? stream.CloseAsync() : ValueTask.CompletedTask;

	private void EndStreams()
	{
		foreach (SshRemoteStream stream in _streams.Values)
		{
			stream.EndByMonitor();
		}

		foreach (TaskCompletionSource<SshMonitorSessionExit?> exit in _exits.Values)
		{
			_ = exit.TrySetResult(null);
		}

		foreach (Channel<SshMonitorIncoming> listener in _listeners.Values)
		{
			_ = listener.Writer.TryComplete();
		}
	}
}
