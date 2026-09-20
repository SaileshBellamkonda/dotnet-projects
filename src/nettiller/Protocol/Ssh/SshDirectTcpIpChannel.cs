// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

using Renci.SshNet;
using Renci.SshNet.Common;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// A TCP connection from the device to a host and port on its side of the network, as an <see cref="ISshChannel"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>How it is carried.</b> The SSH library can open a <c>direct-tcpip</c> channel only on behalf of a forwarded port, which listens on a local socket. Each channel therefore gets a forwarded
/// port of its own, bound to the loopback interface on an ephemeral port, and this class connects to it and moves bytes between that socket and the bounded
/// <see cref="SshChannelBuffer"/>. The library accepts any number of connections on a forwarded port and offers no way to accept just one, so the listener exists, and can be reached by any
/// process on the same machine, from the moment the channel is opened until it is closed. Callers that tunnel something sensitive should treat a channel as local-machine trust; the
/// host key of the inner target is pinned by the caller against the target it named, never against the loopback address.
/// </para>
/// <para>
/// <b>Failure to reach the target.</b> The channel to the target is opened by the library after the loopback connection was accepted, so a target that refuses or a server that denies
/// forwarding shows up as the end of the stream, not as a failure of <see cref="OpenAsync"/>: the first read then fails with a <see cref="DeviceConnectionException"/> when the library
/// reported a reason, and returns zero bytes when it did not.
/// </para>
/// <para>
/// <b>Teardown.</b> When the client is disposed it stops every forwarded port and waits for the pending channels of each to finish, which they do only when the loopback socket closes. The
/// socket is therefore registered to be closed <i>before</i> the client (<see cref="SshConnection.TryRegisterBeforeClient"/>); the rest of the channel is released after it.
/// </para>
/// </remarks>
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed",
	Justification = "The channel does not own the connection (the connection owns the channel), and the write gate allocates no wait handle: disposing it while a write holds it would only turn the release of that write into a fault.")]
internal sealed class SshDirectTcpIpChannel : ISshChannel, IDisposable
{
	private const string LOOPBACK = "127.0.0.1";

	private const int PUMP_BUFFER_SIZE = 8192;

	private readonly SshConnection _connection;

	private readonly ForwardedPortLocal _forward;

	private readonly LoopbackSocket _socket;

	private readonly SshChannelBuffer _input;

	private readonly int _maxBufferedBytes;

	private readonly SemaphoreSlim _writeGate = new(1, 1);

	private readonly TaskCompletionSource _pumpDone = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private Exception? _failure;

	private int _released;

	private int _writingCompleted;

	private Task? _disposeTask;

	private SshDirectTcpIpChannel(SshConnection connection, string host, int port, int maxBufferedBytes)
	{
		_connection = connection;
		_maxBufferedBytes = maxBufferedBytes;
		_input = new SshChannelBuffer(maxBufferedBytes);
		_socket = new LoopbackSocket();
		_forward = new ForwardedPortLocal(LOOPBACK, 0, host, (uint)port);
		_forward.Exception += OnForwardException;
		Stream = new SshChannelStream(_input, WriteAsync);
	}

	/// <inheritdoc/>
	public SshChannelKind Kind => SshChannelKind.DirectTcpIp;

	/// <inheritdoc/>
	public Stream Stream { get; }

	/// <inheritdoc/>
	public Stream? ErrorStream => null;

