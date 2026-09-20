// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Renci.SshNet;
using Renci.SshNet.Common;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The interactive shell channel of an <see cref="SshConnection"/> as an <see cref="IDeviceTransport"/>: one dedicated reader thread pumps the shell stream into the bounded
/// <see cref="TransportInbox"/> that the session engine waits on, and writes go through the asynchronous write path.
/// </summary>
/// <remarks>
/// <para>
/// <b>Read model.</b> The shell stream of the SSH library has blocking reads only and keeps every received byte in a buffer that grows without bound until someone reads it; the library does not
/// slow the device down (a client that does not read received 502 MiB in 6 seconds). One thread per session therefore blocks in <c>Read</c> (never <c>Expect</c>) and moves each chunk to the
/// inbox as soon as it arrives. The inbox is bounded by <see cref="DeviceTransportRequest.MaxBufferedOutputLength"/>; when a device floods a session nobody reads, the reader stops, the
/// connection is torn down (it would otherwise keep reading and discarding for ever) and the next read fails with a <see cref="DeviceOutputLimitExceededException"/>. The decoder of the inbox
/// is stateful, so a multi-byte character split across two reads is reassembled.
/// </para>
/// <para>
/// <b>Remote close.</b> A clean logout closes the channel and the library disposes the stream, which ends the reader, but not before it has handed over what the device sent: the stream keeps
/// the received bytes until they are read and only then reports the end. The close event therefore never completes the inbox. It marks the transport closed (<see cref="IsAlive"/> turns
/// <see langword="false"/>), and the reader completes the inbox itself once its last read has returned and its text is queued; the close can be seen while the reader still holds or has yet to
/// take the last output, and completing the inbox from the event would drop that output. A pending <see cref="WaitForDataAsync"/> returns <see langword="false"/> as soon as the reader has finished.
/// A dropped connection raises only <c>ErrorOccurred</c> and wakes nothing, so that event completes the inbox at once (a pending wait returns promptly even when the teardown is slow, and output
/// that had not reached the inbox by then is not guaranteed to be delivered) and tears the connection down client first, which disposes the stream and ends the reader. An abort or a dispose of
/// the transport ends the waits at once as well. A peer that goes silent without closing is detected by the read timeouts of the engine, not here.
/// </para>
/// <para>
/// <b>Threads.</b> The event handlers run on the library's message-loop thread and only set flags, log the type of a failure once, start the teardown and, for a lost connection, complete the
/// inbox; they never wait. The reader thread belongs to this transport; <see cref="DisposeAsync"/> joins it after the connection was torn down, bounded by the close limit.
/// </para>
/// </remarks>
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed",
	Justification = "The write gate allocates no wait handle: disposing it while a write holds it would only turn the release of that write into a fault.")]
internal sealed class SshShellTransport : IDeviceTransport, IAbortableTransport, IDeviceConnectionDetailsSource, ISshConnectionTransport
{
	private const int READ_BUFFER_SIZE = 8192;

	private readonly SshConnection _connection;

	private readonly ShellStream _stream;

	private readonly TransportInbox _inbox;

	private readonly Encoding _encoding;

	private readonly SemaphoreSlim _writeGate = new(1, 1);

	private readonly Thread _reader;

	private readonly TaskCompletionSource _readerExited = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private readonly int _maxBufferedChars;

	private SshChannelProvider? _channels;

	private Task? _disposeTask;

	private int _closed;

	private int _disposed;

	private SshShellTransport(SshConnection connection, DeviceTransportRequest request)
	{
		_connection = connection;
		_stream = connection.Shell ?? throw new InvalidOperationException("The connection has no interactive shell.");
		_encoding = connection.Encoding;
		_maxBufferedChars = request.MaxBufferedOutputLength;
		_inbox = new TransportInbox(connection.Encoding, connection.TimeProvider, request.MaxBufferedOutputLength);
		_reader = new Thread(ReadLoop)
		{
			IsBackground = true,
			Name = "nt-ssh-reader",
		};
	}

