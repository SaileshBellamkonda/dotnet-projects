// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Threading.Channels;

using GoldBull.Ssh.Protocol.Transport;

namespace GoldBull.Ssh.Protocol.Connection;

// What goes out. One task writes, in the order things were queued, so that each channel's messages stay in order and
// no caller that holds the lock ever waits for the carrier.
// Specification: RFC 4254 sections 4 and 5.
public sealed partial class SshConnection
{
	// What the peer's messages can make this side queue while the peer does not take it.
	private const int MAXIMUM_QUEUED_REPLIES = 4096;

	// A caller's data waits for its turn before more is queued, so the queue is bounded by the callers and the replies.
	private readonly Channel<Outbound> _outbound = Channel.CreateUnbounded<Outbound>(new UnboundedChannelOptions { SingleReader = true });
	private int _queuedReplies;

	/// <summary>Queues a message of a caller whose sending nobody waits for. The caller holds the lock.</summary>
	internal void Post(byte number, byte[] body) => _outbound.Writer.TryWrite(new Outbound(number, body, null, IsReply: false));

	/// <summary>Queues a message of a caller. The caller holds the lock.</summary>
	/// <returns>A task that completes when the message has been accepted for sending.</returns>
	internal Task Send(byte number, byte[] body)
	{
		TaskCompletionSource sent = new(TaskCreationOptions.RunContinuationsAsynchronously);

		if (!_outbound.Writer.TryWrite(new Outbound(number, body, sent, IsReply: false)))
		{
			sent.TrySetException(Ended(_end!));
		}

		return sent.Task;
	}

	/// <summary>Queues a message that answers the peer. The caller holds the lock.</summary>
	internal void Reply(byte number, byte[] body)
	{
		int queued = Interlocked.Increment(ref _queuedReplies);

		if (queued > MAXIMUM_QUEUED_REPLIES)
		{
			// Once, and not from here: the caller holds the lock and may be a reading consumer.
			if (queued == MAXIMUM_QUEUED_REPLIES + 1)
			{
				_ = Task.Run(() => FailAsync(SshTransport.Violation("The peer does not take what it is sent.")).AsTask());
			}

			return;
		}

		_outbound.Writer.TryWrite(new Outbound(number, body, null, IsReply: true));
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Nothing observes this task, so whatever stops it ends the connection.")]
	private async Task WriteAsync()
	{
		await foreach (Outbound message in _outbound.Reader.ReadAllAsync().ConfigureAwait(false))
		{
			if (message.IsReply)
			{
				Interlocked.Decrement(ref _queuedReplies);
			}

			SshDisconnectedException? end = Volatile.Read(ref _end);

			// Nothing queued is sent once the connection has ended.
			if (end is not null)
			{
				message.Sent?.TrySetException(Ended(end));

				continue;
			}

			try
			{
				await _transport.SendAsync(new SshMessage(message.Number, message.Body)).ConfigureAwait(false);
				message.Sent?.TrySetResult();
			}
			catch (SshDisconnectedException exception)
			{
				// The receiving learns of the end too, and delivers first what arrived before it.
				message.Sent?.TrySetException(Ended(exception));
			}
			catch (Exception exception)
			{
				await FailAsync(exception).ConfigureAwait(false);
				message.Sent?.TrySetException(Ended(_end!));
			}
		}
	}

	private readonly record struct Outbound(byte Number, byte[] Body, TaskCompletionSource? Sent, bool IsReply);
}
