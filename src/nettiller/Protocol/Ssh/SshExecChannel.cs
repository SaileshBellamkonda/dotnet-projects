// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;

using GoldBull.Ssh.Channels;
using GoldBull.Ssh.Client.Sessions;
using GoldBull.Ssh.Models;

using ILibraryChannel = GoldBull.Ssh.Channels.ISshChannel;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// A command run on the device as an <see cref="ISshChannel"/>: standard output and standard error are moved into bounded buffers by one task each, standard input is written through the
/// channel, and the exit status is known when the channel ends.
/// </summary>
/// <remarks>
/// <para>
/// The client takes data from the device as fast as it is read, so each stream is read at once into a <see cref="SshChannelBuffer"/> that enforces <see cref="SshChannelOptions.MaxBufferedBytes"/>: a
/// device that sends faster than the reader reads overflows the buffer, the channel is closed, and the next read fails with a <see cref="DeviceOutputLimitExceededException"/>. Opening the channel is
/// bounded by <see cref="SshChannelOptions.OpenTimeout"/> and the token of the caller.
/// </para>
/// <para>
/// The answer to the request that starts the command is waited for and not judged, so a command the device refuses looks like a command that sends nothing; the caller finds it by its own time limit.
/// </para>
/// <para>
/// The channel counts against the budget of the connection from the moment it is reserved until it is closed (or, when the close was abandoned, until the connection ends).
/// </para>
/// </remarks>
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed",
	Justification = "The channel does not own the connection (the connection owns the channel), and the write gate allocates no wait handle: disposing it while a write holds it would only turn the release of that write into a fault.")]
internal sealed class SshExecChannel : ISshChannel, IDisposable
{
	private const int PUMP_BUFFER_SIZE = 8192;

	private const string EXEC_REQUEST = "exec";

	private const string LOST_MESSAGE = "The connection closed before the command ended.";

	private readonly SshConnection _connection;

	private readonly ILibraryChannel _channel;

	private readonly int _maxBufferedBytes;

	private readonly SshChannelBuffer _output;

	private readonly SshChannelBuffer _error;

	private readonly SemaphoreSlim _writeGate = new(1, 1);

	private readonly TaskCompletionSource _outputDone = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private readonly TaskCompletionSource _errorDone = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private readonly TaskCompletionSource _releasedSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private int _released;

	private int _writingCompleted;

	// The calls that are completing the writing right now; writes are refused while there is one, so that none slips in behind the end of the input.
	private int _completing;

	private Task? _disposeTask;

	private SshExecChannel(SshConnection connection, ILibraryChannel channel, int maxBufferedBytes)
	{
		_connection = connection;
		_channel = channel;
		_maxBufferedBytes = maxBufferedBytes;
		_output = new SshChannelBuffer(maxBufferedBytes);
		_error = new SshChannelBuffer(maxBufferedBytes);
		Stream = new SshChannelStream(_output, WriteAsync);
		ErrorStream = new SshChannelStream(_error, null);
	}

	/// <inheritdoc/>
	public SshChannelKind Kind => SshChannelKind.Exec;

	/// <inheritdoc/>
	public Stream Stream { get; }

	/// <inheritdoc/>
	public Stream? ErrorStream { get; }

	private bool IsReleased => Volatile.Read(ref _released) != 0;

	private bool IsWritingCompleted => Volatile.Read(ref _writingCompleted) != 0 || Volatile.Read(ref _completing) != 0;

