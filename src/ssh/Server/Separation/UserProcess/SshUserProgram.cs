// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Threading.Channels;

using GoldBull.Ssh.Models;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Handlers;

namespace GoldBull.Ssh.Server.Separation.UserProcess;

/// <summary>One program in the process of an account: the session its handler is given and the frames it moves.</summary>
/// <remarks>
/// <para>
/// The handler reads and writes the channel as it does in one process. Only its stream and its extended data stream are
/// there: it has no connection of the client, which this process is not part of.
/// </para>
/// <para>Specification: RFC 4254 sections 6.2, 6.7, 6.9 and 6.10; RFC 4335 section 3.</para>
/// </remarks>
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "Neither holds a handle; what waits on them may outlive the program.")]
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "It is disposable as a channel, which a handler does not end.")]
internal sealed class SshUserProgram : ISshServerSession, ISshChannel
{
	/// <summary>The key under which an exception names the call of the system that failed.</summary>
	public const string CALL = "call";

	// How often a terminal is asked whether it echoes, besides before each of its output.
	private static readonly TimeSpan EchoLook = TimeSpan.FromMilliseconds(50);

	private readonly SshUserLink _link;
	private readonly uint _id;
	private readonly Channel<byte[]> _input = System.Threading.Channels.Channel.CreateUnbounded<byte[]>();
	private readonly SemaphoreSlim _output = new(SshUserLink.WINDOW, SshUserLink.WINDOW);
	private readonly CancellationTokenSource _ending = new();
	private readonly TaskCompletionSource _over = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly Lock _gate = new();
	private Func<bool>? _echoes;
	private bool _echoed = true;
	private int _queued;
	private ISshSessionProgram? _program;
	private Task _run = Task.CompletedTask;
	private Task? _ended;

	private SshUserProgram(
		SshUserLink link,
		uint id,
		SshAuthenticatedUser user,
		SshTerminalRequest? terminal,
		IReadOnlyDictionary<string, string> environment,
		string? command)
	{
		_link = link;
		_id = id;
		User = user;
		Terminal = terminal;
		Environment = environment;
		Command = command;
		Stream = new Duplex(this);
	}

	private string? Command { get; }

	public SshAuthenticatedUser User { get; }

	public SshTerminalRequest? Terminal { get; }

	public IReadOnlyDictionary<string, string> Environment { get; }

	public ISshChannel Channel => this;

	public Stream Stream { get; }

	public ISshConnection Connection => throw new NotSupportedException("The process of an account has no connection of the client.");

	public string ChannelType => SshChannelTypes.SESSION;

	public ReadOnlyMemory<byte> PeerData => ReadOnlyMemory<byte>.Empty;

	public Task Closed => _over.Task;

	public static SshUserProgram Read(
		SshUserLink link,
		uint id,
		SshAuthenticatedUser user,
		IReadOnlyDictionary<string, string> login,
		byte[] fields) =>
		SshUserLink.Parse(fields, reader =>
		{
			bool commanded = reader.ReadBoolean();
			string command = reader.ReadString();
			SshTerminalRequest? terminal = null;

			if (reader.ReadBoolean())
			{
				string type = reader.ReadString();
				SshTerminalSize size = ReadSize(reader);
				SshTerminalMode[] modes = new SshTerminalMode[SshUserLink.Count(reader)];

				for (int i = 0; i < modes.Length; i++)
				{
					byte opcode = reader.ReadByte();
					modes[i] = new SshTerminalMode(opcode, reader.ReadUInt32());
				}

				terminal = new SshTerminalRequest { Type = type, Size = size, Modes = modes };
			}

			Dictionary<string, string> variables =
				SshUserEnvironment.Compose(user.Account!, login, SshUserLink.ReadVariables(reader));

			return new SshUserProgram(link, id, user, terminal, variables, commanded ? command : null);
		});

	public void ReportEcho(Func<bool> echoes)
	{
		ArgumentNullException.ThrowIfNull(echoes);
		_echoes = echoes;
	}

	public Stream GetExtendedDataStream(uint dataType) =>
		dataType == SshExtendedDataTypes.STANDARD_ERROR
			? new Duplex(this, errors: true)
			: throw new NotSupportedException("Only the error output goes to the client.");

	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

