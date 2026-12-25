// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using GoldBull.Ssh.Server.Handlers;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Terminal;

/// <summary>A started program: moves its input and output, watches for its end and ends its processes.</summary>
/// <remarks>
/// <para>
/// The program is not reaped before the session's processes were dealt with. Until then the system gives its identifier,
/// which names its session and process group, to no other process.
/// </para>
/// <para>Specification: RFC 4254 sections 6.7, 6.9 and 6.10; RFC 4335 section 3.</para>
/// </remarks>
[SupportedOSPlatform("linux")]
internal sealed class SshLinuxProgram : ISshSessionProgram
{
	// What a program left in the buffers is small and there at once; more comes from a process left behind.
	private const int LARGEST_LEFTOVER = 1024 * 1024;
	private static readonly TimeSpan QUIET = TimeSpan.FromMilliseconds(100);
	private static readonly TimeSpan KILL_WAIT = TimeSpan.FromSeconds(2);

	private readonly Lock _gate = new();
	private readonly SshLinuxSpawn.Started _started;
	private readonly bool _endChildren;
	private readonly TimeSpan _timeout;
	private readonly SshLinuxDescriptorPoller _poller;
	private readonly CancellationTokenSource _stop = new();
	private readonly CancellationTokenSource _inputStop = new();
	private readonly TaskCompletionSource _exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private SshTerminalSize _size;
	private bool _reaped;
	private bool _disposed;

	private SshLinuxProgram(SshLinuxSpawn.Started started, SshTerminalOptions options, SshTerminalSize size, SshLinuxDescriptorPoller poller)
	{
		_started = started;
		_endChildren = options.EndChildProcesses;
		_timeout = options.TerminationTimeout;
		_size = size;
		_poller = poller;
	}

	public Task<SshSessionExit> Completion { get; private set; } = null!;

	private SafeFileHandle? Terminal => _started.Errors is null ? _started.Input : null;

