// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Transport;

// Reading: one flow reads the carrier, for the key exchanges too.
// Specification: RFC 4253 sections 6 and 11; draft-ietf-sshm-strict-kex-03 section 3.2.
public sealed partial class SshTransport
{
	private const int REQUIRED_PAYLOAD_SIZE = 32768;

	// The byte limit alone would let a peer queue very many tiny messages, each with its own buffer.
	private const int MAXIMUM_QUEUED_MESSAGES = 4096;

	/// <summary>Reads the next message of the running key exchange, handling what may come between.</summary>
	internal async ValueTask<SshPacket> ReadExchangeMessageAsync()
	{
		while (true)
		{
			SshPacket packet = await ReadPayloadAsync().ConfigureAwait(false);
			byte number = packet.Payload.Span[0];

			// The first strict exchange allows nothing but its own messages and the end of the connection.
			if (_strictFirstExchange
				&& (number is SshMessageNumbers.IGNORE or SshMessageNumbers.UNIMPLEMENTED or SshMessageNumbers.DEBUG || !IsKnown(number)))
			{
				throw Violation($"Message {number} is not part of the first key exchange.");
			}

			if (TryHandleTransportMessage(packet.Payload.Span))
			{
				continue;
			}

			if (!IsKnown(number))
			{
				await SendUnimplementedAsync(packet.SequenceNumber).ConfigureAwait(false);

				continue;
			}

			if (_discardGuessed)
			{
				_discardGuessed = false;

				continue;
			}

			return packet;
		}
	}

	internal static SshDisconnectedException Violation(string message) => new(message) { DisconnectReason = SshDisconnectReason.ProtocolError };

	private static bool IsKnown(byte number) => number is (>= SshMessageNumbers.DISCONNECT and <= SshMessageNumbers.NEWCOMPRESS)
		or SshMessageNumbers.KEXINIT
		or SshMessageNumbers.NEWKEYS
		or (>= SshMessageNumbers.KEY_EXCHANGE_METHOD_FIRST and <= SshMessageNumbers.USERAUTH_BANNER)
		or (>= SshMessageNumbers.AUTHENTICATION_METHOD_FIRST and <= SshMessageNumbers.REQUEST_FAILURE)
		or (>= SshMessageNumbers.CHANNEL_OPEN and <= SshMessageNumbers.CHANNEL_FAILURE);

	/// <summary>Tells whether a message belongs to a layer above the transport.</summary>
	private static bool IsForTheLayersAbove(byte number) => IsKnown(number)
		&& (number is SshMessageNumbers.SERVICE_REQUEST or SshMessageNumbers.SERVICE_ACCEPT || number >= SshMessageNumbers.USERAUTH_REQUEST);

	private async ValueTask<SshPacket> ReadPayloadAsync()
	{
		SshPacket packet = await _reader.ReadAsync(_lifetime.Token).ConfigureAwait(false);

		if (_decompressor is null)
		{
			return packet;
		}

		ArrayBufferWriter<byte> output = new();
		_decompressor.Decompress(packet.Payload.Span, output, Math.Max(REQUIRED_PAYLOAD_SIZE, _options.Limits.MaximumPacketLength));

		return output.WrittenCount > 0 ? packet with { Payload = output.WrittenMemory } : throw Violation("A payload is empty.");
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Nothing observes the reading flow, so whatever stops it ends the connection.")]
	private async Task ReadLoopAsync()
	{
		try
		{
			while (true)
			{
				SshPacket packet = await ReadPayloadAsync().ConfigureAwait(false);

				if (TryHandleTransportMessage(packet.Payload.Span))
				{
					continue;
				}

				byte number = packet.Payload.Span[0];

				if (number == SshMessageNumbers.KEXINIT)
				{
					await ExchangeKeysAsync(packet).ConfigureAwait(false);
				}
				else if (IsForTheLayersAbove(number))
				{
					await DeliverAsync(new SshMessage(number, packet.Payload[1..])).ConfigureAwait(false);
				}
				else if (IsKnown(number))
				{
					throw Violation($"Message {number} is not expected now.");
				}
				else
				{
					await SendUnimplementedAsync(packet.SequenceNumber).ConfigureAwait(false);
				}
			}
		}
		catch (Exception exception)
		{
			// Whatever stops the reading ends the connection; the reason is kept for the callers.
			await EndAsync(exception).ConfigureAwait(false);
		}
		finally
		{
			_reader.Release();
			_decompressor?.Dispose();
			_decompressor = null;
		}
	}

	/// <summary>Handles the transport messages that may come at any time.</summary>
	/// <returns><see langword="true"/> when the message was one of them.</returns>
	/// <exception cref="SshDisconnectedException">Thrown when the peer disconnects.</exception>
	private bool TryHandleTransportMessage(ReadOnlySpan<byte> payload)
	{
		switch (payload[0])
		{
			case SshMessageNumbers.DISCONNECT:
				SshDisconnect disconnect = SshTransportMessages.ParseDisconnect(payload);

				throw new SshDisconnectedException("The peer ended the connection.")
				{
					DisconnectReason = disconnect.Reason,
					Disconnect = disconnect,
				};
			case SshMessageNumbers.IGNORE:
			case SshMessageNumbers.UNIMPLEMENTED:
				return true;
			case SshMessageNumbers.DEBUG:
				Report(payload);

				return true;
			default:
				return false;
		}
	}

	private void Report(ReadOnlySpan<byte> payload)
	{
		SshDataReader reader = new(payload[1..]);
		bool alwaysDisplay = reader.ReadBoolean();
		string text = reader.ReadText();

		if (_options.DebugListener is { } listener && (alwaysDisplay || _options.IncludeOptionalDebugMessages))
		{
			listener(new SshDebugMessage
			{
				AlwaysDisplay = alwaysDisplay,
				LogText = SshPeerText.ForLog(text),
				TerminalText = SshPeerText.ForTerminal(text),
			});
		}
	}

	/// <summary>Queues a message for the layers above, and waits while they are far behind.</summary>
	private async ValueTask DeliverAsync(SshMessage message)
	{
		Interlocked.Add(ref _queuedBytes, message.Body.Length + 1);
		_received.Writer.TryWrite(message);

		while (true)
		{
			TaskCompletionSource drained = new(TaskCreationOptions.RunContinuationsAsynchronously);
			Volatile.Write(ref _drained, drained);

			if (Interlocked.Read(ref _queuedBytes) <= _options.Limits.MaximumQueuedBytes && _received.Reader.Count < MAXIMUM_QUEUED_MESSAGES)
			{
				return;
			}

			await drained.Task.WaitAsync(_lifetime.Token).ConfigureAwait(false);
		}
	}

	private async ValueTask SendUnimplementedAsync(uint sequenceNumber)
	{
		await _sending.WaitAsync(_lifetime.Token).ConfigureAwait(false);

		try
		{
			await WriteAsync(SshTransportMessages.Unimplemented(sequenceNumber)).ConfigureAwait(false);
		}
		finally
		{
			_sending.Release();
		}
	}
}
