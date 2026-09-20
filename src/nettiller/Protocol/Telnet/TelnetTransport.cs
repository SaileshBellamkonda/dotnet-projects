// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// The Telnet channel to a device: an <see cref="IDeviceTransport"/> over a socket, with the RFC 854/855 codec (<see cref="TelnetCodec"/>) in front of the same bounded
/// <see cref="TransportInbox"/> the SSH transport uses.
/// </summary>
/// <remarks>
/// <para>
/// <b>Read model.</b> One receive loop reads the socket continuously and feeds each chunk through the codec, which strips and answers the protocol bytes and hands the application bytes to the inbox.
/// The inbox is bounded by <see cref="DeviceTransportRequest.MaxBufferedOutputLength"/>: a device that floods a session nobody reads makes the transport close the connection, and the next read
/// fails with a <see cref="DeviceOutputLimitExceededException"/>. A device that breaks a bound of the parser (an endless subnegotiation, a flood of option requests) also gets the connection closed.
/// </para>
/// <para>
/// <b>Negotiation and writes share one gate.</b> Every byte written to the socket, a command of the session or the refusal of an option, goes through one semaphore, so the two can never interleave
/// on the wire. A write that is cancelled while it runs left an unknown part of the command on the wire, so it closes the connection.
/// </para>
/// <para>
/// <b>Flow control.</b> The device can throttle what the transport writes with XOFF and XON. The codec takes both bytes out of the text, as it always did, and reports them; after an XOFF the writes
/// wait until an XON arrives. The wait is bounded by <see cref="FLOW_CONTROL_HOLD_LIMIT_SECONDS"/> (a lost XON must not stop a session for ever): when it passes, the writes go on and a Debug line says so.
/// A held write is released by its own token and by <see cref="Abort"/> and <see cref="DisposeAsync"/>, and it waits before it takes the write gate, so the receive loop goes on reading (it sees the XON)
/// and answering the device (the refusal of an option is a protocol reply, not data, and is never held). A write that is already being sent when the XOFF arrives is not interrupted: the hold applies to the
/// next write. The honouring is unconditional because the transport negotiates no option, remote flow control (RFC 1372) included. It is tested against a scripted Telnet server on a loopback socket only: no
/// real device that sends XOFF was available.
/// </para>
/// <para>
/// <b>Close.</b> Closing a socket does not block, so <see cref="Abort"/> and <see cref="DisposeAsync"/> release it at once, from any thread. <see cref="DisposeAsync"/> then waits for the receive loop,
/// bounded by <see cref="DeviceTransportRequest.SessionCloseTimeout"/>; the loop observes the closed socket on its own and ends.
/// </para>
/// </remarks>
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed",
	Justification = "The socket and its stream are disposed by Release, which both Abort and DisposeAsync call; the write gate allocates no wait handle, and disposing it while a write holds it would only turn the release of that write into a fault.")]
internal sealed class TelnetTransport : IDeviceTransport, IAbortableTransport
{
	/// <summary>The most bytes one write may carry.</summary>
	internal const int MAX_WRITE_BYTES = 1024 * 1024;

	/// <summary>The longest the writes are held after the device sent XOFF, in seconds; they resume after that even when no XON arrived.</summary>
	internal const int FLOW_CONTROL_HOLD_LIMIT_SECONDS = 5;

	private const int RECEIVE_BUFFER_SIZE = 4096;

	private readonly TcpClient _client;

	private readonly NetworkStream _stream;

	private readonly Encoding _encoding;

	private readonly TransportInbox _inbox;

	private readonly TelnetCodec _codec = new();

	private readonly TelnetFlowControl _flow;

	private readonly SemaphoreSlim _writeGate = new(1, 1);

	private readonly CancellationTokenSource _shutdown = new();

	private readonly TimeProvider _timeProvider;

	private readonly TimeSpan _closeTimeout;

	private readonly ILogger _logger;

	private readonly string _host;

	private readonly int _port;

	private readonly int _maxBufferedChars;

	private Task _receiveLoop = Task.CompletedTask;

	private Task? _disposeTask;

	private int _closed;

	private int _disposed;

	private int _released;

	private TelnetTransport(TcpClient client, DeviceTransportRequest request)
	{
		_client = client;
		_stream = client.GetStream();
		_encoding = request.Encoding;
		_timeProvider = request.TimeProvider;
		_closeTimeout = request.SessionCloseTimeout;
		_flow = new TelnetFlowControl(request.TimeProvider, TimeSpan.FromSeconds(FLOW_CONTROL_HOLD_LIMIT_SECONDS));
		_logger = request.Logger ?? NullLogger.Instance;
		_host = request.Host;
		_port = request.Port;
		_maxBufferedChars = request.MaxBufferedOutputLength;
		_inbox = new TransportInbox(request.Encoding, request.TimeProvider, request.MaxBufferedOutputLength);
	}