	/// <summary>Opens a channel that runs a command.</summary>
	/// <param name="connection">The connection.</param>
	/// <param name="command">The command text.</param>
	/// <param name="options">The bounds of the channel.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the channel to open.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the open channel, registered with the connection.</returns>
	/// <exception cref="DeviceConnectTimeoutException">The channel did not open within <see cref="SshChannelOptions.OpenTimeout"/>.</exception>
	/// <exception cref="DeviceBusyException">The device refused another channel.</exception>
	/// <exception cref="DeviceConnectionException">The connection is closed or failed.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	/// <remarks>The caller reserved a channel of the budget before calling; this method releases it on every failure.</remarks>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Ownership of the library channel moves to the returned channel; every failure path disposes it.")]
	internal static async Task<SshExecChannel> OpenAsync(SshConnection connection, string command, SshChannelOptions options, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(connection);
		ArgumentNullException.ThrowIfNull(command);
		ArgumentNullException.ThrowIfNull(options);

		using CancellationTokenSource timeout = new(options.OpenTimeout, connection.TimeProvider);
		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
		Task<ILibraryChannel>? start = null;
		ILibraryChannel opened;
		try
		{
			linked.Token.ThrowIfCancellationRequested();
			start = StartAsync(connection, command, linked.Token);
			opened = await start.WaitAsync(linked.Token).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			ReleaseWhenOpenReturns(connection, start);
			cancellationToken.ThrowIfCancellationRequested();

			throw timeout.IsCancellationRequested
				? new DeviceConnectTimeoutException("Timed out opening a channel on the device.")
				: SshFailureMapper.MapChannelOpenFailure(ex, connection.IsConnected, SshChannelKind.Exec);
		}

		SshExecChannel channel = new(connection, opened, options.MaxBufferedBytes);
		if (!connection.TryRegister(channel))
		{
			channel.ReleaseResources();
			connection.ReleaseChannel();
			throw new DeviceConnectionException("The device closed the connection.");
		}

		channel.StartPumps();
		return channel;
	}