	public ValueTask<bool> SendRequestAsync(SshRequest request, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(false);

	// The libraries end a program; a handler does not end its channel from here.
	ValueTask IAsyncDisposable.DisposeAsync() => ValueTask.CompletedTask;

	public void Start(ISshCommandHandler? commands, ISshShellHandler? shell, CancellationToken cancellationToken) =>
		_run = Task.Run(() => RunAsync(commands, shell, cancellationToken), CancellationToken.None);

	public void Receive(SshUserFrame kind, byte[] fields)
	{
		switch (kind)
		{
			case SshUserFrame.Input:
				if (fields.Length is 0 or > SshUserLink.BLOCK || Interlocked.Increment(ref _queued) > SshUserLink.WINDOW)
				{
					throw SshUserLink.Malformed();
				}

				_ = _input.Writer.TryWrite(fields);

				break;
			case SshUserFrame.InputEnd:
				_ = _input.Writer.TryComplete();

				break;
			case SshUserFrame.Credit:
				_ = _output.Release();

				break;
			case SshUserFrame.Resize:
				SshTerminalSize size = SshUserLink.Parse(fields, ReadSize);
				Ask(program => program.ResizeAsync(size).AsTask());

				break;
			case SshUserFrame.Signal:
				string signal = SshUserLink.Parse(fields, static reader => reader.ReadString());
				Ask(program => program.SignalAsync(signal).AsTask());

				break;
			case SshUserFrame.Break:
				TimeSpan length = new(SshUserLink.Parse(fields, static reader => reader.ReadInt64()));
				Ask(async program =>
				{
					bool broke = await program.BreakAsync(length).ConfigureAwait(false);
					await _link.SendAsync(SshUserFrame.Broke, _id, writer => writer.Write(broke)).ConfigureAwait(false);
				});

				break;
			case SshUserFrame.Close:
				_ = Task.Run(async () =>
				{
					await EndAsync().ConfigureAwait(false);
					await SendIfThereAsync(SshUserFrame.Closed, fields: null).ConfigureAwait(false);
				});

				break;
			default:
				throw SshUserLink.Malformed();
		}
	}

	/// <summary>Ends the program, once it has started or failed to.</summary>
	public Task EndAsync()
	{
		lock (_gate)
		{
			if (_ended is null)
			{
				// Its callbacks run elsewhere.
				_ = _ending.CancelAsync();
				ISshSessionProgram? program = _program;
				_ended = Task.Run(() => EndAsync(program));
			}

			return _ended;
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A handler that fails has its program ended.")]
	private async Task EndAsync(ISshSessionProgram? program)
	{

		_ = _over.TrySetResult();
		_ = _input.Writer.TryComplete();

		if (program is not null)
		{
			try
			{
				await program.DisposeAsync().ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				// Nothing more to do for it.
			}
		}

		await _run.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
	}

	private static SshTerminalSize ReadSize(BinaryReader reader)
	{
		uint columns = reader.ReadUInt32();
		uint rows = reader.ReadUInt32();
		uint width = reader.ReadUInt32();

		return new SshTerminalSize(columns, rows, width, reader.ReadUInt32());
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A handler is a plug-in; one that fails fails its program.")]
	private void Ask(Func<ISshSessionProgram, Task> ask)
	{
		ISshSessionProgram? program;

		lock (_gate)
		{
			program = _program;
		}

		if (program is null)
		{
			return;
		}

		_ = Task.Run(async () =>
		{
			try
			{
				await ask(program).ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				// Not delivered, as to a program that has ended.
			}
		});
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A handler is a plug-in; one that fails fails its program.")]
	private async Task RunAsync(ISshCommandHandler? commands, ISshShellHandler? shell, CancellationToken cancellationToken)
	{
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _ending.Token);
		ISshSessionProgram? program = null;
		string reason = "No handler for it is registered in the process of the account.";

		try
		{
			program = Command is { } command
				? commands is null ? null : await commands.StartAsync(this, command, stop.Token).ConfigureAwait(false)
				: shell is null ? null : await shell.StartAsync(this, stop.Token).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// Told below as a program that did not start. Not the message, which can hold anything: the type, the error and
			// the call of the system, where the thrower names it.
			program = null;
			reason = string.Create(
				CultureInfo.InvariantCulture,
				$"{exception.GetType().Name} 0x{exception.HResult:X8} {exception.Data[CALL] as string}");
		}

		bool kept;

		lock (_gate)
		{
			kept = !_ending.IsCancellationRequested;
			_program = kept ? program : null;
		}

		if (!kept && program is not null)
		{
			await program.DisposeAsync().ConfigureAwait(false);
		}

		if (!kept || program is null)
		{
			await SendStartedAsync(ran: false, reason).ConfigureAwait(false);

			return;
		}

		await SendStartedAsync(ran: true, reason: "").ConfigureAwait(false);
		Task echo = _echoes is null ? Task.CompletedTask : WatchEchoAsync(program.Completion);

		try
		{
			SshSessionExit exit = await program.Completion.WaitAsync(_ending.Token).ConfigureAwait(false);
			await SendIfThereAsync(SshUserFrame.Exited, writer =>
			{
				writer.Write(exit.ExitStatus.HasValue);

				if (exit.ExitStatus is uint status)
				{
					writer.Write(status);
				}

				writer.Write(exit.SignalName ?? "");
				writer.Write(exit.CoreDumped);
				writer.Write(exit.ErrorMessage.Length > 1024 ? exit.ErrorMessage[..1024] : exit.ErrorMessage);
			}).ConfigureAwait(false);
		}
		catch (Exception)
		{
			await SendIfThereAsync(SshUserFrame.Failed, fields: null).ConfigureAwait(false);
		}

		await echo.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
	}

	private Task SendStartedAsync(bool ran, string reason)
	{
		bool echoes = _echoes?.Invoke() ?? true;
		_echoed = echoes;

		return SendIfThereAsync(SshUserFrame.Started, writer =>
		{
			writer.Write(ran);
			writer.Write(_echoes is not null);
			writer.Write(echoes);
			writer.Write(reason);
		});
	}

	private async Task WatchEchoAsync(Task completion)
	{
		while (!completion.IsCompleted && !_ending.IsCancellationRequested)
		{
			await TellEchoAsync().ConfigureAwait(false);
			await Task.WhenAny(completion, Task.Delay(EchoLook, _ending.Token)).ConfigureAwait(false);
		}
	}

	// Sent before the output that follows the change, such as the prompt for a password.
	private Task TellEchoAsync()
	{
		if (_echoes is not { } echoes)
		{
			return Task.CompletedTask;
		}

		lock (_gate)
		{
			bool now = echoes();

			if (now == _echoed)
			{
				return Task.CompletedTask;
			}

			_echoed = now;

			// Queued for writing under the lock, so that two changes cannot arrive the other way round.
			return SendIfThereAsync(SshUserFrame.Echo, writer => writer.Write(now));
		}
	}

	private async Task SendIfThereAsync(SshUserFrame kind, Action<BinaryWriter>? fields)
	{
		try
		{
			await _link.SendAsync(kind, _id, fields).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is IOException or ObjectDisposedException)
		{
			// The server is gone; the channel's end ends every program.
		}
	}

	private async ValueTask WriteOutputAsync(bool errors, ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
	{
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _ending.Token);

		while (!data.IsEmpty)
		{
			await _output.WaitAsync(stop.Token).ConfigureAwait(false);
			ReadOnlyMemory<byte> block = data[..Math.Min(data.Length, SshUserLink.BLOCK)];
			await TellEchoAsync().ConfigureAwait(false);
			await _link.SendDataAsync(errors ? SshUserFrame.Errors : SshUserFrame.Output, _id, block.Span).ConfigureAwait(false);
			data = data[block.Length..];
		}
	}

	// The channel's stream, and for the error output one that is only written.
	private sealed class Duplex(SshUserProgram program, bool errors = false) : Stream
	{
		private byte[] _block = [];
		private int _at;

		public override bool CanRead => !errors;

		public override bool CanWrite => true;

		public override bool CanSeek => false;

		public override long Length => throw new NotSupportedException();

		public override long Position
		{
			get => throw new NotSupportedException();
			set => throw new NotSupportedException();
		}

		public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
		{
			if (errors)
			{
				throw new NotSupportedException();
			}

			while (_at == _block.Length)
			{
				if (!await program._input.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false))
				{
					return 0;
				}

				if (program._input.Reader.TryRead(out byte[]? next))
				{
					_block = next;
					_at = 0;
				}
			}

			int taken = Math.Min(buffer.Length, _block.Length - _at);
			_block.AsMemory(_at, taken).CopyTo(buffer);
			_at += taken;

			if (_at == _block.Length)
			{
				_ = Interlocked.Decrement(ref program._queued);
				await program.SendIfThereAsync(SshUserFrame.Credit, fields: null).ConfigureAwait(false);
			}

			return taken;
		}

		public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
			ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

		public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default) =>
			program.WriteOutputAsync(errors, buffer, cancellationToken);

		public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
			WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

		public override int Read(byte[] buffer, int offset, int count) =>
			ReadAsync(buffer.AsMemory(offset, count), CancellationToken.None).AsTask().GetAwaiter().GetResult();

		public override void Write(byte[] buffer, int offset, int count) =>
			WriteAsync(buffer.AsMemory(offset, count), CancellationToken.None).AsTask().GetAwaiter().GetResult();

		public override void Flush()
		{
		}

		public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

		public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

		public override void SetLength(long value) => throw new NotSupportedException();
	}
}