	/// <inheritdoc/>
	public bool IsAlive
	{
		get
		{
			if (Volatile.Read(ref _closed) != 0 || Volatile.Read(ref _disposed) != 0)
			{
				return false;
			}

			try
			{
				return _client.Connected;
			}
			catch (ObjectDisposedException)
			{
				return false;
			}
		}
	}

	/// <summary>Gets the task of the receive loop.</summary>
	/// <value>The task; for tests that prove the loop ended.</value>
	internal Task ReceiveLoop => _receiveLoop;

	/// <summary>Starts receiving on a connected socket.</summary>
	/// <param name="client">The connected client; the transport takes ownership.</param>
	/// <param name="request">The request that opened it.</param>
	/// <returns>The transport, already receiving data.</returns>
	/// <remarks>When this method throws, the caller still owns <paramref name="client"/>.</remarks>
	internal static TelnetTransport Start(TcpClient client, DeviceTransportRequest request)
	{
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(request);

		TelnetTransport transport = new(client, request);
		transport._receiveLoop = Task.Run(transport.ReceiveLoopAsync, CancellationToken.None);
		return transport;
	}

	/// <inheritdoc/>
	/// <remarks>
	/// <para>A line feed that is not preceded by a carriage return is written as a carriage return and a line feed (<see cref="TelnetCodec.EndLines"/>): the network virtual terminal ends a line that way, and the core writes the Enter sequence of the platform whatever the transport is. This holds for every line feed of the text, an embedded one and one in a raw write included, so a bare line feed cannot be sent over this transport. Each write is judged on its own: a line feed that starts a write is converted even when the write before it ended with a carriage return, because a platform that types the user name with a carriage return alone writes its Enter key in the next write. The limit of <see cref="MAX_WRITE_BYTES"/> applies to the text as it was given.</para>
	/// <para>When the device has sent XOFF, the write waits for XON before it sends anything, for at most <see cref="FLOW_CONTROL_HOLD_LIMIT_SECONDS"/> seconds. Cancelling the token ends that wait without closing the transport, because nothing was written.</para>
	/// </remarks>
	/// <exception cref="ArgumentException">The encoded text is longer than <see cref="MAX_WRITE_BYTES"/>.</exception>
	/// <exception cref="DeviceConnectionException">Thrown when the channel is closed or the write fails.</exception>
	public async ValueTask WriteAsync(string data, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(data);
		cancellationToken.ThrowIfCancellationRequested();

		if (!IsAlive)
		{
			throw new DeviceConnectionException("The device closed the connection.");
		}

		if (_encoding.GetByteCount(data) > MAX_WRITE_BYTES)
		{
			throw new ArgumentException($"A single write is limited to {MAX_WRITE_BYTES} bytes.", nameof(data));
		}

		byte[] encoded = TelnetCodec.EscapeForWrite(_encoding.GetBytes(TelnetCodec.EndLines(data)));

		await AcquireWriteGateAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			await _stream.WriteAsync(encoded, cancellationToken).ConfigureAwait(false);
			await _stream.FlushAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			// The write was cancelled while it ran: an unknown part of the command is on the wire, so the connection cannot be used any more.
			Abort();
			throw;
		}
		catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException or InvalidOperationException)
		{
			// A socket-layer exception never carries text the device sent, so it is attached as it is.
			throw new DeviceConnectionException("Writing to the device failed because the connection was closed.", ex);
		}
		finally
		{
			_ = _writeGate.Release();
		}
	}

	/// <inheritdoc/>
	public string ReadAvailable() => _inbox.ReadAvailable();

	/// <inheritdoc/>
	public ValueTask<bool> WaitForDataAsync(TimeSpan timeout, CancellationToken cancellationToken = default) =>
		_inbox.WaitForDataAsync(timeout, cancellationToken);

	/// <inheritdoc/>
	/// <remarks>Marks the transport closed and closes the socket; the receive loop ends on its own. Never blocks.</remarks>
	public void Abort()
	{
		MarkClosed();
		Release();
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Idempotent and never throws. Closes the socket, then waits for the receive loop for at most the close limit of the request; a loop that has not ended by then is logged and left behind.
	/// Every call returns the same task, which completes when that close has finished, also a call that arrives while the first one is still closing.
	/// </remarks>
	public ValueTask DisposeAsync()
	{
		// The task is published before anything is closed, so a caller that arrives during the close gets the task of that close and not a completed one.
		TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task? existing = Interlocked.CompareExchange(ref _disposeTask, completion.Task, null);
		if (existing is not null)
		{
			return new ValueTask(existing);
		}

		Volatile.Write(ref _disposed, 1);
		_ = CloseAsync(completion);
		return new ValueTask(completion.Task);
	}

	private async Task CloseAsync(TaskCompletionSource completion)
	{
		try
		{
			MarkClosed();
			Release();
			await WaitForReceiveLoopAsync().ConfigureAwait(false);
		}
		finally
		{
			_ = completion.TrySetResult();
		}
	}

	private async Task WaitForReceiveLoopAsync()
	{
		try
		{
			await _receiveLoop.WaitAsync(_closeTimeout, _timeProvider).ConfigureAwait(false);
		}
		catch (TimeoutException)
		{
			TelnetLog.ReceiveLoopNotStopped(_logger, _host, _port, _closeTimeout.TotalSeconds);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "Any failure of the receive loop means the channel is unusable, so it is recorded as a close; an exception that escaped would be unobserved.")]
	private async Task ReceiveLoopAsync()
	{
		byte[] receiveBuffer = new byte[RECEIVE_BUFFER_SIZE];
		byte[] applicationBuffer = new byte[RECEIVE_BUFFER_SIZE];
		List<(byte Command, byte Option)> replies = [];
		bool graceful = false;
		try
		{
			while (true)
			{
				int read = await _stream.ReadAsync(receiveBuffer, _shutdown.Token).ConfigureAwait(false);
				if (read <= 0)
				{
					graceful = true;
					break;
				}

				replies.Clear();
				int applicationLength = _codec.Decode(receiveBuffer.AsSpan(0, read), applicationBuffer, replies);

				// The flow control is applied before the text is pushed, so the text that follows an XOFF can only be read once the writes are held. Only an XOFF byte starts a hold: the text that goes on
				// arriving after the safety limit does not hold the writes again.
				if (!_codec.IsOutputHeld)
				{
					_flow.Release();
				}
				else if (_codec.XoffInLastChunk)
				{
					_flow.Hold();
				}

				if (applicationLength > 0)
				{
					_inbox.Push(applicationBuffer.AsSpan(0, applicationLength));
				}

				if (_codec.Violation != TelnetViolation.None)
				{
					TelnetLog.ProtocolViolation(_logger, _host, _port, _codec.Violation);
					break;
				}

				if (_inbox.IsOverflowed)
				{
					TelnetLog.OutputLimitExceeded(_logger, _host, _port, _maxBufferedChars);
					break;
				}

				foreach ((byte command, byte option) in replies)
				{
					await SendRefusalAsync(command, option).ConfigureAwait(false);
				}
			}
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			// A reset, a broken connection, or the close of this transport: all of them end the loop.
			_ = ex;
		}
		finally
		{
			if (Volatile.Read(ref _disposed) == 0 && Volatile.Read(ref _closed) == 0)
			{
				TelnetLog.ConnectionClosed(_logger, _host, _port, graceful);
			}

			MarkClosed();
			Release();
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "A reply that cannot be sent means the connection is already failing; the next read of the receive loop observes and reports that on its own.")]
	private async Task SendRefusalAsync(byte command, byte option)
	{
		byte[] reply = [TelnetCodec.IAC, command, option];
		try
		{
			await _writeGate.WaitAsync(_shutdown.Token).ConfigureAwait(false);
			try
			{
				await _stream.WriteAsync(reply, _shutdown.Token).ConfigureAwait(false);
				await _stream.FlushAsync(_shutdown.Token).ConfigureAwait(false);
			}
			finally
			{
				_ = _writeGate.Release();
			}
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}

	// Takes the write gate once the device is not asking for the output to stop. The wait for XON comes before the gate, never while holding it: the receive loop needs the gate to answer the device and
	// must go on reading to see the XON.
	private async ValueTask AcquireWriteGateAsync(CancellationToken cancellationToken)
	{
		while (true)
		{
			if (await _flow.WaitWhileHeldAsync(cancellationToken).ConfigureAwait(false))
			{
				TelnetLog.FlowControlTimedOut(_logger, _host, _port, FLOW_CONTROL_HOLD_LIMIT_SECONDS);
			}

			await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
			if (Volatile.Read(ref _closed) != 0)
			{
				// The close ended the hold: nothing may be sent any more, and the socket may not be released yet.
				_ = _writeGate.Release();
				throw new DeviceConnectionException("The device closed the connection.");
			}

			if (!_flow.IsHeld)
			{
				return;
			}

			// An XOFF arrived while this write waited for the gate: let go of it and wait again.
			_ = _writeGate.Release();
		}
	}

	private void MarkClosed()
	{
		_ = Interlocked.Exchange(ref _closed, 1);
		_flow.Close();
		_inbox.Complete();
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "Releasing must never throw: the socket may already be broken, and the receive loop of a transport being released must not see an exception here either.")]
	private void Release()
	{
		if (Interlocked.Exchange(ref _released, 1) != 0)
		{
			return;
		}

		try
		{
			_shutdown.Cancel();
			_stream.Dispose();
			_client.Dispose();
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}
}