	// A program that runs already and cannot be looked after is killed, so that nothing is left.
	public static SshLinuxProgram Run(SshLinuxSpawn.Started started, SshTerminalOptions options, ISshServerSession session)
	{
		try
		{
			return Watch(started, options, session);
		}
		catch
		{
			_ = SshLinuxNative.Kill(-started.Process, SshLinuxNative.SIGKILL);
			_ = SshLinuxNative.WaitProcess(started.Process, out _, 0);
			started.Input.Dispose();
			started.Output.Dispose();
			started.Errors?.Dispose();

			throw;
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The program owns the poller.")]
	private static SshLinuxProgram Watch(SshLinuxSpawn.Started started, SshTerminalOptions options, ISshServerSession session)
	{
		SshLinuxProgram program = new(started, options, session.Terminal?.Size ?? default, new SshLinuxDescriptorPoller());

		// Before the first input is read, so that a password typed with echo off is never recorded.
		if (program.Terminal is { } terminal)
		{
			session.ReportEcho(() => !terminal.IsClosed && SshLinuxSpawn.Echoes(terminal));
		}

		new Thread(program.WaitForExit) { IsBackground = true, Name = "GoldBull.Ssh.Terminal.Wait" }.Start();
		program.Completion = program.RunAsync(session.Channel);

		return program;
	}

	public ValueTask ResizeAsync(SshTerminalSize size, CancellationToken cancellationToken = default)
	{
		lock (_gate)
		{
			if (!_disposed && Terminal is { } terminal)
			{
				// A zero keeps what was there.
				_size = new SshTerminalSize(
					size.Columns == 0 ? _size.Columns : size.Columns,
					size.Rows == 0 ? _size.Rows : size.Rows,
					size.PixelWidth == 0 ? _size.PixelWidth : size.PixelWidth,
					size.PixelHeight == 0 ? _size.PixelHeight : size.PixelHeight);
				SshLinuxSpawn.Resize(terminal, _size);
			}
		}

		return ValueTask.CompletedTask;
	}

	public ValueTask SignalAsync(string signalName, CancellationToken cancellationToken = default)
	{
		int signal = SignalNumber(signalName);

		if (signal != 0)
		{
			_ = SignalForeground(signal);
		}

		return ValueTask.CompletedTask;
	}

	// There is no serial line, so a break is the attention signal.
	public ValueTask<bool> BreakAsync(TimeSpan length, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(SignalForeground(SshLinuxNative.SIGINT));

	public async ValueTask DisposeAsync()
	{
		lock (_gate)
		{
			if (_disposed)
			{
				return;
			}
		}

		if (!_exited.Task.IsCompleted)
		{
			await EndProcessesAsync(_endChildren).ConfigureAwait(false);
		}
		else if (!Completion.IsCompleted)
		{
			// Give what already runs of the end its time, before the streams are cut.
			_ = await Task.WhenAny(Completion, Task.Delay(_timeout + KILL_WAIT)).ConfigureAwait(false);
		}

		await _inputStop.CancelAsync().ConfigureAwait(false);
		await _stop.CancelAsync().ConfigureAwait(false);

		// Bounded: a process the server may not kill, one that changed its account, can outlive everything here.
		_ = await Task.WhenAny(Completion, Task.Delay(KILL_WAIT)).ConfigureAwait(false);
		_ = Completion.Exception;

		lock (_gate)
		{
			_disposed = true;
		}

		_poller.Dispose();
		_started.Input.Dispose();
		_started.Output.Dispose();
		_started.Errors?.Dispose();
		_stop.Dispose();
		_inputStop.Dispose();
	}

	private static int SignalNumber(string name) => name switch
	{
		SshSignalNames.ABORT => 6,
		SshSignalNames.ALARM => 14,
		SshSignalNames.FLOATING_POINT => 8,
		SshSignalNames.HANG_UP => 1,
		SshSignalNames.ILLEGAL_INSTRUCTION => 4,
		SshSignalNames.INTERRUPT => 2,
		SshSignalNames.KILL => 9,
		SshSignalNames.PIPE => 13,
		SshSignalNames.QUIT => 3,
		SshSignalNames.SEGMENTATION_VIOLATION => 11,
		SshSignalNames.TERMINATE => 15,
		SshSignalNames.USER_1 => 10,
		SshSignalNames.USER_2 => 12,
		_ => 0,
	};

	private bool SignalForeground(int signal)
	{
		lock (_gate)
		{
			if (_disposed || _reaped || _exited.Task.IsCompleted)
			{
				return false;
			}

			int group = Terminal is { } terminal ? SshLinuxNative.ForegroundGroup(terminal) : _started.Process;

			// Never 0 or 1: the negative of those names the server's own group or every process.
			return SshLinuxNative.Kill(-(group > 1 ? group : _started.Process), signal) == 0;
		}
	}

	private void WaitForExit()
	{
		// waitid(2); a siginfo_t has 128 bytes (bits/types/siginfo_t.h).
		// A siginfo_t, which is not read: the status comes with the reaping.
		Span<byte> information = stackalloc byte[128];

		while (SshLinuxNative.WaitId(SshLinuxNative.P_PID, _started.Process, information, SshLinuxNative.WEXITED | SshLinuxNative.WNOWAIT) != 0)
		{
			if (Marshal.GetLastPInvokeError() != SshLinuxNative.EINTR)
			{
				// Something else reaped it, so its identifier may name another process: nothing is signalled any more.
				lock (_gate)
				{
					_reaped = true;
				}

				break;
			}
		}

		_exited.TrySetResult();
	}

	private async Task<SshSessionExit> RunAsync(ISshChannel channel)
	{
		CancellationToken stop = _stop.Token;
		Task input = PumpInputAsync(channel.Stream, _inputStop.Token);
		Task output = PumpOutputAsync(_started.Output, channel.Stream, stop);
		Task errors = _started.Errors is { } handle
			? PumpOutputAsync(handle, channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR), stop)
			: Task.CompletedTask;
		int? status = null;

		try
		{
			await _exited.Task.ConfigureAwait(false);

			if (_endChildren)
			{
				await EndProcessesAsync(every: true).ConfigureAwait(false);
			}

			await Task.WhenAll(output, errors).ConfigureAwait(false);
		}
		finally
		{
			// First, so that the program is reaped whatever becomes of the input.
			status = Reap();
			await _inputStop.CancelAsync().ConfigureAwait(false);
			await input.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		}

		return Exit(status);
	}

	private int? Reap()
	{
		lock (_gate)
		{
			_reaped = true;

			// Fails when something else of the process reaps every child; the status is then unknown.
			return SshLinuxNative.WaitProcess(_started.Process, out int status, 0) == _started.Process ? status : null;
		}
	}

	private static SshSessionExit Exit(int? status)
	{
		if (status is not int value)
		{
			return new SshSessionExit();
		}

		// The status of wait(2), as bits/waitstatus.h takes it apart; the signal numbers are those of asm-generic/signal.h.
		int signal = value & 0x7F;

		if (signal == 0)
		{
			return new SshSessionExit { ExitStatus = (uint)((value >> 8) & 0xFF) };
		}

		string? name = signal switch
		{
			6 => SshSignalNames.ABORT,
			14 => SshSignalNames.ALARM,
			8 => SshSignalNames.FLOATING_POINT,
			1 => SshSignalNames.HANG_UP,
			4 => SshSignalNames.ILLEGAL_INSTRUCTION,
			2 => SshSignalNames.INTERRUPT,
			9 => SshSignalNames.KILL,
			13 => SshSignalNames.PIPE,
			3 => SshSignalNames.QUIT,
			11 => SshSignalNames.SEGMENTATION_VIOLATION,
			15 => SshSignalNames.TERMINATE,
			10 => SshSignalNames.USER_1,
			12 => SshSignalNames.USER_2,
			_ => null,
		};

		// A signal without a name in the protocol is reported as shells report it.
		return name is null
			? new SshSessionExit { ExitStatus = (uint)(128 + signal) }
			: new SshSessionExit { SignalName = name, CoreDumped = (value & 0x80) != 0 };
	}

	private async Task PumpInputAsync(Stream source, CancellationToken cancellationToken)
	{
		byte[] buffer = new byte[4096];

		while (true)
		{
			int read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);

			if (read == 0)
			{
				// A pipe closes to say so; a terminal has no end of input.
				if (Terminal is null)
				{
					_started.Input.Dispose();
				}

				return;
			}

			for (int written = 0; written < read;)
			{
				await _poller.WaitAsync(_started.Input, SshLinuxNative.POLLOUT, cancellationToken).ConfigureAwait(false);
				nint count = SshLinuxNative.Write(_started.Input, buffer.AsSpan(written, read - written), read - written);

				if (count >= 0)
				{
					written += (int)count;
				}
				else if (Marshal.GetLastPInvokeError() is not (SshLinuxNative.EAGAIN or SshLinuxNative.EINTR))
				{
					// The program closed its input.
					return;
				}
			}
		}
	}

	private async Task PumpOutputAsync(SafeFileHandle descriptor, Stream destination, CancellationToken cancellationToken)
	{
		byte[] buffer = new byte[32 * 1024];
		int leftover = LARGEST_LEFTOVER;

		while (leftover > 0 && await ReadableAsync(descriptor, cancellationToken).ConfigureAwait(false))
		{
			nint count = SshLinuxNative.Read(descriptor, buffer, buffer.Length);

			if (count < 0 && Marshal.GetLastPInvokeError() is SshLinuxNative.EAGAIN or SshLinuxNative.EINTR)
			{
				continue;
			}

			// The end, or for a terminal the error that says nothing holds its other side any more.
			if (count <= 0)
			{
				return;
			}

			if (_exited.Task.IsCompleted)
			{
				leftover -= (int)count;
			}

			await destination.WriteAsync(buffer.AsMemory(0, (int)count), cancellationToken).ConfigureAwait(false);
			await destination.FlushAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	// False when the program ended and nothing came for a while: what holds the stream open now was left behind.
	private async Task<bool> ReadableAsync(SafeFileHandle descriptor, CancellationToken cancellationToken)
	{
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		Task ready = _poller.WaitAsync(descriptor, SshLinuxNative.POLLIN, stop.Token);

		if (await Task.WhenAny(ready, _exited.Task).ConfigureAwait(false) != ready
			&& await Task.WhenAny(ready, Task.Delay(QUIET, stop.Token)).ConfigureAwait(false) != ready)
		{
			await stop.CancelAsync().ConfigureAwait(false);
			_ = await Task.WhenAny(ready).ConfigureAwait(false);
			cancellationToken.ThrowIfCancellationRequested();

			return false;
		}

		await ready.ConfigureAwait(false);

		return true;
	}

	// Hangs up, waits, then kills: the whole session, or only the program's own and its terminal's foreground group.
	private async Task EndProcessesAsync(bool every)
	{
		Send(every, SshLinuxNative.SIGHUP);
		Send(every, SshLinuxNative.SIGCONT);

		if (await GoneAsync(every, _timeout, signal: 0).ConfigureAwait(false))
		{
			return;
		}

		_ = await GoneAsync(every, KILL_WAIT, SshLinuxNative.SIGKILL).ConfigureAwait(false);
	}

	private async Task<bool> GoneAsync(bool every, TimeSpan within, int signal)
	{
		long started = TimeProvider.System.GetTimestamp();

		while (true)
		{
			if (signal != 0)
			{
				Send(every, signal);
			}

			lock (_gate)
			{
				if (_reaped || Members(every).Count == 0)
				{
					return true;
				}
			}

			if (TimeProvider.System.GetElapsedTime(started) >= within)
			{
				return false;
			}

			await Task.Delay(20).ConfigureAwait(false);
		}
	}

	private void Send(bool every, int signal)
	{
		lock (_gate)
		{
			// After the reaping the identifier may name another process.
			if (_reaped)
			{
				return;
			}

			// The group at once, so that none of it can fork between being listed and being signalled.
			_ = SshLinuxNative.Kill(-_started.Process, signal);

			foreach (int process in Members(every))
			{
				_ = SshLinuxNative.Kill(process, signal);
			}
		}
	}

	// The living processes of the session, or of its first and its foreground group, from the stat files of proc(5).
	private List<int> Members(bool every)
	{
		int foreground = !every && !_disposed && Terminal is { } terminal ? SshLinuxNative.ForegroundGroup(terminal) : 0;
		List<int> members = [];

		foreach (string path in Directory.EnumerateDirectories("/proc"))
		{
			if (!int.TryParse(Path.GetFileName(path.AsSpan()), NumberStyles.None, CultureInfo.InvariantCulture, out int process) || process <= 1)
			{
				continue;
			}

			try
			{
				string line = File.ReadAllText(Path.Combine(path, "stat"));

				// After the name, which may hold anything: state, parent, group, session.
				string[] fields = line[(line.LastIndexOf(')') + 2)..].Split(' ', 5);
				int group = int.Parse(fields[2], CultureInfo.InvariantCulture);
				int session = int.Parse(fields[3], CultureInfo.InvariantCulture);

				if (fields[0] is not ("Z" or "X")
					&& (every ? session == _started.Process : group == _started.Process || (session == _started.Process && group == foreground)))
				{
					members.Add(process);
				}
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				// It ended while we looked, or belongs to an account we may not see.
			}
		}

		return members;
	}
}
