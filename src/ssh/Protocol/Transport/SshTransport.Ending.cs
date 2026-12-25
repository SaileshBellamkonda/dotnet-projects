// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Protocol.Transport;

// How a connection ends: once, with the first reason.
// Specification: RFC 4253 section 11.1.
public sealed partial class SshTransport
{
	private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(5);
	private static readonly TimeSpan FarewellTimeout = TimeSpan.FromSeconds(1);

	private static SshDisconnectedException Describe(Exception cause)
	{
		if (cause is SshDisconnectedException { Disconnect: not null } described)
		{
			return described;
		}

		SshDisconnectReason reason = cause switch
		{
			// A plug-in chooses the value of its exception, and a reserved code cannot be sent.
			SshException ssh when ssh.DisconnectReason is { } given =>
				(uint)given is 0 or 4 or (> 15 and < 0xFE000000) ? SshDisconnectReason.ByApplication : given,
			SshException => SshDisconnectReason.ProtocolError,
			IOException or ObjectDisposedException => SshDisconnectReason.ConnectionLost,
			_ => SshDisconnectReason.ByApplication,
		};

		return new SshDisconnectedException(cause.Message, cause)
		{
			DisconnectReason = reason,
			Disconnect = new SshDisconnect { Reason = reason, Description = Explain(reason), SentByPeer = false },
		};
	}

	// What the peer is told: fixed text for each reason, and nothing of the exception.
	private static string Explain(SshDisconnectReason reason) => reason switch
	{
		SshDisconnectReason.ProtocolError => "Protocol error.",
		SshDisconnectReason.KeyExchangeFailed => "The key exchange failed.",
		SshDisconnectReason.MacError => "A packet failed its integrity check.",
		SshDisconnectReason.CompressionError => "Compression failed.",
		SshDisconnectReason.ServiceNotAvailable => "The service is not available.",
		SshDisconnectReason.ProtocolVersionNotSupported => "The protocol version is not supported.",
		SshDisconnectReason.HostKeyNotVerifiable => "The host key was not accepted.",
		_ => "The connection was ended.",
	};

	private static byte[] Farewell(SshDisconnectReason reason) => SshTransportMessages.Disconnect(reason, Explain(reason));

	// A write can fail because the peer closed, while what it sent before, its reason among it, is not read yet. The
	// reading flow gets a moment to come to that, so that callers learn why and not only that the write failed. The one that
	// waits holds the sending lock, so it gives up as soon as this side ends the connection with a message of its own.
	private async ValueTask AwaitPeerFarewellAsync()
	{
		if (Volatile.Read(ref _end) is null)
		{
			Task either = Task.WhenAny(_closed.Task, _ownFarewell.Task);
			await either.WaitAsync(FarewellTimeout, _options.TimeProvider).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		}
	}

	/// <summary>Ends the connection as a lost one: the carrier is closed and nothing is said.</summary>
	internal ValueTask DropAsync() => EndAsync(Dropped(), payload: null, CancellationToken.None);

	/// <summary>
	/// Takes the end for a drop, so that whatever asks for a disconnect from here on says nothing. It runs no other
	/// code, so it can be called under a lock.
	/// </summary>
	/// <returns>
	/// What <see cref="CloseClaimedAsync"/> closes with, or <see langword="null"/> when the connection has ended already.
	/// </returns>
	internal SshDisconnectedException? ClaimDrop()
	{
		SshDisconnectedException dropped = Dropped();

		return Interlocked.CompareExchange(ref _end, dropped, null) is null ? dropped : null;
	}

	/// <summary>Closes a connection whose drop was claimed.</summary>
	internal ValueTask CloseClaimedAsync(SshDisconnectedException claimed) => CloseAsync(claimed, payload: null, CancellationToken.None);

	private static SshDisconnectedException Dropped() => new("The connection was dropped by this side.")
	{
		DisconnectReason = SshDisconnectReason.ConnectionLost,
		Disconnect = new SshDisconnect { Reason = SshDisconnectReason.ConnectionLost, SentByPeer = false },
	};

	/// <summary>Ends the connection because of an exception, and tells the peer why where that is possible.</summary>
	private ValueTask EndAsync(Exception cause)
	{
		SshDisconnectedException error = Describe(cause);

		// Nothing of the exception goes to the peer but the reason code.
		byte[]? payload = !_withholding && error.Disconnect is { SentByPeer: false, Reason: not SshDisconnectReason.ConnectionLost } disconnect
			? Farewell(disconnect.Reason)
			: null;

		return EndAsync(error, payload, CancellationToken.None);
	}

