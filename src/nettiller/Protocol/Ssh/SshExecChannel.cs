// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Renci.SshNet;
using Renci.SshNet.Common;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// A command run on the device as an <see cref="ISshChannel"/>: standard output and standard error arrive through bounded buffers filled by one dedicated thread each, standard input is
/// written through the channel, and the exit status is known when the channel ends.
/// </summary>
/// <remarks>
/// <para>
/// The standard streams of the SSH library are blocking pipes without a limit and without back pressure, so each is pumped by a thread of its own into a <see cref="SshChannelBuffer"/> that
/// enforces <see cref="SshChannelOptions.MaxBufferedBytes"/>: a device that sends faster than the reader reads overflows the buffer, the channel is closed, and the next read fails with a
/// <see cref="DeviceOutputLimitExceededException"/>. Opening the channel is a synchronous wait inside the library, so it runs on the thread pool and the caller waits for it with a timeout and
/// a token; a call that is still blocked when the caller gives up is freed when the connection is torn down.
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

	private readonly SshConnection _connection;

	private readonly SshCommand _command;

	private readonly Stream? _stdin;

	private readonly Task _execution;

	private readonly int _maxBufferedBytes;

	private readonly SshChannelBuffer _output;

	private readonly SshChannelBuffer _error;

	private readonly SemaphoreSlim _writeGate = new(1, 1);

	private readonly TaskCompletionSource _outputDone = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private readonly TaskCompletionSource _errorDone = new(TaskCreationOptions.RunContinuationsAsynchronously);

	private int _released;

	private int _writingCompleted;

	private Task? _disposeTask;

	private SshExecChannel(SshConnection connection, SshCommand command, Stream? stdin, Task execution, int maxBufferedBytes)
	{
		_connection = connection;
		_command = command;
		_stdin = stdin;
		_execution = execution;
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
		Justification = "Ownership of the command moves to the channel; every failure path disposes it, or hands it to the continuation that disposes it when the blocked open returns.")]
	internal static async Task<SshExecChannel> OpenAsync(SshConnection connection, string command, SshChannelOptions options, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(connection);
		ArgumentNullException.ThrowIfNull(command);
		ArgumentNullException.ThrowIfNull(options);

		SshCommand sshCommand;
		try
		{
			sshCommand = connection.Client.CreateCommand(command, connection.Encoding);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			// The client refuses to create a command once it is no longer connected: nothing was opened yet, so only the reserved slot is given back.
			connection.ReleaseChannel();
			throw SshFailureMapper.MapChannelOpenFailure(ex, connection.IsConnected);
		}

		// ExecuteAsync opens the channel and sends the request synchronously and returns the task of the command's lifetime: it is started without unwrapping that task.
		Task<Task> start = Task.Factory.StartNew(() => sshCommand.ExecuteAsync(), CancellationToken.None, TaskCreationOptions.DenyChildAttach, TaskScheduler.Default);
		Task execution;
		try
		{
			execution = await start.WaitAsync(options.OpenTimeout, connection.TimeProvider, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is TimeoutException or OperationCanceledException)
		{
			ReleaseWhenOpenReturns(connection, start, sshCommand);
			if (ex is TimeoutException)
			{
				throw new DeviceConnectTimeoutException("Timed out opening a channel on the device.");
			}

			throw;
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			sshCommand.Dispose();
			connection.ReleaseChannel();
			throw SshFailureMapper.MapChannelOpenFailure(ex, connection.IsConnected);
		}

		ObserveFailure(execution);
		SshExecChannel channel = new(connection, sshCommand, TryCreateInput(sshCommand), execution, options.MaxBufferedBytes);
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
		if (Interlocked.Exchange(ref _writingCompleted, 1) != 0 || _stdin is null)
		{
			return;
		}

		try
		{
			// A write that is still sending holds the write gate, and the end of the input must follow its last byte, so the gate is taken before the stream is disposed.
			await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
			try
			{
				// Disposing the input stream sends the end of the input, which waits for the window of the device.
				Task dispose = Task.Run(_stdin.Dispose, CancellationToken.None);
				SshTaskObserver.ObserveFailure(dispose);
				await dispose.WaitAsync(cancellationToken).ConfigureAwait(false);
			}
			finally
			{
				_ = _writeGate.Release();
			}
		}
		catch (Exception ex) when (ex is ObjectDisposedException or SshException or IOException or InvalidOperationException)
		{
			// The command has ended on its own: there is nothing left to complete.
			_ = ex;
		}
	}

	/// <inheritdoc/>
	/// <exception cref="DeviceConnectionException">The connection failed before the command ended.</exception>
	/// <exception cref="ObjectDisposedException">The channel was closed locally before the command ended.</exception>
	public async ValueTask<SshChannelExit> WaitForExitAsync(CancellationToken cancellationToken = default)
	{
		try
		{
			await _execution.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (ObjectDisposedException) when (IsReleased)
		{
			throw new ObjectDisposedException(nameof(SshExecChannel));
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			throw SshFailureMapper.MapOperationFailure(ex, "The connection closed before the command ended.");
		}

		return new SshChannelExit { ExitStatus = _command.ExitStatus, ExitSignal = _command.ExitSignal };
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => new(Close());

	/// <summary>Releases the resources of the channel without waiting for the device.</summary>
	/// <remarks>Called by the teardown of the connection, after the client; idempotent and never throws.</remarks>
	public void Dispose() => ReleaseResources();

	private static void ObserveFailure(Task task) =>
		_ = task.ContinueWith(static finished => _ = finished.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);

	private static void ReleaseWhenOpenReturns(SshConnection connection, Task<Task> start, SshCommand command)
	{
		// The blocked open cannot be taken back: when it returns (the teardown of the connection frees it at the latest) the command is disposed and the channel handed back.
		_ = start.ContinueWith(
			finished =>
			{
				if (finished.IsCompletedSuccessfully)
				{
					ObserveFailure(finished.Result);
				}
				else
				{
					_ = finished.Exception;
				}

				command.Dispose();
				connection.ReleaseChannel();
			},
			CancellationToken.None,
			TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default);
	}

	private static Stream? TryCreateInput(SshCommand command)
	{
		try
		{
			return command.CreateInputStream();
		}
		catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
		{
			// The input stream exists only while the command runs: a command that already ended has no standard input.
			return null;
		}
	}

	private void StartPumps()
	{
		StartPump(_command.OutputStream, _output, _outputDone, "nt-ssh-exec-out");
		StartPump(_command.ExtendedOutputStream, _error, _errorDone, "nt-ssh-exec-err");
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "A pump owns its thread: an exception that escaped it would end the process, and any failure of the stream means the channel is gone, which ends the data.")]
	private void StartPump(Stream source, SshChannelBuffer target, TaskCompletionSource done, string name)
	{
		void Pump()
		{
			byte[] buffer = new byte[PUMP_BUFFER_SIZE];
			try
			{
				while (true)
				{
					int read = source.Read(buffer, 0, buffer.Length);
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
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				_ = ex;
			}
			finally
			{
				target.Complete();
				_ = done.TrySetResult();
			}
		}

		Thread thread = new(Pump)
		{
			IsBackground = true,
			Name = name,
		};
		thread.Start();
	}

	private void OnOverflow()
	{
		SshLog.ChannelOverflow(_connection.Logger, "exec", _connection.Host, _connection.Port, _maxBufferedBytes);
		_ = Close();
	}

	private async ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
	{
		Stream stdin = _stdin ?? throw new DeviceConnectionException("The command has ended; nothing can be written to it.");
		if (Volatile.Read(ref _writingCompleted) != 0)
		{
			throw new InvalidOperationException("Writing to the channel was completed.");
		}

		byte[] copy = data.ToArray();
		await _writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
		if (Volatile.Read(ref _writingCompleted) != 0)
		{
			// The writing was completed while this write waited for the gate: the input stream is gone or going.
			_ = _writeGate.Release();
			throw new InvalidOperationException("Writing to the channel was completed.");
		}

		try
		{
			// The send waits for the window of the device without observing a token, so it runs on the pool; a write that is cancelled while it runs left an unknown part of the data on the
			// wire, which is why it closes the channel.
			Task write = Task.Run(
				() =>
				{
					stdin.Write(copy, 0, copy.Length);
					stdin.Flush();
				},
				CancellationToken.None);
			SshTaskObserver.ObserveFailure(write);
			await write.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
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
				await Task.WhenAll(_outputDone.Task, _errorDone.Task).WaitAsync(_connection.CloseTimeout, _connection.TimeProvider).ConfigureAwait(false);
			}
			catch (TimeoutException)
			{
				// The pumps end when the pipes of the command are disposed; a pump that does not is left behind with the abandoned close.
			}
		}
		finally
		{
			_ = completion.TrySetResult();
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "Releasing must never throw: every resource is released even when an earlier one fails, and the failures carry no information the caller can act on.")]
	private void ReleaseResources()
	{
		if (Interlocked.Exchange(ref _released, 1) != 0)
		{
			return;
		}

		_output.Complete();
		_error.Complete();

		try
		{
			_stdin?.Dispose();
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}

		try
		{
			_command.Dispose();
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}
}
