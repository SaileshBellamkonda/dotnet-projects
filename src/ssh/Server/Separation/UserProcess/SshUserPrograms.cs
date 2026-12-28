// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Threading.Channels;

using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Handlers;

namespace GoldBull.Ssh.Server.Separation.UserProcess;

/// <summary>
/// The shell and command handler of a server with operating system accounts: it has the process of the logged-in account
/// run them, and moves their bytes.
/// </summary>
/// <remarks>
/// <para>
/// It takes the place of the registered handlers, which are never run in this process for such a server: when no process
/// of the account can be had, or it is gone, a program does not start. There is one for a connection, and one process for
/// all its programs, started with the first one. What the process sends is taken as hostile; a message that is not as
/// written ends the process and the connection.
/// </para>
/// <para>Specification: RFC 4254 sections 6.5, 6.7, 6.9 and 6.10.</para>
/// </remarks>
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "A semaphore holds no handle unless its wait handle is asked for; the channel is the login's.")]
internal sealed partial class SshUserPrograms(
	ISshAccountLogin login,
	SshAuthenticatedUser user,
	string? serverName,
	Action lost,
	Action<string>? report = null) : ISshShellHandler, ISshCommandHandler, IAsyncDisposable
{
	// How long the process has to say that a program is gone, longer than ending its processes takes.
	private static readonly TimeSpan CloseTime = TimeSpan.FromSeconds(15);

	// How long the process of the account has to start, and to say that it started a program.
	private static readonly TimeSpan StartTime = TimeSpan.FromSeconds(30);

	private readonly SemaphoreSlim _starting = new(1, 1);
	private readonly ConcurrentDictionary<uint, Program> _programs = new();
	private SshUserLink? _link;
	private uint _issued;
	private volatile bool _over;

	public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, CancellationToken cancellationToken = default) =>
		RunAsync(session, command: null, cancellationToken);

	public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, string command, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(command);

		return RunAsync(session, command, cancellationToken);
	}

	public ValueTask DisposeAsync()
	{
		// The process itself ends with the login, which owns the channel.
		_over = true;

		return ValueTask.CompletedTask;
	}

	private async ValueTask<ISshSessionProgram> RunAsync(ISshServerSession session, string? command, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(session);
		SshUserLink link = await ConnectAsync(cancellationToken).ConfigureAwait(false);
		uint id = Interlocked.Increment(ref _issued);
		Program program = new(this, link, id);
		_programs[id] = program;
		bool started = false;

		try
		{
			if (_over)
			{
				throw Gone();
			}

			await link.SendAsync(SshUserFrame.Start, id, writer =>
			{
				writer.Write(command is not null);
				writer.Write(command ?? "");
				writer.Write(session.Terminal is not null);

				if (session.Terminal is { } terminal)
				{
					writer.Write(terminal.Type);
					Write(writer, terminal.Size);
					writer.Write(terminal.Modes.Count);

					foreach ((byte opcode, uint value) in terminal.Modes)
					{
						writer.Write(opcode);
						writer.Write(value);
					}
				}

				SshUserLink.Write(writer, [.. session.Environment]);
			}).ConfigureAwait(false);

			(bool ran, bool echoReported) = await StartedAsync(link, program, cancellationToken).ConfigureAwait(false);

			if (!ran)
			{
				throw new IOException("The process of the account did not start the program.");
			}

			// Before the first input is read, so that a password typed with echo off is never recorded.
			if (echoReported)
			{
				session.ReportEcho(() => program.Echoes);
			}

			program.Run(session.Channel);
			started = true;

			return program;
		}
		finally
		{
			if (!started)
			{
				await program.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	// A process that does not answer, such as one that was stopped, is given up with its connection.
	private static async Task<(bool Ran, bool EchoReported)> StartedAsync(SshUserLink link, Program program, CancellationToken cancellationToken)
	{
		try
		{
			return await program.Started.Task.WaitAsync(StartTime, cancellationToken).ConfigureAwait(false);
		}
		catch (TimeoutException exception)
		{
			await link.BreakAsync().ConfigureAwait(false);

			throw new IOException("The process of the account does not answer.", exception);
		}
	}

	private static void Write(BinaryWriter writer, SshTerminalSize size)
	{
		writer.Write(size.Columns);
		writer.Write(size.Rows);
		writer.Write(size.PixelWidth);
		writer.Write(size.PixelHeight);
	}

	[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "The link lives as long as what reads it; disposing of it leaves it usable to close.")]
	private async ValueTask<SshUserLink> ConnectAsync(CancellationToken cancellationToken)
	{
		await _starting.WaitAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			if (_over)
			{
				throw Gone();
			}

			if (_link is { } running)
			{
				return running;
			}

			SshAccount account = user.Account ?? throw new IOException("The login has no account.");

			try
			{
				// Not cancelled with the channel that asked: the process serves every session of the connection.
				using CancellationTokenSource bound = new(StartTime);
				SshAccountProcess process = await login.StartProcessAsync(user, bound.Token).ConfigureAwait(false);
#pragma warning disable CA2000 // The link holds nothing but a semaphore; the channel is the login's.
				SshUserLink link = new(process.Channel);
#pragma warning restore CA2000
				await link.SendAsync(SshUserFrame.Hello, 0, writer =>
				{
					writer.Write(serverName ?? "");
					writer.Write(account.Name);
					writer.Write(account.Id);
					writer.Write(account.HomeDirectory);
					writer.Write(account.Shell);
					writer.Write(account.Groups.Count);

					foreach ((string groupId, string groupName) in account.Groups)
					{
						writer.Write(groupId);
						writer.Write(groupName);
					}

					writer.Write(user.UserName);
					writer.Write(user.Methods.Count);

					foreach (string method in user.Methods)
					{
						writer.Write(method);
					}

					SshUserLink.Write(writer, [.. process.Environment]);
				}).ConfigureAwait(false);
				_link = link;
				_ = ReceiveAsync(link);

				return link;
			}
			catch (Exception exception) when (exception is IOException or NotSupportedException or ObjectDisposedException
				or OperationCanceledException)
			{
				// A login starts its process once; there is no second try and nothing else that may run the program.
				_over = true;

				throw new IOException("The process of the account cannot be started.", exception);
			}
		}
		finally
		{
			_ = _starting.Release();
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever the process sends or does ends the connection.")]
	private async Task ReceiveAsync(SshUserLink link)
	{
		try
		{
			while (await link.ReadAsync(CancellationToken.None).ConfigureAwait(false) is { } frame)
			{
				(SshUserFrame kind, uint id, byte[] fields) = frame;

				if (kind == SshUserFrame.FilesResult)
				{
					TakeFiles(id, fields);

					continue;
				}

				if (kind == SshUserFrame.Refused && id == 0)
				{
					Report(SshUserLink.Parse(fields, static reader => reader.ReadString()));

					continue;
				}

				if (TakeSocket(kind, id, fields))
				{
					continue;
				}

				if (id == 0 || id > Volatile.Read(ref _issued))
				{
					throw SshUserLink.Malformed();
				}

				// What is on its way for a program that was given up is dropped.
				if (_programs.TryGetValue(id, out Program? program))
				{
					program.Receive(kind, fields);
				}
			}
		}
		catch (Exception)
		{
			// Whatever it was: ended below.
			link.Dispose();
		}

		bool closed = _over;
		_over = true;

		foreach (Program program in _programs.Values)
		{
			program.Fail();
		}

		FailFiles();
		FailSockets();

		// A process of the account that is gone ends the connection; it is not started again.
		if (!closed)
		{
			lost();
		}
	}

	// Of what the process says, which is not trusted, printable US-ASCII and not much of it.
	private void Report(string reason)
	{
		if (reason.Length > 0)
		{
			report?.Invoke(string.Create(Math.Min(reason.Length, 256), reason, static (text, said) =>
			{
				for (int i = 0; i < text.Length; i++)
				{
					text[i] = said[i] is >= ' ' and <= '~' ? said[i] : '?';
				}
			}));
		}
	}

	private static IOException Gone() => new("The process of the account is gone.");

	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "A semaphore holds no handle unless its wait handle is asked for.")]
	[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "Disposed of with the program.")]
	private sealed class Program(SshUserPrograms owner, SshUserLink link, uint id) : ISshSessionProgram
	{
		// Bounded by the window: more on its way than that is a violation.
		private readonly Channel<(bool Errors, byte[] Data)> _output =
			System.Threading.Channels.Channel.CreateUnbounded<(bool Errors, byte[] Data)>();
		private readonly SemaphoreSlim _input = new(SshUserLink.WINDOW, SshUserLink.WINDOW);
		private readonly CancellationTokenSource _stop = new();
		private readonly CancellationTokenSource _inputStop = new();
		private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private SshSessionExit? _exit;
		private TaskCompletionSource<bool>? _breaking;
		private int _queued;
		private volatile bool _echoes = true;
		private bool _disposed;

		public TaskCompletionSource<(bool Ran, bool EchoReported)> Started { get; } =
			new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task<SshSessionExit> Completion { get; private set; } = null!;

		public bool Echoes => _echoes;

		public void Run(ISshChannel channel) => Completion = MoveAsync(channel);

		public void Receive(SshUserFrame kind, byte[] fields)
		{
			switch (kind)
			{
				case SshUserFrame.Started:
					(bool ran, bool reported, bool echoes, string reason) = SshUserLink.Parse(fields, static reader =>
						(reader.ReadBoolean(), reader.ReadBoolean(), reader.ReadBoolean(), reader.ReadString()));
					_echoes = echoes;
					owner.Report(reason);
					_ = Started.TrySetResult((ran, reported));

					break;
				case SshUserFrame.Output or SshUserFrame.Errors:
					if (fields.Length is 0 or > SshUserLink.BLOCK || Interlocked.Increment(ref _queued) > SshUserLink.WINDOW)
					{
						throw SshUserLink.Malformed();
					}

					_ = _output.Writer.TryWrite((kind == SshUserFrame.Errors, fields));

					break;
				case SshUserFrame.Credit:
					try
					{
						_ = _input.Release();
					}
					catch (SemaphoreFullException)
					{
						throw SshUserLink.Malformed();
					}

					break;
				case SshUserFrame.Echo:
					_echoes = SshUserLink.Parse(fields, static reader => reader.ReadBoolean());

					break;
				case SshUserFrame.Broke:
					_ = Interlocked.Exchange(ref _breaking, null)?.TrySetResult(
						SshUserLink.Parse(fields, static reader => reader.ReadBoolean()));

					break;
				case SshUserFrame.Exited:
					_exit = SshUserLink.Parse(fields, ReadExit);
					_ = _output.Writer.TryComplete();

					break;
				case SshUserFrame.Failed:
					_ = _output.Writer.TryComplete(new IOException("The program's end is not known."));

					break;
				case SshUserFrame.Closed:
					_ = _closed.TrySetResult();

					break;
				default:
					throw SshUserLink.Malformed();
			}
		}

		public void Fail()
		{
			_ = Started.TrySetResult((false, false));
			_ = _output.Writer.TryComplete(Gone());
			_ = _closed.TrySetResult();
			_ = Interlocked.Exchange(ref _breaking, null)?.TrySetResult(false);
		}

		public ValueTask ResizeAsync(SshTerminalSize size, CancellationToken cancellationToken = default) =>
			SendAsync(SshUserFrame.Resize, writer => Write(writer, size));

		public ValueTask SignalAsync(string signalName, CancellationToken cancellationToken = default) =>
			SendAsync(SshUserFrame.Signal, writer => writer.Write(signalName));

		public async ValueTask<bool> BreakAsync(TimeSpan length, CancellationToken cancellationToken = default)
		{
			TaskCompletionSource<bool> breaking = new(TaskCreationOptions.RunContinuationsAsynchronously);
			Volatile.Write(ref _breaking, breaking);
			await SendAsync(SshUserFrame.Break, writer => writer.Write(length.Ticks)).ConfigureAwait(false);

			try
			{
				return await breaking.Task.WaitAsync(CloseTime, cancellationToken).ConfigureAwait(false);
			}
			catch (TimeoutException)
			{
				return false;
			}
		}

		public async ValueTask DisposeAsync()
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;
			await SendAsync(SshUserFrame.Close, fields: null).ConfigureAwait(false);
			await _inputStop.CancelAsync().ConfigureAwait(false);
			await _stop.CancelAsync().ConfigureAwait(false);

			// Bounded: a process of the account may say nothing.
			_ = await Task.WhenAny(_closed.Task, Task.Delay(CloseTime)).ConfigureAwait(false);

			if (Completion is not null)
			{
				await ((Task)Completion).WaitAsync(CloseTime).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			}

			_ = owner._programs.TryRemove(id, out _);
			_stop.Dispose();
			_inputStop.Dispose();
		}

		private static SshSessionExit ReadExit(BinaryReader reader)
		{
			uint? status = reader.ReadBoolean() ? reader.ReadUInt32() : null;
			string signal = reader.ReadString();
			bool core = reader.ReadBoolean();
			string message = reader.ReadString();

			// Only what the protocol knows reaches the client.
			return (signal.Length == 0 || IsSignal(signal)) && message.Length <= 1024
				? new SshSessionExit { ExitStatus = status, SignalName = signal.Length == 0 ? null : signal, CoreDumped = core, ErrorMessage = message }
				: throw SshUserLink.Malformed();
		}

		private static bool IsSignal(string name) => name is
			SshSignalNames.ABORT or SshSignalNames.ALARM or SshSignalNames.FLOATING_POINT or SshSignalNames.HANG_UP
			or SshSignalNames.ILLEGAL_INSTRUCTION or SshSignalNames.INTERRUPT or SshSignalNames.KILL or SshSignalNames.PIPE
			or SshSignalNames.QUIT or SshSignalNames.SEGMENTATION_VIOLATION or SshSignalNames.TERMINATE or SshSignalNames.USER_1
			or SshSignalNames.USER_2;

		private async ValueTask SendAsync(SshUserFrame kind, Action<BinaryWriter>? fields)
		{
			try
			{
				await link.SendAsync(kind, id, fields).ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is IOException or ObjectDisposedException)
			{
				// A process that is gone has nothing to be told.
				Fail();
			}
		}

		private async Task<SshSessionExit> MoveAsync(ISshChannel channel)
		{
			Task input = SendInputAsync(channel.Stream, _inputStop.Token);

			try
			{
				await foreach ((bool errors, byte[] data) in _output.Reader.ReadAllAsync(_stop.Token).ConfigureAwait(false))
				{
					Stream target = errors ? channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR) : channel.Stream;
					await target.WriteAsync(data, _stop.Token).ConfigureAwait(false);
					await target.FlushAsync(_stop.Token).ConfigureAwait(false);
					_ = Interlocked.Decrement(ref _queued);
					await SendAsync(SshUserFrame.Credit, fields: null).ConfigureAwait(false);
				}
			}
			finally
			{
				await _inputStop.CancelAsync().ConfigureAwait(false);
				await input.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			}

			return _exit ?? throw Gone();
		}

		private async Task SendInputAsync(Stream source, CancellationToken cancellationToken)
		{
			byte[] buffer = new byte[SshUserLink.BLOCK];

			while (true)
			{
				// The place first, so that nothing is taken from the client that cannot be passed on.
				await _input.WaitAsync(cancellationToken).ConfigureAwait(false);
				int read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);

				if (read == 0)
				{
					await SendAsync(SshUserFrame.InputEnd, fields: null).ConfigureAwait(false);

					return;
				}

				await link.SendDataAsync(SshUserFrame.Input, id, buffer.AsSpan(0, read)).ConfigureAwait(false);
			}
		}
	}
}