	/// <summary>Opens a channel to a host and port on the device's side of the network.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="host">The target host, as the device resolves it.</param>
	/// <param name="port">The target port, from 1 to 65535.</param>
	/// <param name="options">The bounds of the channel.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the loopback connection.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the open channel, registered with the connection.</returns>
	/// <exception cref="DeviceConnectTimeoutException">The loopback connection was not made within <see cref="SshChannelOptions.OpenTimeout"/>.</exception>
	/// <exception cref="DeviceBusyException">The device refused the forwarding channel.</exception>
	/// <exception cref="DeviceConnectionException">The connection is closed or failed.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	/// <remarks>The caller reserved a channel of the budget before calling; this method releases it on every failure.</remarks>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Ownership of the channel moves to the connection once it is registered; every failure path releases it here.")]
	internal static async Task<SshDirectTcpIpChannel> OpenAsync(SshConnection connection, string host, int port, SshChannelOptions options, CancellationToken cancellationToken)
	{
		SshDirectTcpIpChannel channel = new(connection, host, port, options.MaxBufferedBytes);
		try
		{
			await channel.StartAsync(options.OpenTimeout, cancellationToken).ConfigureAwait(false);
			return channel;
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			channel.Abandon();
			throw;
		}
		catch (OperationCanceledException)
		{
			channel.Abandon();
			throw new DeviceConnectTimeoutException("Timed out opening a channel on the device.");
		}
		catch (NetTillerException)
		{
			channel.Abandon();
			throw;
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			channel.Abandon();
			throw SshFailureMapper.MapChannelOpenFailure(ex, connection.IsConnected);
		}
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The SSH library closes a forwarded connection as soon as its local end has finished writing, so this kind of channel has no half-close: completing the writing direction ends the whole
	/// channel, and data the target had not sent yet is lost. A caller that needs the reply after it signalled the end of its input must not use a forwarded connection for it; one that only
	/// wants to end the connection can use this call or dispose the channel, which behave alike.
	/// </remarks>
	public async ValueTask CompleteWritingAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		if (Interlocked.Exchange(ref _writingCompleted, 1) != 0)
		{
			return;
		}

		await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			_socket.ShutdownSend();
		}
		finally
		{
			_ = _writeGate.Release();
		}
	}

	/// <inheritdoc/>
	/// <remarks>Completes when the target ended the connection or the channel was closed; the result is empty for this kind of channel.</remarks>
	public async ValueTask<SshChannelExit> WaitForExitAsync(CancellationToken cancellationToken = default)
	{
		await _pumpDone.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
		return new SshChannelExit();
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => new(Close());

	/// <summary>Releases the resources of the channel without waiting for the device.</summary>
	/// <remarks>Called by the teardown of the connection; idempotent and never throws.</remarks>
	public void Dispose() => ReleaseResources();

	private async Task StartAsync(TimeSpan openTimeout, CancellationToken cancellationToken)
	{
		using CancellationTokenSource timeout = new(openTimeout, _connection.TimeProvider);
		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

		_connection.Client.AddForwardedPort(_forward);
		_forward.Start();

		await _socket.ConnectAsync(new IPEndPoint(IPAddress.Loopback, (int)_forward.BoundPort), linked.Token).ConfigureAwait(false);

		if (!_connection.TryRegisterBeforeClient(_socket) || !_connection.TryRegister(this))
		{
			throw new DeviceConnectionException("The device closed the connection.");
		}

		_ = Task.Run(PumpAsync, CancellationToken.None);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "The pump owns its task: an exception that escaped it would be unobserved, and any failure of the socket means the channel is gone, which ends the data.")]
	private async Task PumpAsync()
	{
		byte[] buffer = new byte[PUMP_BUFFER_SIZE];
		try
		{
			while (true)
			{
				int read = await _socket.ReadAsync(buffer).ConfigureAwait(false);
				if (read <= 0)
				{
					_input.Complete(Volatile.Read(ref _failure) is { } reason ? CreateTargetFailure(reason) : null);
					return;
				}

				if (!_input.TryWrite(buffer.AsSpan(0, read)))
				{
					SshLog.ChannelOverflow(_connection.Logger, "direct-tcpip", _connection.Host, _connection.Port, _maxBufferedBytes);
					_ = Close();
					return;
				}
			}
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			bool closedLocally = Volatile.Read(ref _released) != 0 || ex is ObjectDisposedException;
			_input.Complete(closedLocally ? null : CreateTargetFailure(Volatile.Read(ref _failure) ?? SshExceptionSanitizer.Sanitize(ex)));
		}
		finally
		{
			_ = _pumpDone.TrySetResult();
		}
	}

	private static DeviceConnectionException CreateTargetFailure(Exception reason) =>
		new("The connection to the target through the device failed.", reason);

	private void OnForwardException(object? sender, ExceptionEventArgs e) =>
		_ = Interlocked.CompareExchange(ref _failure, SshExceptionSanitizer.Sanitize(e.Exception), null);

	private async ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
	{
		if (Volatile.Read(ref _writingCompleted) != 0)
		{
			throw new InvalidOperationException("Writing to the channel was completed.");
		}

		await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			await _socket.WriteAsync(data, cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			// A write that was cancelled part way left an unknown part of the data on the wire: the channel cannot be used any more.
			_ = Close();
			throw;
		}
		catch (Exception ex) when (ex is ObjectDisposedException or IOException or SocketException or InvalidOperationException)
		{
			throw SshFailureMapper.MapOperationFailure(ex, "Writing to the channel failed because it was closed.");
		}
		finally
		{
			_ = _writeGate.Release();
		}
	}

	// Starts the close once and returns the task every caller waits for; the close is bounded by the close limit of the connection and never throws.
	private Task Close()
	{
		Task? existing = Volatile.Read(ref _disposeTask);
		if (existing is not null)
		{
			return existing;
		}

		TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
		existing = Interlocked.CompareExchange(ref _disposeTask, completion.Task, null);
		if (existing is not null)
		{
			return existing;
		}

		_ = CloseAsync(completion);
		return completion.Task;
	}

	private async Task CloseAsync(TaskCompletionSource completion)
	{
		try
		{
			_connection.Unregister(_socket);
			_connection.Unregister(this);
			bool finished = await _connection.Closer.RunAsync(ReleaseResources).ConfigureAwait(false);
			if (finished)
			{
				_connection.ReleaseChannel();
			}

			try
			{
				await _pumpDone.Task.WaitAsync(_connection.CloseTimeout, _connection.TimeProvider).ConfigureAwait(false);
			}
			catch (TimeoutException)
			{
				// The pump ends when the loopback socket is closed, which the release above did.
			}
		}
		finally
		{
			_ = completion.TrySetResult();
		}
	}

	/// <summary>Releases a channel that failed to open; the budget slot was reserved by the caller and is given back.</summary>
	private void Abandon()
	{
		ReleaseResources();
		_connection.Unregister(_socket);
		_connection.Unregister(this);
		_connection.ReleaseChannel();
		_input.Complete();
		_ = _pumpDone.TrySetResult();
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "Releasing must never throw: every resource is released even when an earlier one fails, and the failures carry no information the caller can act on.")]
	private void ReleaseResources()
	{
		if (Interlocked.Exchange(ref _released, 1) != 0)
		{
			return;
		}

		// The socket first: the forwarded port waits for it when it stops.
		_socket.Dispose();
		_input.Complete();

		try
		{
			_forward.Exception -= OnForwardException;
			_forward.Dispose();
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}

	/// <summary>The loopback end of the connection: a socket and its stream, closed in one quick step that never waits for the connection.</summary>
	private sealed class LoopbackSocket : IDisposable
	{
		private readonly Socket _socket = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };

		private NetworkStream? _stream;

		private int _disposed;

		internal async Task ConnectAsync(IPEndPoint endpoint, CancellationToken cancellationToken)
		{
			await _socket.ConnectAsync(endpoint, cancellationToken).ConfigureAwait(false);
			_stream = new NetworkStream(_socket, ownsSocket: false);
		}

		internal ValueTask<int> ReadAsync(Memory<byte> buffer) =>
			(_stream ?? throw new ObjectDisposedException(nameof(LoopbackSocket))).ReadAsync(buffer, CancellationToken.None);

		internal ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken) =>
			(_stream ?? throw new ObjectDisposedException(nameof(LoopbackSocket))).WriteAsync(data, cancellationToken);

		internal void ShutdownSend()
		{
			try
			{
				_socket.Shutdown(SocketShutdown.Send);
			}
			catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
			{
				// The connection is already gone: the end of the input is moot.
				_ = ex;
			}
		}

		public void Dispose()
		{
			if (Interlocked.Exchange(ref _disposed, 1) != 0)
			{
				return;
			}

			try
			{
				_socket.Shutdown(SocketShutdown.Both);
			}
			catch (Exception ex) when (ex is SocketException or ObjectDisposedException)
			{
				_ = ex;
			}

			_stream?.Dispose();
			_socket.Dispose();
		}
	}
}
