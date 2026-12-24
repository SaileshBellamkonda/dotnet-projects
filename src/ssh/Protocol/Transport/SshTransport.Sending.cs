// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Transport;

// What goes out: one packet at a time, and what waits while keys or compression change.
// Specification: RFC 4253 sections 7.1 and 9; RFC 4251 section 9.3.1.
public sealed partial class SshTransport
{
	// What the layers above sent while it could not go out, in order. Guarded by the sending lock, like all of these.
	private readonly Queue<byte[]> _queue = new();
	private TaskCompletionSource? _released;
	private long _queuedSendBytes;
	private bool _held;
	private bool _flushing;
	private bool _exposesNextIv;

	// The length field, the padding length, the most padding there can be and a tag of 64 bytes come with a payload.
	private const int PACKET_OVERHEAD = sizeof(uint) + 1 + byte.MaxValue + 64;

	/// <summary>Sends a message of a layer above the transport.</summary>
	/// <remarks>
	/// Where the key exchange proves the server only implicitly, a client's message other than the service request waits
	/// until the server has accepted the service.
	/// </remarks>
	/// <param name="message">The message; its body is read before the returned task completes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the message has been accepted for sending.</returns>
	/// <exception cref="ArgumentException">
	/// Thrown for a message of the transport's own, and for one that a packet of
	/// <see cref="SshLimits.MaximumPacketLength"/> cannot carry.
	/// </exception>
	/// <exception cref="SshDisconnectedException">Thrown when the connection has ended.</exception>
	public async ValueTask SendAsync(SshMessage message, CancellationToken cancellationToken = default)
	{
		if (message.Number is SshMessageNumbers.DISCONNECT or (>= SshMessageNumbers.KEXINIT and <= SshMessageNumbers.KEY_EXCHANGE_METHOD_LAST))
		{
			throw new ArgumentException("The transport sends its own messages for ending and for key exchange.", nameof(message));
		}

		// The peer announces no limit, so this side sends no more than it would take itself.
		if (message.Body.Length >= _options.Limits.MaximumPacketLength - PACKET_OVERHEAD)
		{
			throw new ArgumentException("The message is larger than a packet can carry.", nameof(message));
		}

		byte[] payload = [message.Number, .. message.Body.Span];
		bool queued = false;
		Interlocked.Add(ref _waitingBytes, payload.Length);

		try
		{
			while (true)
			{
				Task released;
				await EnterSendingAsync(cancellationToken).ConfigureAwait(false);

				try
				{
					ThrowIfEnded();

					if (_queue.Count == 0 && !IsHeld(payload[0]))
					{
						// Not cancellable by the caller: half a packet would end the connection.
						await WriteMessageAsync(payload).ConfigureAwait(false);

						return;
					}

					// What waits for the server's proof is not queued, so that the service request never ends up behind it.
					// Gap TRN-G13.
					if (!IsHeldForServerProof(payload[0]) && _queuedSendBytes + payload.Length <= _options.Limits.MaximumQueuedBytes)
					{
						_queue.Enqueue(payload);
						_queuedSendBytes += payload.Length;
						queued = true;

						return;
					}

					_released ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
					released = _released.Task;
				}
				finally
				{
					_sending.Release();
				}

				await Task.WhenAny(released, Closed).WaitAsync(cancellationToken).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
		{
			await EndAsync(exception).ConfigureAwait(false);

			throw Ended();
		}
		finally
		{
			// A queued message counts until it has been written.
			if (!queued)
			{
				Interlocked.Add(ref _waitingBytes, -payload.Length);
			}
		}
	}

	/// <summary>Queues a message of the running key exchange method, which may come from the reading flow.</summary>
	internal ValueTask SendExchangeAsync(byte[] payload)
	{
		ThrowIfEnded();
		Post(cancellationToken => WriteAsync(payload, cancellationToken));

		return ValueTask.CompletedTask;
	}

	private bool IsHeld(byte number) => _held || IsHeldForAuthentication(number) || IsHeldForServerProof(number);

	private bool IsHeldForServerProof(byte number) => _awaitingServerProof && number != SshMessageNumbers.SERVICE_REQUEST;

	/// <summary>Sends what may go out now and wakes the sends that wait for room. The caller holds the sending lock.</summary>
	private void ResumeSending()
	{
		_released?.TrySetResult();
		_released = null;

		if (!_flushing && _queue.TryPeek(out byte[]? next) && !IsHeld(next[0]))
		{
			// Never on the reading flow: a peer that is writing too reads only while this side does.
			_flushing = true;
			_ = Task.Run(FlushAsync);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Nothing observes the flush, so whatever stops it ends the connection.")]
	private async Task FlushAsync()
	{
		try
		{
			while (await FlushNextAsync().ConfigureAwait(false))
			{
				// One message for each hold of the lock, so that a new key exchange gets in between.
			}
		}
		catch (Exception exception)
		{
			await EndAsync(exception).ConfigureAwait(false);
		}
	}

	private async ValueTask<bool> FlushNextAsync()
	{
		await EnterSendingAsync(_lifetime.Token).ConfigureAwait(false);

		try
		{
			if (_end is not null || !_queue.TryPeek(out byte[]? payload) || IsHeld(payload[0]))
			{
				_flushing = false;

				return false;
			}

			_queue.Dequeue();
			_queuedSendBytes -= payload.Length;
			await WriteMessageAsync(payload).ConfigureAwait(false);
			Interlocked.Add(ref _waitingBytes, -payload.Length);
			_released?.TrySetResult();
			_released = null;

			return true;
		}
		finally
		{
			_sending.Release();
		}
	}

	/// <summary>Clears what was never sent. The caller holds the sending lock.</summary>
	private void DropQueued()
	{
		while (_queue.TryDequeue(out byte[]? payload))
		{
			CryptographicOperations.ZeroMemory(payload);
		}

		Interlocked.Add(ref _waitingBytes, -_queuedSendBytes);
		_queuedSendBytes = 0;
	}

	/// <summary>Writes a message of a layer above, with what has to happen around it. The caller holds the sending lock.</summary>
	private async ValueTask WriteMessageAsync(byte[] payload)
	{
		byte number = payload[0];
		bool succeeds = IsServer && number == SshMessageNumbers.USERAUTH_SUCCESS && !_authenticated;

		if (succeeds)
		{
			AcceptAuthentication();
		}

		// RFC 4251 section 9.3.1: where the next IV shows, an attacker must not know which packet the data goes into. Only
		// connection data can hold what an attacker chose, so nothing is added before authentication, where a peer
		// counts what it has to ignore.
		if (_exposesNextIv && number >= SshMessageNumbers.GLOBAL_REQUEST)
		{
			await WriteAsync(SshTransportMessages.Ignore([]), _lifetime.Token).ConfigureAwait(false);
		}

		await WriteAsync(payload, _lifetime.Token).ConfigureAwait(false);

		if (succeeds)
		{
			StartAfterAuthentication();
		}
		else if (number is SshMessageNumbers.USERAUTH_REQUEST
			or (>= SshMessageNumbers.AUTHENTICATION_METHOD_FIRST and <= SshMessageNumbers.AUTHENTICATION_METHOD_LAST))
		{
			_awaitingReply = true;
		}

		await StartDueExchangeLockedAsync(_lifetime.Token).ConfigureAwait(false);
	}

	/// <summary>Compresses and writes one packet. The caller holds the sending lock.</summary>
	private async ValueTask WriteAsync(byte[] payload, CancellationToken cancellationToken)
	{
		ReadOnlyMemory<byte> data = payload;

		if (_compressor is not null)
		{
			ArrayBufferWriter<byte> compressed = new();
			_compressor.Compress(payload, compressed);
			data = compressed.WrittenMemory;
		}

		try
		{
			await _writer.WriteAsync(data, cancellationToken).ConfigureAwait(false);
		}
		catch (IOException exception)
		{
			await AwaitPeerFarewellAsync().ConfigureAwait(false);

			throw new SshDisconnectedException("The connection was lost.", exception) { DisconnectReason = SshDisconnectReason.ConnectionLost };
		}

		Interlocked.Add(ref _sinceExchange, payload.Length);
		_sentUsage?.Add(1, _writer.LastPacketLength);
	}
}