	/// <inheritdoc/>
	public bool IsAlive
	{
		get
		{
			if (Volatile.Read(ref _closed) != 0 || Volatile.Read(ref _disposed) != 0 || !_connection.IsConnected)
			{
				return false;
			}

			try
			{
				return _stream.CanWrite;
			}
			catch (ObjectDisposedException)
			{
				return false;
			}
		}
	}

	/// <summary>Gets the details the server presented when the connection was made.</summary>
	/// <value>The server version string and the host key.</value>
	internal DeviceConnectionDetails Details => _connection.Details;

	/// <inheritdoc/>
	DeviceConnectionDetails IDeviceConnectionDetailsSource.ConnectionDetails => Details;

	/// <summary>Gets the thread that moves the shell stream into the inbox.</summary>
	/// <value>The reader thread; for tests that prove no thread is left behind.</value>
	internal Thread ReaderThread => _reader;

	/// <summary>Gets the connection this transport sits on.</summary>
	/// <value>The connection.</value>
	internal SshConnection Connection => _connection;

	/// <summary>Gets the provider of the other channels of the connection (exec, port forwarding).</summary>
	/// <value>The channel provider; the same instance on every call.</value>
	internal SshChannelProvider Channels
	{
		get
		{
			SshChannelProvider? existing = Volatile.Read(ref _channels);
			if (existing is not null)
			{
				return existing;
			}

			SshChannelProvider created = new(_connection);
			return Interlocked.CompareExchange(ref _channels, created, null) ?? created;
		}
	}

	/// <inheritdoc/>
	SshConnection ISshConnectionTransport.Connection => Connection;

	/// <inheritdoc/>
	SshChannelProvider ISshConnectionTransport.Channels => Channels;

	/// <summary>Starts receiving on an open connection.</summary>
	/// <param name="connection">The open connection; the transport takes ownership.</param>
	/// <param name="request">The request that opened it: the limit on text that is received but not yet read.</param>
	/// <returns>The transport, already receiving data.</returns>
	/// <remarks>When this method throws, the caller still owns <paramref name="connection"/>.</remarks>
	internal static SshShellTransport Start(SshConnection connection, DeviceTransportRequest request)
	{
		ArgumentNullException.ThrowIfNull(connection);
		ArgumentNullException.ThrowIfNull(request);

		SshShellTransport transport = new(connection, request);
		transport.Attach();
		return transport;
	}

