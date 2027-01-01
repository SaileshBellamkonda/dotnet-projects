// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Models;

using ILibraryChannel = GoldBull.Ssh.Channels.ISshChannel;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// A TCP connection from the device to a host and port on its side of the network, as an <see cref="ISshChannel"/>: a <c>direct-tcpip</c> channel (RFC 4254 section 7.2).
/// </summary>
/// <remarks>
/// <para>
/// Nothing listens on this machine: the data goes over the SSH connection only, and one task moves what arrives into a bounded <see cref="SshChannelBuffer"/>. The host key of an inner target is
/// pinned by the caller against the target it named.
/// </para>
/// <para>
/// A server that refuses the channel, or cannot reach the target, fails <see cref="OpenAsync"/>. Completing the writing direction sends the end of the file and leaves the reading direction open.
/// </para>
/// </remarks>
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed",
	Justification = "The channel does not own the connection (the connection owns the channel), and the write gate allocates no wait handle: disposing it while a write holds it would only turn the release of that write into a fault.")]
internal sealed class SshDirectTcpIpChannel : ISshChannel, IDisposable
{
	private const int PUMP_BUFFER_SIZE = 8192;

	private const string FAILED_MESSAGE = "The connection to the target through the device failed.";

	private readonly SshConnection _connection;

	private readonly ILibraryChannel _channel;

	private readonly SshChannelBuffer _input;

	private readonly int _maxBufferedBytes;

	private readonly SemaphoreSlim _writeGate = new(1, 1);

	private readonly TaskCompletionSource _pumpDone = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private int _released;

	private int _writingCompleted;

	// The calls that are completing the writing right now; writes are refused while there is one, so that none slips in behind the end of the input.
	private int _completing;

	private Task? _disposeTask;

	private SshDirectTcpIpChannel(SshConnection connection, ILibraryChannel channel, int maxBufferedBytes)
	{
		_connection = connection;
		_channel = channel;
		_maxBufferedBytes = maxBufferedBytes;
		_input = new SshChannelBuffer(maxBufferedBytes);
		Stream = new SshChannelStream(_input, WriteAsync);
	}

	/// <inheritdoc/>
	public SshChannelKind Kind => SshChannelKind.DirectTcpIp;

	/// <inheritdoc/>
	public Stream Stream { get; }

	/// <inheritdoc/>
	public Stream? ErrorStream => null;

	private bool IsReleased => Volatile.Read(ref _released) != 0;

	private bool IsWritingCompleted => Volatile.Read(ref _writingCompleted) != 0 || Volatile.Read(ref _completing) != 0;

	/// <summary>Opens a channel to a host and port on the device's side of the network.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="host">The target host, as the device resolves it.</param>
	/// <param name="port">The target port, from 1 to 65535.</param>
	/// <param name="options">The bounds of the channel.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the channel to open.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the open channel, registered with the connection.</returns>
	/// <exception cref="DeviceConnectTimeoutException">The channel did not open within <see cref="SshChannelOptions.OpenTimeout"/>.</exception>
	/// <exception cref="DeviceBusyException">The device refused the forwarding channel.</exception>
	/// <exception cref="DeviceConnectionException">The device cannot reach the target, or the connection is closed or failed.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	/// <remarks>The caller reserved a channel of the budget before calling; this method releases it on every failure.</remarks>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Ownership of the channel moves to the connection once it is registered; every failure path releases it here.")]
	internal static async Task<SshDirectTcpIpChannel> OpenAsync(SshConnection connection, string host, int port, SshChannelOptions options, CancellationToken cancellationToken)
	{
		using CancellationTokenSource timeout = new(options.OpenTimeout, connection.TimeProvider);
		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
		ILibraryChannel opened;
		try
		{
			opened = await SshTcpChannel.OpenAsync(connection.Client, host, port, linked.Token).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			connection.ReleaseChannel();
			cancellationToken.ThrowIfCancellationRequested();

			throw timeout.IsCancellationRequested
				? new DeviceConnectTimeoutException("Timed out opening a channel on the device.")
				: SshFailureMapper.MapChannelOpenFailure(ex, connection.IsConnected, SshChannelKind.DirectTcpIp);
		}

		SshDirectTcpIpChannel channel = new(connection, opened, options.MaxBufferedBytes);
		if (!connection.TryRegister(channel))
		{
			channel.ReleaseResources();
			connection.ReleaseChannel();
			throw new DeviceConnectionException("The device closed the connection.");
		}

		_ = Task.Run(() => channel.PumpAsync(CancellationToken.None), CancellationToken.None);
		return channel;
	}

	/// <inheritdoc/>
	public async ValueTask CompleteWritingAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		if (Volatile.Read(ref _writingCompleted) != 0)
		{
			return;
		}

		_ = Interlocked.Increment(ref _completing);
		try
		{
			await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
			try
			{
				await _channel.CompleteWritesAsync(cancellationToken).ConfigureAwait(false);

				// Set only now, so that a call that was cancelled can be made again.
				Volatile.Write(ref _writingCompleted, 1);
			}
			catch (Exception ex) when (ex is ObjectDisposedException or SshException or IOException or InvalidOperationException)
			{
				// The connection to the target is already gone: the end of the input is moot.
				Volatile.Write(ref _writingCompleted, 1);
				_ = ex;
			}
			finally
			{
				_ = _writeGate.Release();
			}
		}
		finally
		{
			_ = Interlocked.Decrement(ref _completing);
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

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "The pump owns its task: an exception that escaped it would be unobserved, and any failure of the stream means the channel is gone, which ends the data.")]
	private async Task PumpAsync(CancellationToken cancellationToken = default)
	{
		byte[] buffer = new byte[PUMP_BUFFER_SIZE];
		Exception? failure = null;
		try
		{
			while (true)
			{
				int read = await _channel.Stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
				if (read <= 0)
				{
					break;
				}

				if (!_input.TryWrite(buffer.AsSpan(0, read)))
				{
					SshLog.ChannelOverflow(_connection.Logger, "direct-tcpip", _connection.Host, _connection.Port, _maxBufferedBytes);
					_ = Close();
					break;
				}
			}
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			failure = IsReleased || ex is ObjectDisposedException ? null : new DeviceConnectionException(FAILED_MESSAGE, SshExceptionSanitizer.Sanitize(ex));
		}
		finally
		{
			_input.Complete(failure);
			_ = _pumpDone.TrySetResult();
		}
	}

	private async ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
	{
		if (IsWritingCompleted)
		{
			throw new InvalidOperationException("Writing to the channel was completed.");
		}

		await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			await _channel.Stream.WriteAsync(data, cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			// A write that was cancelled part way left an unknown part of the data on the wire: the channel cannot be used any more.
			_ = Close();
			throw;
		}
		catch (Exception ex) when (ex is ObjectDisposedException or SshException or IOException or InvalidOperationException)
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
				// The pump ends when the channel is closed, which the release above did.
			}
		}
		finally
		{
			_ = completion.TrySetResult();
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "Releasing must never throw, and a failure to close carries no information the caller can act on.")]
	private void ReleaseResources()
	{
		if (Interlocked.Exchange(ref _released, 1) != 0)
		{
			return;
		}

		_input.Complete();

		try
		{
			// Closing a channel does not wait for the peer.
			SshTaskObserver.ObserveFailure(_channel.DisposeAsync().AsTask());
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}
}
