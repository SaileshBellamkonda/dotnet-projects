// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Channels;
using GoldBull.Ssh.Client.Sessions;
using GoldBull.Ssh.Models;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The interactive shell channel of an <see cref="SshConnection"/> as an <see cref="IDeviceTransport"/>: one reader task pumps the shell stream into the bounded <see cref="TransportInbox"/> that the
/// session engine waits on, and writes go through the asynchronous write path.
/// </summary>
/// <remarks>
/// <para>
/// <b>Read model.</b> The reader takes each chunk as soon as it arrives and moves it to the inbox, so the window of the channel never holds the device back. The inbox is bounded by
/// <see cref="DeviceTransportRequest.MaxBufferedOutputLength"/>; when a device floods a session nobody reads, the reader stops, the connection is torn down and the next read fails with a
/// <see cref="DeviceOutputLimitExceededException"/>. The decoder of the inbox is stateful, so a multi-byte character split across two reads is reassembled. Standard error is read and discarded,
/// because unread data would fill the window of the channel; a pseudo-terminal carries it on standard output.
/// </para>
/// <para>
/// <b>Remote close.</b> A clean logout closes the channel. That marks the transport closed (<see cref="IsAlive"/> turns <see langword="false"/>) and does not complete the inbox: the reader completes it
/// itself once its last read has returned and its text is queued, because completing it from the close would drop output the reader has not queued yet. A lost connection completes the inbox at once, so a
/// pending <see cref="WaitForDataAsync"/> returns promptly (output that had not reached the inbox by then is not guaranteed to be delivered). An abort or a dispose of the transport ends the waits at once as
/// well. A peer that goes silent without closing is detected by the read timeouts of the engine, not here.
/// </para>
/// </remarks>
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed",
	Justification = "The write gate allocates no wait handle: disposing it while a write holds it would only turn the release of that write into a fault.")]
internal sealed class SshShellTransport : IDeviceTransport, IAbortableTransport, IDeviceConnectionDetailsSource, ISshConnectionTransport
{
	private const int READ_BUFFER_SIZE = 8192;

	private readonly SshConnection _connection;

	private readonly ISshRemoteProgram _shell;

	private readonly Stream _stream;

	private readonly TransportInbox _inbox;

	private readonly Encoding _encoding;

	private readonly SemaphoreSlim _writeGate = new(1, 1);

	private readonly TaskCompletionSource _readerExited = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private readonly int _maxBufferedChars;

	private SshChannelProvider? _channels;

	private Task? _disposeTask;

	private int _closed;

	private int _disposed;

	private SshShellTransport(SshConnection connection, DeviceTransportRequest request)
	{
		_connection = connection;
		_shell = connection.Shell ?? throw new InvalidOperationException("The connection has no interactive shell.");
		_stream = _shell.Channel.Stream;
		_encoding = connection.Encoding;
		_maxBufferedChars = request.MaxBufferedOutputLength;
		_inbox = new TransportInbox(connection.Encoding, connection.TimeProvider, request.MaxBufferedOutputLength);
	}

	/// <inheritdoc/>
	public bool IsAlive
	{
		get
		{
			return Volatile.Read(ref _closed) == 0 && Volatile.Read(ref _disposed) == 0 && _connection.IsConnected && !_shell.Channel.Closed.IsCompleted;
		}
	}

	/// <summary>Gets the details the server presented when the connection was made.</summary>
	/// <value>The server version string and the host key.</value>
	internal DeviceConnectionDetails Details => _connection.Details;

	/// <inheritdoc/>
	DeviceConnectionDetails IDeviceConnectionDetailsSource.ConnectionDetails => Details;

	/// <summary>Gets the reader that moves the shell stream into the inbox.</summary>
	/// <value>A task that completes when the reader has stopped; for tests that prove the reader ends.</value>
	internal Task ReaderTask => _readerExited.Task;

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
			await _stream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			// A write that was cancelled while it was running left an unknown part of the text on the wire: the shell cannot be used any more.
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
	/// <remarks>Marks the transport closed and starts the teardown of the connection; see <see cref="SshConnection"/>.</remarks>
	public void Abort()
	{
		MarkClosed();
		_connection.Abort();
	}

	/// <inheritdoc/>
	/// <remarks>
	/// Idempotent and never throws. Tears the connection down (bounded by the close limit of the request), then waits for the reader, which the end of the connection woke. A reader that has not
	/// stopped by then is left behind and logged. Every call returns the same task, which completes when that close has finished, also a call that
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
		_ = _shell.Channel.Closed.ContinueWith(
			static (_, state) => ((SshShellTransport)state!).MarkClosedByDevice(),
			this,
			CancellationToken.None,
			TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default);
		_ = _connection.Lost.ContinueWith(
			static (_, state) => ((SshShellTransport)state!).MarkClosed(),
			this,
			CancellationToken.None,
			TaskContinuationOptions.OnlyOnRanToCompletion,
			TaskScheduler.Default);
		_ = Task.Run(() => ReadLoopAsync(CancellationToken.None), CancellationToken.None);
		_ = Task.Run(() => DrainErrorAsync(CancellationToken.None), CancellationToken.None);

		// A connection that is gone ends the waits at once. A channel that the device closed meanwhile still holds what the device sent before: the reader takes it and completes the inbox when the
		// stream ends.
		if (!_connection.IsConnected)
		{
			MarkClosed();
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "The reader owns its task: an exception that escaped it would be unobserved, and any failure of the stream means the channel is gone, which is recorded as a close.")]
	private async Task ReadLoopAsync(CancellationToken cancellationToken = default)
	{
		byte[] buffer = new byte[READ_BUFFER_SIZE];
		bool overflowed = false;
		try
		{
			while (true)
			{
				int read = await _stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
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

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "The drain owns its task: an exception that escaped it would be unobserved, and any failure of the stream means the channel is gone.")]
	private async Task DrainErrorAsync(CancellationToken cancellationToken = default)
	{
		try
		{
			await _shell.Channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR).CopyToAsync(Stream.Null, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}

	// The device closed the channel: the transport is closed, but the inbox stays open until the reader has queued what the stream still holds, because output the reader has not queued yet would be dropped
	// by a completed inbox.
	private void MarkClosedByDevice() => _ = Interlocked.Exchange(ref _closed, 1);

	private void MarkClosed()
	{
		_ = Interlocked.Exchange(ref _closed, 1);
		_inbox.Complete();
	}
}
