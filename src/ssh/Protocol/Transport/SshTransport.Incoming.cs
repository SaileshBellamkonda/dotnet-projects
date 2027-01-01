// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;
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

	// Only the reading flow counts these.
	private int _ignoredBeforeAuthentication;
	private long _handshakeBytes;

	/// <summary>Reads the next message of the running key exchange, handling what may come between.</summary>
	/// <param name="expectsKexInit">Whether the peer's KEXINIT is the message that is waited for.</param>
	internal async ValueTask<SshPacket> ReadExchangeMessageAsync(bool expectsKexInit = false)
	{
		while (true)
		{
			SshPacket packet = await ReadPayloadAsync().ConfigureAwait(false);
			byte number = packet.Payload.Span[0];

			// The first strict exchange allows nothing but its own messages and the end of the connection.
			// Gaps TRN-G22, TRN-G25.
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
				AnswerUnimplemented(packet.SequenceNumber);

				continue;
			}

			// The client owes this from before the exchange, and a transport message may come at any time.
			if (number == SshMessageNumbers.NEWCOMPRESS)
			{
				ReceiveNewCompress();

				continue;
			}

			// RFC 4253 section 7.1: after its KEXINIT the peer sends nothing for the layers above and no second one.
			if (number == SshMessageNumbers.EXT_INFO
				|| IsForTheLayersAbove(number)
				|| (number == SshMessageNumbers.KEXINIT && !expectsKexInit))
			{
				throw Violation($"Message {number} is not expected during a key exchange.");
			}

			if (number is >= SshMessageNumbers.KEY_EXCHANGE_METHOD_FIRST and <= SshMessageNumbers.KEY_EXCHANGE_METHOD_LAST)
			{
				CountHandshake(packet.Payload.Length);
			}

			// Gap TRN-G23.
			if (_discardGuessed)
			{
				_discardGuessed = false;

				continue;
			}

			return packet;
		}
	}

	// Gaps TRN-G24, TRN-G43.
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
		_receivedUsage?.Add(1, _reader.LastPacketLength);
		Interlocked.Add(ref _sinceExchange, packet.Payload.Length);
		StartDelayedDecompression();

		if (_decompressor is null)
		{
			return packet;
		}

		ArrayBufferWriter<byte> output = new();
		// Gap TRN-G8.
		_decompressor.Decompress(packet.Payload.Span, output, Math.Max(REQUIRED_PAYLOAD_SIZE, _options.Limits.MaximumPacketLength));

		return output.WrittenCount > 0 ? packet with { Payload = output.WrittenMemory } : throw Violation("A payload is empty.");
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Nothing observes the reading flow, so whatever stops it ends the connection.")]
	private async Task ReadLoopAsync()
	{
		ReadingFlow.Value = this;

		try
		{
			while (true)
			{
				SshPacket packet = await ReadPayloadAsync().ConfigureAwait(false);
				StartDueExchangeForReceived();
				LeaveExtensionPosition(packet.Payload.Span[0]);

				if (!TryHandleTransportMessage(packet.Payload.Span))
				{
					await DispatchAsync(packet).ConfigureAwait(false);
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

	private async ValueTask DispatchAsync(SshPacket packet)
	{
		byte number = packet.Payload.Span[0];

		if (number == SshMessageNumbers.EXT_INFO)
		{
			ReceiveExtensionInfo(packet.Payload.Span);

			return;
		}

		if (number == SshMessageNumbers.KEXINIT)
		{
			LimitPeerExchange();
			await ExchangeKeysAsync(packet).ConfigureAwait(false);
		}
		else if (number == SshMessageNumbers.NEWCOMPRESS)
		{
			ReceiveNewCompress();
		}
		else if (IsForTheLayersAbove(number))
		{
			ReceiveAuthentication(number);
			ReceiveServerProof(number);
			await DeliverAsync(new SshMessage(number, packet.Payload[1..])).ConfigureAwait(false);
		}
		// Gap TRN-G17.
		else if (IsKnown(number))
		{
			throw Violation($"Message {number} is not expected now.");
		}
		else if (IsServer && !_authenticated && number >= SshMessageNumbers.GLOBAL_REQUEST)
		{
			// RFC 4252 section 6: these numbers are for after authentication, known or not.
			throw Violation($"Message {number} came before authentication.");
		}
		else
		{
			AnswerUnimplemented(packet.SequenceNumber);
		}
	}

	// RFC 4253 section 10: the server's answer to the service request shows that it holds the new keys.
	private void ReceiveServerProof(byte number)
	{
		if (!_awaitingServerProof || number != SshMessageNumbers.SERVICE_ACCEPT)
		{
			return;
		}

		_awaitingServerProof = false;

		// What waited goes on with the sending lock held, which the reading flow never takes.
		Post(_ =>
		{
			ResumeSending();

			return ValueTask.CompletedTask;
		});
	}

	/// <summary>Handles the transport messages that may come at any time.</summary>
	/// <returns><see langword="true"/> when the message was one of them.</returns>
	/// <exception cref="SshDisconnectedException">Thrown when the peer disconnects.</exception>
	private bool TryHandleTransportMessage(ReadOnlySpan<byte> payload)
	{
		switch (payload[0])
		{
			case SshMessageNumbers.DISCONNECT:
				SshDisconnect disconnect = ReadDisconnect(payload);
				SshTransportLog.PeerDisconnected(_options.Logger, disconnect.Reason, ForLog(SshPeerTextKind.DisconnectDescription, disconnect.Description));

				throw new SshDisconnectedException("The peer ended the connection.")
				{
					DisconnectReason = disconnect.Reason,
					Disconnect = disconnect,
				};
			case SshMessageNumbers.IGNORE:
				CountIgnored();

				return true;
			case SshMessageNumbers.UNIMPLEMENTED:
				return true;
			case SshMessageNumbers.DEBUG:
				CountIgnored();
				Report(payload);

				return true;
			default:
				return false;
		}
	}

	// A DISCONNECT that cannot be read ends the connection all the same, and nothing is answered.
	private static SshDisconnect ReadDisconnect(ReadOnlySpan<byte> payload)
	{
		try
		{
			return SshTransportMessages.ParseDisconnect(payload);
		}
		catch (SshException)
		{
			return new SshDisconnect
			{
				Reason = payload.Length > sizeof(uint)
					? (SshDisconnectReason)BinaryPrimitives.ReadUInt32BigEndian(payload[1..])
					: SshDisconnectReason.ProtocolError,
				SentByPeer = true,
			};
		}
	}

	/// <summary>Bounds the messages that cost this side work and say nothing, while the peer is not authenticated.</summary>
	/// <remarks>IGNORE, DEBUG and every message that is answered with UNIMPLEMENTED count.</remarks>
	private void CountIgnored()
	{
		// Gaps TRN-G19, TRN-G33.
		if (!IsPeerAuthenticated && ++_ignoredBeforeAuthentication > _options.Limits.MaximumIgnoredMessagesBeforeAuthentication)
		{
			throw Violation("Too many messages to ignore came before authentication.");
		}
	}

	/// <summary>Bounds what the key exchanges before authentication can make the connection take in.</summary>
	private void CountHandshake(int length)
	{
		if (IsPeerAuthenticated)
		{
			return;
		}

		_handshakeBytes += length;

		if (_handshakeBytes > _options.Limits.MaximumHandshakeMemory)
		{
			throw ExchangeFailed("The key exchange is larger than the handshake may be.");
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
				LogText = SshPeerText.ForLog(Filtered(SshPeerTextKind.DebugMessage, text)),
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

	private void AnswerUnimplemented(uint sequenceNumber)
	{
		CountIgnored();
		byte[] reply = SshTransportMessages.Unimplemented(sequenceNumber);
		Post(cancellationToken => WriteAsync(reply, cancellationToken));
	}
}
