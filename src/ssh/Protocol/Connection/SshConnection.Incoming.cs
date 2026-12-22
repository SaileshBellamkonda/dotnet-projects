// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Protocol.Packets;
using GoldBull.Ssh.Protocol.Transport;

namespace GoldBull.Ssh.Protocol.Connection;

// What arrives. Nothing here waits for a write: a peer that is writing too reads only while this side does.
// Specification: RFC 4254 sections 4 and 5; RFC 4252 section 5.3.
public sealed partial class SshConnection
{
	private TaskCompletionSource _room = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private long _buffered;

	/// <summary>Counts what the channels hold unread. The caller holds the lock.</summary>
	internal void Buffered(long change)
	{
		_buffered += change;

		if (change < 0)
		{
			_room.TrySetResult();
			_room = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Nothing observes this task, so whatever stops it ends the connection.")]
	private async Task ReceiveAsync()
	{
		try
		{
			while (true)
			{
				SshMessage message;

				try
				{
					message = await _transport.ReceiveAsync().ConfigureAwait(false);
				}
				catch (SshDisconnectedException exception)
				{
					// The transport has ended and needs no disconnect.
					End(exception);

					return;
				}

				Dispatch(message);
				await WaitForRoomAsync().ConfigureAwait(false);
			}
		}
		catch (Exception exception)
		{
			await FailAsync(exception).ConfigureAwait(false);
		}
	}

	// Without flow control nothing but this side's reading holds the peer back.
	private async ValueTask WaitForRoomAsync()
	{
		while (!_transport.Closed.IsCompleted)
		{
			Task room;

			lock (Gate)
			{
				if (IsFlowControlled || _buffered <= _bufferBudget || _end is not null)
				{
					return;
				}

				room = _room.Task;
			}

			await Task.WhenAny(room, _transport.Closed).ConfigureAwait(false);
		}
	}

	private void Dispatch(SshMessage message)
	{
		ReadOnlySpan<byte> body = message.Body.Span;
		SshDataReader reader = new(body);

		lock (Gate)
		{
			if (_end is not null)
			{
				return;
			}

			switch (message.Number)
			{
				case SshMessageNumbers.GLOBAL_REQUEST:
					ReceiveGlobalRequest(ref reader);
					break;
				case SshMessageNumbers.REQUEST_SUCCESS:
					NextGlobalReply().TrySetResult(new SshRequestReply(true, body.ToArray()));
					break;
				case SshMessageNumbers.REQUEST_FAILURE:
					NextGlobalReply().TrySetResult(new SshRequestReply(false, default));
					break;
				case SshMessageNumbers.CHANNEL_OPEN:
					ReceiveOpen(ref reader, body);
					break;
				case >= SshMessageNumbers.CHANNEL_OPEN_CONFIRMATION and <= SshMessageNumbers.CHANNEL_FAILURE:
					ReceiveForChannel(message.Number, ref reader, body);
					break;
				case SshMessageNumbers.USERAUTH_REQUEST when IsServer:
					// RFC 4252 section 5.3: further requests after success are silently ignored.
					break;
				default:
					throw SshTransport.Violation($"Message {message.Number} is not expected now.");
			}
		}
	}

	// The caller holds the lock. A request with no handler fails.
	private void ReceiveGlobalRequest(ref SshDataReader reader)
	{
		reader.ReadString();

		if (reader.ReadBoolean())
		{
			Reply(SshMessageNumbers.REQUEST_FAILURE, []);
		}
	}

	private TaskCompletionSource<SshRequestReply> NextGlobalReply() =>
		_globalReplies.TryDequeue(out TaskCompletionSource<SshRequestReply>? reply)
			? reply
			: throw SshTransport.Violation("A global reply came with no request outstanding.");

	// The caller holds the lock.
	private void ReceiveForChannel(byte number, ref SshDataReader reader, ReadOnlySpan<byte> body)
	{
		uint recipient = reader.ReadUInt32();
		bool answersOpen = number is SshMessageNumbers.CHANNEL_OPEN_CONFIRMATION or SshMessageNumbers.CHANNEL_OPEN_FAILURE;

		if (!_channels.TryGetValue(recipient, out SshChannel? channel) || channel.IsOpening != answersOpen)
		{
			throw SshTransport.Violation($"Message {number} names a channel that cannot take it.");
		}

		switch (number)
		{
			case SshMessageNumbers.CHANNEL_OPEN_CONFIRMATION:
				uint sender = reader.ReadUInt32();
				uint window = reader.ReadUInt32();
				uint maximumPacket = reader.ReadUInt32();
				LatchFlowControl();
				channel.Confirm(sender, window, maximumPacket, body[^reader.Remaining..]);
				break;
			case SshMessageNumbers.CHANNEL_OPEN_FAILURE:
				SshChannelOpenFailureReason reason = (SshChannelOpenFailureReason)reader.ReadUInt32();
				string description = Encoding.UTF8.GetString(reader.ReadString());
				_channels.Remove(recipient);
				channel.Refuse(new SshChannelOpenException("The peer refused the channel.") { FailureReason = reason, Description = description });
				break;
			case SshMessageNumbers.CHANNEL_WINDOW_ADJUST:
				channel.ReceiveWindowAdjust(reader.ReadUInt32());
				break;
			case SshMessageNumbers.CHANNEL_DATA:
				channel.ReceiveData(null, reader.ReadString());
				break;
			case SshMessageNumbers.CHANNEL_EXTENDED_DATA:
				uint dataType = reader.ReadUInt32();
				channel.ReceiveData(dataType, reader.ReadString());
				break;
			case SshMessageNumbers.CHANNEL_EOF:
				channel.ReceiveEof();
				break;
			case SshMessageNumbers.CHANNEL_CLOSE:
				// RFC 4254 section 5.3: closed both ways, so the number is free.
				_channels.Remove(recipient);
				channel.ReceiveClose();
				break;
			case SshMessageNumbers.CHANNEL_REQUEST:
				channel.ReceiveRequest(ref reader);
				break;
			default:
				channel.ReceiveReply(number == SshMessageNumbers.CHANNEL_SUCCESS);
				break;
		}
	}
}
