// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.Versioning;
using System.Threading.Channels;

using GoldBull.Ssh.Server.Handlers;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Terminal;

/// <summary>A started program: moves its input and output, watches for its end and ends its processes.</summary>
/// <remarks>
/// <para>
/// The pipes of a console must be synchronous, so each is served by a thread of its own, which hands over through a
/// short queue: a full queue holds the program or the client back.
/// </para>
/// <para>Specification: RFC 4254 sections 6.7, 6.9 and 6.10; RFC 4335 section 3.</para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed class SshWindowsProgram : ISshSessionProgram
{
	private const int LARGEST_LEFTOVER = 1024 * 1024;
	private const int CHUNK = 32 * 1024;
	private const byte INTERRUPT_CHARACTER = 0x03;
	private static readonly TimeSpan QUIET = TimeSpan.FromMilliseconds(500);
	private static readonly TimeSpan KILL_WAIT = TimeSpan.FromSeconds(2);

	private readonly Lock _gate = new();
	private readonly SshWindowsSpawn.Started _started;
	private readonly bool _endChildren;
	private readonly TimeSpan _timeout;
	private readonly Channel<byte[]> _input = Channel.CreateBounded<byte[]>(1);
	private readonly CancellationTokenSource _stop = new();
	private readonly CancellationTokenSource _inputStop = new();
	private readonly TaskCompletionSource _exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private SshTerminalSize _size;
	private bool _resized;
	private Task? _closing;
	private bool _killed;
	private bool _disposed;

	private SshWindowsProgram(SshWindowsSpawn.Started started, SshTerminalOptions options, SshTerminalSize size)
	{
		_started = started;
		_endChildren = options.EndChildProcesses;
		_timeout = options.TerminationTimeout;
		_size = size;
	}

	public Task<SshSessionExit> Completion { get; private set; } = null!;

	// A program that runs already and cannot be looked after is ended, so that nothing is left.
	public static SshWindowsProgram Run(SshWindowsSpawn.Started started, SshTerminalOptions options, ISshServerSession session)
	{
		try
		{
			return Watch(started, options, session);
		}
		catch
		{
			_ = SshWindowsNative.TerminateJob(started.Job, 1);
			started.Output.Dispose();
			started.Errors?.Dispose();
			started.Input.Dispose();
			started.Console?.Dispose();
			started.Process.Dispose();
			started.Job.Dispose();

			throw;
		}
	}

	public ValueTask ResizeAsync(SshTerminalSize size, CancellationToken cancellationToken = default)
	{
		lock (_gate)
		{
			if (!_disposed && _closing is null && _started.Console is { } console)
			{
				// A zero keeps what was there.
				_size = new SshTerminalSize(size.Columns == 0 ? _size.Columns : size.Columns, size.Rows == 0 ? _size.Rows : size.Rows);
				_resized = true;
				_ = SshWindowsNative.ResizePseudoConsole(console, SshWindowsSpawn.Coordinates(_size));
			}
		}

		return ValueTask.CompletedTask;
	}

	// The interrupt key of the console, and ending the processes, are all Windows has; other signals are ignored.
	public async ValueTask SignalAsync(string signalName, CancellationToken cancellationToken = default)
	{
		if (signalName == SshSignalNames.INTERRUPT)
		{
			_ = await InterruptAsync(cancellationToken).ConfigureAwait(false);
		}
		else if (signalName == SshSignalNames.KILL)
		{
			lock (_gate)
			{
				if (!_disposed && !_exited.Task.IsCompleted)
				{
					_killed = true;
					Terminate();
				}
			}
		}
	}

	public ValueTask<bool> BreakAsync(TimeSpan length, CancellationToken cancellationToken = default) => InterruptAsync(cancellationToken);

	public async ValueTask DisposeAsync()
	{
		if (_disposed)
		{
			return;
		}

		if (!_exited.Task.IsCompleted)
		{
			// Closing the console tells its programs to end and gives them time; pipes have nothing of the kind.
			if (_started.Console is not null)
			{
				_ = CloseConsole();
				_ = await Task.WhenAny(_exited.Task, Task.Delay(_timeout)).ConfigureAwait(false);
			}

			Terminate();
			_ = await Task.WhenAny(_exited.Task, Task.Delay(KILL_WAIT)).ConfigureAwait(false);
		}
		else
		{
			_ = await Task.WhenAny(Completion, Task.Delay(KILL_WAIT)).ConfigureAwait(false);
		}

		await _inputStop.CancelAsync().ConfigureAwait(false);
		await _stop.CancelAsync().ConfigureAwait(false);
		_ = await Task.WhenAny(Completion, Task.Delay(KILL_WAIT)).ConfigureAwait(false);
		_ = Completion.Exception;

		lock (_gate)
		{
			_disposed = true;
		}

		_input.Writer.TryComplete();

		// Threads still blocked on a stream that a process left behind holds open.
		_ = SshWindowsNative.CancelIo(_started.Output, 0);
		_ = SshWindowsNative.CancelIo(_started.Input, 0);

		if (_started.Errors is { } errors)
		{
			_ = SshWindowsNative.CancelIo(errors, 0);
			errors.Dispose();
		}

		// The pipes before the console: closing it may wait until its output is read or closed.
		_started.Output.Dispose();
		_started.Input.Dispose();
		_ = await Task.WhenAny(CloseConsole(), Task.Delay(KILL_WAIT)).ConfigureAwait(false);
		_started.Process.Dispose();
		_started.Job.Dispose();
		_stop.Dispose();
		_inputStop.Dispose();
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The registration below frees the wait handle.")]
	private static SshWindowsProgram Watch(SshWindowsSpawn.Started started, SshTerminalOptions options, ISshServerSession session)
	{
		SshWindowsProgram program = new(started, options, session.Terminal?.Size ?? default);

		// A console does not tell whether it echoes, so what is typed is never taken for safe to record.
		if (started.Console is not null)
		{
			session.ReportEcho(static () => false);
		}

		// Held until the wait is over, so that the handle is not closed, and its number reused, under the wait.
		bool held = false;
		started.Process.DangerousAddRef(ref held);
		ProcessWait wait = new(started.Process);
		RegisteredWaitHandle? registration = null;
		registration = ThreadPool.RegisterWaitForSingleObject(wait, static (state, _) => ((TaskCompletionSource)state!).TrySetResult(), program._exited, Timeout.Infinite, executeOnlyOnce: true);
		_ = program._exited.Task.ContinueWith(
			_ =>
			{
				registration.Unregister(null);
				wait.Dispose();
				started.Process.DangerousRelease();
			},
			CancellationToken.None,
			TaskContinuationOptions.None,
			TaskScheduler.Default);
		program.Completion = program.RunAsync(session.Channel);

		return program;
	}

	private void Terminate()
	{
		// Without the children only the program ends; what it started stays in a job that no longer ends it.
		_ = _endChildren ? SshWindowsNative.TerminateJob(_started.Job, 1) : SshWindowsNative.TerminateProcess(_started.Process, 1);
	}

	// On a thread of its own, while the output is still read.
	private Task CloseConsole()
	{
		lock (_gate)
		{
			return _closing ??= _started.Console is { } console
				? Task.Factory.StartNew(console.Dispose, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)
				: Task.CompletedTask;
		}
	}

	private async ValueTask<bool> InterruptAsync(CancellationToken cancellationToken)
	{
		if (_started.Console is null || _disposed || _exited.Task.IsCompleted)
		{
			return false;
		}

		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(KILL_WAIT);

		try
		{
			await _input.Writer.WriteAsync([INTERRUPT_CHARACTER], limit.Token).ConfigureAwait(false);

			return true;
		}
		catch (Exception exception) when (exception is ChannelClosedException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
		{
			return false;
		}
	}

	private async Task<SshSessionExit> RunAsync(ISshChannel channel)
	{
		CancellationToken stop = _stop.Token;
		StartThread(WriteInput, "GoldBull.Ssh.Terminal.IO");
		Task input = PumpInputAsync(channel.Stream, _inputStop.Token);
		Task output = PumpOutputAsync(_started.Output, channel.Stream, stop);
		Task errors = _started.Errors is { } handle
			? PumpOutputAsync(handle, channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR), stop)
			: Task.CompletedTask;
		SshSessionExit exit;

		try
		{
			await _exited.Task.ConfigureAwait(false);
			exit = Exit();

			lock (_gate)
			{
				if (_endChildren && !_disposed)
				{
					_ = SshWindowsNative.TerminateJob(_started.Job, 1);
				}
			}

			// The console's output ends only once it is closed, and closing it flushes what it still holds.
			_ = CloseConsole();
			await Task.WhenAll(output, errors).ConfigureAwait(false);
		}
		finally
		{
			await _inputStop.CancelAsync().ConfigureAwait(false);
			await input.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			_input.Writer.TryComplete();
		}

		return exit;
	}

	private SshSessionExit Exit()
	{
		if (_killed)
		{
			return new SshSessionExit { SignalName = SshSignalNames.KILL };
		}

		return SshWindowsNative.GetExitCode(_started.Process, out uint code) ? new SshSessionExit { ExitStatus = code } : new SshSessionExit();
	}

	private static void StartThread(Action work, string name) =>
		new Thread(() => work()) { IsBackground = true, Name = name }.Start();

	private async Task PumpInputAsync(Stream source, CancellationToken cancellationToken)
	{
		byte[] buffer = new byte[4096];

		while (true)
		{
			int read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);

			if (read == 0)
			{
				// The writer closes a pipe to say so; a console has no end of input.
				if (_started.Console is null)
				{
					_input.Writer.TryComplete();
				}

				return;
			}

			await _input.Writer.WriteAsync(buffer[..read], cancellationToken).ConfigureAwait(false);
		}
	}

	// The thread that writes the program's input.
	private void WriteInput()
	{
		try
		{
			while (_input.Reader.WaitToReadAsync().AsTask().GetAwaiter().GetResult())
			{
				while (_input.Reader.TryRead(out byte[]? data))
				{
					for (int written = 0; written < data.Length;)
					{
						if (!SshWindowsNative.WriteFile(_started.Input, data.AsSpan(written), (uint)(data.Length - written), out uint count, 0))
						{
							// The program closed its input.
							_input.Writer.TryComplete();

							return;
						}

						written += (int)count;
					}
				}
			}

			if (_started.Console is null)
			{
				_started.Input.Dispose();
			}
		}
		catch (ObjectDisposedException)
		{
			// The program was disposed of.
		}
	}

	private async Task PumpOutputAsync(SafeFileHandle source, Stream destination, CancellationToken cancellationToken)
	{
		Channel<byte[]> queue = Channel.CreateBounded<byte[]>(2);
		StartThread(() => ReadOutput(source, queue.Writer), "GoldBull.Ssh.Terminal.IO");

		try
		{
			bool first = true;

			for (int leftover = LARGEST_LEFTOVER; leftover > 0;)
			{
				byte[]? data = await NextAsync(queue.Reader, cancellationToken).ConfigureAwait(false);

				if (data is null)
				{
					return;
				}

				if (first)
				{
					first = false;
					ApplyEarlyResize();
				}

				if (_exited.Task.IsCompleted)
				{
					leftover -= data.Length;
				}

				await destination.WriteAsync(data, cancellationToken).ConfigureAwait(false);
				await destination.FlushAsync(cancellationToken).ConfigureAwait(false);
			}
		}
		finally
		{
			// The thread then reads on and drops what it reads, which lets a console close.
			queue.Writer.TryComplete();
		}
	}

	// A console can lose a size given before its first program has attached; its first output shows that one has.
	private void ApplyEarlyResize()
	{
		lock (_gate)
		{
			if (_resized && !_disposed && _closing is null && _started.Console is { } console)
			{
				_ = SshWindowsNative.ResizePseudoConsole(console, SshWindowsSpawn.Coordinates(_size));
			}
		}
	}

	// Null at the end of the stream, or when the program ended and nothing came for a while.
	private async Task<byte[]?> NextAsync(ChannelReader<byte[]> queue, CancellationToken cancellationToken)
	{
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		Task<bool> ready = queue.WaitToReadAsync(stop.Token).AsTask();

		if (await Task.WhenAny(ready, _exited.Task).ConfigureAwait(false) != ready
			&& await Task.WhenAny(ready, Task.Delay(QUIET, stop.Token)).ConfigureAwait(false) != ready)
		{
			await stop.CancelAsync().ConfigureAwait(false);
			await ((Task)ready).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			cancellationToken.ThrowIfCancellationRequested();

			return null;
		}

		return await ready.ConfigureAwait(false) && queue.TryRead(out byte[]? data) ? data : null;
	}

	// The thread that reads one output stream, to its end.
	private static void ReadOutput(SafeFileHandle source, ChannelWriter<byte[]> queue)
	{
		byte[] buffer = new byte[CHUNK];
		bool wanted = true;

		try
		{
			while (SshWindowsNative.ReadFile(source, buffer, CHUNK, out uint read, 0))
			{
				if (wanted && read > 0)
				{
					try
					{
						queue.WriteAsync(buffer[..(int)read]).AsTask().GetAwaiter().GetResult();
					}
					catch (ChannelClosedException)
					{
						wanted = false;
					}
				}
			}
		}
		catch (ObjectDisposedException)
		{
			// The program was disposed of.
		}

		queue.TryComplete();
	}

	private sealed class ProcessWait : WaitHandle
	{
		public ProcessWait(SafeFileHandle process) =>
			SafeWaitHandle = new SafeWaitHandle(process.DangerousGetHandle(), ownsHandle: false);
	}
}