	/// <summary>Ends the connection; a second call only waits for the first to finish.</summary>
	/// <param name="error">What the callers get from now on.</param>
	/// <param name="payload">The SSH_MSG_DISCONNECT to send, or <see langword="null"/> for none.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	private async ValueTask EndAsync(SshDisconnectedException error, byte[]? payload, CancellationToken cancellationToken)
	{
		if (Interlocked.CompareExchange(ref _end, error, null) is not null)
		{
			await _closed.Task.WaitAsync(cancellationToken).ConfigureAwait(false);

			return;
		}

		await CloseAsync(error, payload, cancellationToken).ConfigureAwait(false);
	}

	// Only whoever set _end comes here.
	private async ValueTask CloseAsync(SshDisconnectedException error, byte[]? payload, CancellationToken cancellationToken)
	{
		if (error.Disconnect is not { SentByPeer: true })
		{
			SshTransportLog.Ended(_options.Logger, error.Disconnect?.Reason ?? error.DisconnectReason ?? SshDisconnectReason.ByApplication);
		}

		try
		{
			if (payload is not null)
			{
				await TrySendLastAsync(payload, cancellationToken).ConfigureAwait(false);
			}

			await _lifetime.CancelAsync().ConfigureAwait(false);
			await TryCloseCarrierAsync().ConfigureAwait(false);
		}
		finally
		{
			_interval.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
			_deadline.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

			// A guessed run that was never judged would otherwise wait for good.
			Volatile.Read(ref _guess)?.Context.AbandonGuess();
			_received.Writer.TryComplete();
			Volatile.Read(ref _exchange)?.TrySetResult(false);
			StopRekeyTrace(error);

			// Algorithms are in effect from the end of the first exchange on.
			if (Algorithms is not null && Volatile.Read(ref _exchange) is not null)
			{
				_options.ReExchangeFailureListener?.Invoke(error);
			}
			_closed.TrySetResult();

			// What was queued and not sent is cleared, and who waits for it is told. Last, as it disposes plug-ins.
			DropPending();
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A carrier is a plug-in, and the connection is over either way.")]
	[SuppressMessage("Roslynator", "RCS1075:Avoid empty catch clause that catches System.Exception", Justification = "There is nothing left to do with the failure.")]
	private async ValueTask TryCloseCarrierAsync()
	{
		try
		{
			await _carrier.DisposeAsync().ConfigureAwait(false);
		}
		catch (Exception)
		{
			// The connection is over either way.
		}
	}

	/// <summary>Sends the last packet, waiting only so long for a peer that does not read.</summary>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The connection is ending anyway, and a plugged-in cipher, MAC or compression may fail in any way.")]
	[SuppressMessage("Roslynator", "RCS1075:Avoid empty catch clause that catches System.Exception", Justification = "There is nothing left to do with the failure.")]
	private async ValueTask TrySendLastAsync(byte[] payload, CancellationToken cancellationToken)
	{
		_ = _ownFarewell.TrySetResult();
		using CancellationTokenSource timeout = new(CloseTimeout, _options.TimeProvider);
		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token, cancellationToken);

		try
		{
			await _sending.WaitAsync(linked.Token).ConfigureAwait(false);

			try
			{
				// What the reading flow owed the peer goes first, as if it had been written when it was queued.
				await WritePendingAsync(ending: true, linked.Token).ConfigureAwait(false);
				ReadOnlyMemory<byte> data = payload;

				if (_compressor is not null)
				{
					System.Buffers.ArrayBufferWriter<byte> compressed = new();
					_compressor.Compress(payload, compressed);
					data = compressed.WrittenMemory;
				}

				await _writer.WriteAsync(data, linked.Token).ConfigureAwait(false);
			}
			finally
			{
				_sending.Release();
			}
		}
		catch (Exception)
		{
			// The peer may be gone; the connection ends without the message.
		}
	}

	private SshDisconnectedException Ended()
	{
		SshDisconnectedException end = _end!;

		// A new exception for each caller, so that no two share a stack trace; the cause stays one step down.
		return new SshDisconnectedException(end.Message, end.InnerException ?? end)
		{
			DisconnectReason = end.DisconnectReason,
			Disconnect = end.Disconnect,
		};
	}

	private void ThrowIfEnded()
	{
		if (Volatile.Read(ref _end) is not null)
		{
			throw Ended();
		}
	}
}