	/// <inheritdoc/>
	public async ValueTask CompleteWritingAsync(CancellationToken cancellationToken = default)
	{
		if (Volatile.Read(ref _writingCompleted) != 0)
		{
			return;
		}

		_ = Interlocked.Increment(ref _completing);
		try
		{
			// A write that is still sending holds the write gate, and the end of the input must follow its last byte, so the gate is taken first.
			await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
			try
			{
				await _channel.CompleteWritesAsync(cancellationToken).ConfigureAwait(false);

				// Set only now, so that a call that was cancelled can be made again.
				Volatile.Write(ref _writingCompleted, 1);
			}
			catch (Exception ex) when (ex is ObjectDisposedException or SshException or IOException or InvalidOperationException)
			{
				// The command has ended on its own: there is nothing left to complete.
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
	/// <exception cref="DeviceConnectionException">The connection failed before the command ended.</exception>
	/// <exception cref="ObjectDisposedException">The channel was closed locally before the command ended.</exception>
	public async ValueTask<SshChannelExit> WaitForExitAsync(CancellationToken cancellationToken = default)
	{
		// A channel that was closed here is not told by the peer that it ended, so the release ends the wait as well.
		await Task.WhenAny(_channel.Closed, _releasedSignal.Task).WaitAsync(cancellationToken).ConfigureAwait(false);

		if ((_channel as ISshSessionExitSource)?.ProgramExit is { } exit)
		{
			return new SshChannelExit { ExitStatus = (int?)exit.ExitStatus, ExitSignal = exit.SignalName };
		}

		if (SshConnection.HasEnded(_connection.Client))
		{
			throw new DeviceConnectionException(LOST_MESSAGE);
		}

		ObjectDisposedException.ThrowIf(!_channel.Closed.IsCompleted, this);
		return new SshChannelExit();
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => new(Close());

	/// <summary>Releases the resources of the channel without waiting for the device.</summary>
	/// <remarks>Called by the teardown of the connection; idempotent and never throws.</remarks>
	public void Dispose() => ReleaseResources();

	// Opens the channel and sends the command. An open the caller gave up on is abandoned: the library closes a channel the device grants later. No command is sent for it.
	private static async Task<ILibraryChannel> StartAsync(SshConnection connection, string command, CancellationToken cancellationToken)
	{
		ILibraryChannel channel = await connection.Client.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: cancellationToken).ConfigureAwait(false);
		try
		{
			cancellationToken.ThrowIfCancellationRequested();
			// Asked for before the command starts: what arrives for a stream nobody asked for is discarded.
			_ = channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR);
			try
			{
				_ = await channel.SendRequestAsync(Command(command, connection.Encoding), cancellationToken).ConfigureAwait(false);
			}
			catch (SshException ex) when (ex is not SshDisconnectedException && !SshConnection.HasEnded(connection.Client))
			{
				// A server may run a short command and close the channel before it answers the request. What it sent is still there to read, so that is not a failed open.
				_ = ex;
			}

			return channel;
		}
		catch
		{
			await channel.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}

	// The reserved slot of the budget comes back once the abandoned open has ended, which does not take an answer of the device.
	private static void ReleaseWhenOpenReturns(SshConnection connection, Task<ILibraryChannel>? start)
	{
		if (start is null)
		{
			connection.ReleaseChannel();
			return;
		}

		_ = start.ContinueWith(
			static (finished, state) =>
			{
				if (finished.IsCompletedSuccessfully)
				{
					SshTaskObserver.ObserveFailure(finished.Result.DisposeAsync().AsTask());
				}
				else
				{
					_ = finished.Exception;
				}

				((SshConnection)state!).ReleaseChannel();
			},
			connection,
			CancellationToken.None,
			TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default);
	}

	// The command goes to the device in the text encoding of the connection (RFC 4254 section 6.5).
	private static SshRequest Command(string command, Encoding encoding)
	{
		int length = encoding.GetByteCount(command);
		byte[] data = new byte[sizeof(int) + length];
		BinaryPrimitives.WriteInt32BigEndian(data, length);
		_ = encoding.GetBytes(command, data.AsSpan(sizeof(int)));
		return new SshRequest(EXEC_REQUEST, data, WantReply: true);
	}

	private void StartPumps()
	{
		Stream error = _channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR);
		_ = Task.Run(() => PumpAsync(_channel.Stream, _output, _outputDone, CancellationToken.None), CancellationToken.None);
		_ = Task.Run(() => PumpAsync(error, _error, _errorDone, CancellationToken.None), CancellationToken.None);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "A pump owns its task: an exception that escaped it would be unobserved, and any failure of the stream means the channel is gone, which ends the data.")]
	private async Task PumpAsync(Stream source, SshChannelBuffer target, TaskCompletionSource done, CancellationToken cancellationToken = default)
	{
		byte[] buffer = new byte[PUMP_BUFFER_SIZE];
		Exception? failure = null;
		try
		{
			while (true)
			{
				int read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
				if (read <= 0)
				{
					break;
				}

				if (!target.TryWrite(buffer.AsSpan(0, read)))
				{
					OnOverflow();
					break;
				}
			}
		}
		catch (SshDisconnectedException ex)
		{
			failure = IsReleased ? null : SshFailureMapper.MapOperationFailure(ex, LOST_MESSAGE);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
		finally
		{
			target.Complete(failure);
			_ = done.TrySetResult();
		}
	}

	private void OnOverflow()
	{
		SshLog.ChannelOverflow(_connection.Logger, "exec", _connection.Host, _connection.Port, _maxBufferedBytes);
		_ = Close();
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
			if (IsWritingCompleted)
			{
				// The writing was completed while this write waited for the gate.
				throw new InvalidOperationException("Writing to the channel was completed.");
			}

			try
			{
				await _channel.Stream.WriteAsync(data, cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				// A write that was cancelled while it ran left an unknown part of the data on the wire, which is why it closes the channel.
				_ = Close();
				throw;
			}
			catch (Exception ex) when (ex is ObjectDisposedException or SshException or IOException or InvalidOperationException)
			{
				throw SshFailureMapper.MapOperationFailure(ex, "Writing to the channel failed because it was closed.");
			}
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
				await Task.WhenAll(_outputDone.Task, _errorDone.Task).WaitAsync(_connection.CloseTimeout, _connection.TimeProvider).ConfigureAwait(false);
			}
			catch (TimeoutException)
			{
				// The pumps end when the channel is closed; a pump that does not is left behind with the abandoned close.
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

		_output.Complete();
		_error.Complete();
		_ = _releasedSignal.TrySetResult();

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