	/// <inheritdoc/>
	/// <exception cref="DeviceConnectionException">Thrown when the channel is closed or the write fails.</exception>
	public async ValueTask WriteAsync(string data, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(data);
		cancellationToken.ThrowIfCancellationRequested();

		if (!IsAlive)
		{
			throw new DeviceConnectionException("The device closed the connection.");
		}

		byte[] bytes = _encoding.GetBytes(data);
		await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			// The stream sends when its buffer is full and the send waits for the window of the device without observing a token, so the write runs on the pool: the caller is never
			// blocked, and a cancelled write cannot be taken back, which is why it ends the connection (see below).
			Task write = Task.Run(() => WriteAndFlush(bytes), CancellationToken.None);
			SshTaskObserver.ObserveFailure(write);
			await write.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			// A write that was cancelled while it was running left an unknown part of the text on the wire: the shell cannot be used any more, and the blocked send is freed by the teardown.
			Abort();
			throw;
		}
		catch (Exception ex) when (ex is ObjectDisposedException or SshException or IOException or InvalidOperationException)
		{
			throw SshFailureMapper.MapOperationFailure(ex, "Writing to the device failed because the connection was closed.");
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
	/// <remarks>Marks the transport closed and starts the client-first teardown of the connection; see <see cref="SshConnection"/>.</remarks>
	public void Abort()
	{
		MarkClosed();
		_connection.Abort();
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Idempotent and never throws. Tears the connection down client first (bounded by the close limit of the request), then joins the reader thread, which the teardown woke by disposing
	/// the shell stream. A reader that has not stopped by then is left behind and logged. Every call returns the same task, which completes when that close has finished, also a call that
	/// arrives while the first one is still starting it.
	/// </remarks>
	public ValueTask DisposeAsync()
	{
		Task? existing = Volatile.Read(ref _disposeTask);
		if (existing is not null)
		{
			return new ValueTask(existing);
		}

		// The task is published before anything is closed, so a caller that arrives during the close gets the task of that close and not a completed one.
		TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
		existing = Interlocked.CompareExchange(ref _disposeTask, completion.Task, null);
		if (existing is not null)
		{
			return new ValueTask(existing);
		}

		Volatile.Write(ref _disposed, 1);
		_ = DisposeCoreAsync(completion);
		return new ValueTask(completion.Task);
	}

	private async Task DisposeCoreAsync(TaskCompletionSource completion)
	{
		try
		{
			MarkClosed();
			await _connection.DisposeAsync().ConfigureAwait(false);

			if (!_reader.IsAlive)
			{
				return;
			}

			try
			{
				await _readerExited.Task.WaitAsync(_connection.CloseTimeout, _connection.TimeProvider).ConfigureAwait(false);
			}
			catch (TimeoutException)
			{
				SshLog.ReaderNotStopped(_connection.Logger, _connection.Host, _connection.Port, _connection.CloseTimeout.TotalSeconds);
			}
		}
		finally
		{
			_ = completion.TrySetResult();
		}
	}

	private void Attach()
	{
		_stream.Closed += OnClosed;
		_stream.ErrorOccurred += OnError;
		_connection.Client.ErrorOccurred += OnError;
		_reader.Start();

		// A failure between opening the shell and the subscription raised nothing anyone saw. A connection that is gone ends the waits at once. A channel that the device closed meanwhile still holds
		// what the device sent before: the reader takes it and completes the inbox when the stream ends.
		if (!_connection.IsConnected)
		{
			MarkClosed();
		}
		else if (!_stream.CanWrite)
		{
			MarkClosedByDevice();
		}
	}

	// The handlers below run on the library's message-loop thread: they flag and start the teardown, complete the inbox only for a lost connection, and never wait for anything.
	private void OnClosed(object? sender, EventArgs e) => MarkClosedByDevice();

	private void OnError(object? sender, ExceptionEventArgs e)
	{
		MarkClosed();
		_connection.Abort(e.Exception);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "The reader owns its thread: an exception that escaped it would end the process, and any failure of the stream means the channel is gone, which is recorded as a close.")]
	private void ReadLoop()
	{
		byte[] buffer = new byte[READ_BUFFER_SIZE];
		bool overflowed = false;
		try
		{
			while (true)
			{
				int read = _stream.Read(buffer, 0, buffer.Length);
				if (read <= 0)
				{
					break;
				}

				_inbox.Push(buffer.AsSpan(0, read));
				if (_inbox.IsOverflowed)
				{
					overflowed = true;
					break;
				}
			}
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
		finally
		{
			if (overflowed)
			{
				SshLog.OutputLimitExceeded(_connection.Logger, _connection.Host, _connection.Port, _maxBufferedChars);
				_connection.Abort();
			}
			else if (Volatile.Read(ref _disposed) == 0)
			{
				SshLog.ShellClosed(_connection.Logger, _connection.Host, _connection.Port);
			}

			// The one place that ends the inbox of a channel the device closed: every byte the stream held has been queued by now.
			MarkClosed();
			_ = _readerExited.TrySetResult();
		}
	}

	private void WriteAndFlush(byte[] bytes)
	{
		_stream.Write(bytes, 0, bytes.Length);
		_stream.Flush();
	}

	// The device closed the channel: the transport is closed, but the inbox stays open until the reader has queued what the stream still holds, because output the reader has not queued yet would be dropped
	// by a completed inbox. The library disposes the stream on that close, so the reader reads the rest, sees the end and completes the inbox in its own finally block.
	private void MarkClosedByDevice() => _ = Interlocked.Exchange(ref _closed, 1);

	private void MarkClosed()
	{
		_ = Interlocked.Exchange(ref _closed, 1);
		_inbox.Complete();
	}
}
