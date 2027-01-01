// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

using LibraryChannel = GoldBull.Ssh.Channels.ISshChannel;

namespace GoldBull.NetTiller.TestKit.Fixtures;

internal sealed partial class ScriptedSshServer
{
	// A channel that the handler of a request ends is closed a moment after it returned, so that the answer to the request is sent first.
	private static readonly TimeSpan _replyMargin = TimeSpan.FromMilliseconds(50);

	private static void CloseAfterTheReply(LibraryChannel channel) =>
		_ = Task.Delay(_replyMargin).ContinueWith(_ => TryCloseAsync(channel, 1, CancellationToken.None), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);

	// The end of a program: the end of the output, the exit status and the close.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Closing a channel that the client (or the server) already closed carries no information; the close is best effort.")]
	private static async Task TryCloseAsync(LibraryChannel channel, uint exitStatus, CancellationToken cancellationToken = default)
	{
		try
		{
			await channel.CompleteWritesAsync(cancellationToken).ConfigureAwait(false);
			_ = await channel.SendRequestAsync(SshSessionRequests.Exit(new SshSessionExit { ExitStatus = exitStatus }), cancellationToken).ConfigureAwait(false);
			await channel.DisposeAsync().ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			// The channel is already closed, or the client already went away.
			_ = ex;
		}
	}

	/// <summary>One session channel: its requests and what reads it.</summary>
	internal sealed class Session
	{
		private readonly ScriptedSshServer _server;

		internal Session(ScriptedSshServer server, Connection connection, long order)
		{
			_server = server;
			Connection = connection;
			Order = order;
			Handlers =
			[
				new Request(SshSessionRequestNames.PSEUDO_TERMINAL, OnTerminalAsync),
				new Request(SshSessionRequestNames.SHELL, (channel, _) => OnProgramAsync(channel, "shell", null, server._stopping)),
				new Request(SshSessionRequestNames.EXEC, (channel, request) => OnProgramAsync(channel, "exec", SshSessionRequests.ParseCommand(request), server._stopping)),
				new Request(SshSessionRequestNames.SUBSYSTEM, (channel, request) => OnProgramAsync(channel, "subsystem", SshSessionRequests.ParseSubsystem(request), server._stopping)),
			];
		}

		internal Connection Connection { get; }

		internal long Order { get; }

		internal IReadOnlyList<ISshChannelRequestHandler> Handlers { get; }

		/// <summary>Gets the task that reads the channel; a finished task for a channel that nothing reads.</summary>
		/// <value>The task, which never fails.</value>
		internal Task Reading { get; private set; } = Task.CompletedTask;

		private ValueTask<bool> OnTerminalAsync(LibraryChannel channel, SshRequest request)
		{
			SshTerminalRequest terminal = SshSessionRequests.ParsePseudoTerminal(request);
			string text = string.Create(CultureInfo.InvariantCulture, $"{terminal.Type} {terminal.Size.Columns}x{terminal.Size.Rows}");
			_server._ptyRequests.Enqueue(text);
			_server._received?.Request(this, "pty " + text);
			return ValueTask.FromResult(true);
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A failure of the server is recorded on it (tests can assert there is none); the library would answer the request with a failure and say nothing.")]
		private async ValueTask<bool> OnProgramAsync(LibraryChannel channel, string kind, string? command, CancellationToken cancellationToken = default)
		{
			try
			{
				return await OnProgramCoreAsync(channel, kind, command, cancellationToken).ConfigureAwait(false);
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				_server._errors.Enqueue("Request failed: " + SocketFailureText(ex));
				return false;
			}
		}

		private async ValueTask<bool> OnProgramCoreAsync(LibraryChannel channel, string kind, string? command, CancellationToken cancellationToken = default)
		{
			bool shell = string.Equals(kind, "shell", StringComparison.Ordinal);
			ShellChannel received = new();

			// Passive: every request is recorded, a refused one (SCP) included, and so are the bytes of the channel.
			_server._received?.Request(this, command is null ? kind : kind + " " + command);

			// A device that accepts a number of channels per connection refuses the request of a further one, whatever it asks for.
			if (_server._options.MaxChannelsPerConnection is { } limit && !Connection.Channels.TryOpen(channel, limit))
			{
				_server._refusedChannels.Enqueue($"{kind} on connection {Connection.Position}");

				// The transport does not judge the answer to an exec request, so the device ends the channel as well, the way a
				// device that cannot serve a request does; the client then sees a channel that ended before anything was said.
				CloseAfterTheReply(channel);
				return false;
			}

			// Only an interactive shell is served: SCP (an exec request) is refused, unless a fault plays an SCP server that fails.
			if (!shell)
			{
				if (_server._received is not null)
				{
					StartReading(channel, received, null);
				}

				return await OnCommandAsync(channel, cancellationToken).ConfigureAwait(false);
			}

			Shell pump = _server.CreateShell(channel, Connection);
			_server.ShellOpened?.Invoke(received);
			_server._pumps.Enqueue(pump.Start());
			StartReading(channel, received, pump);
			return true;
		}

		private async ValueTask<bool> OnCommandAsync(LibraryChannel channel, CancellationToken cancellationToken = default)
		{
			if (Connection.Fault is { Stage: ScriptedFaultStage.ScpErrorLine } fault)
			{
				_server._faults.Enqueue($"{fault.Stage} on connection {Connection.Position}");

				// The protocol: a status byte (1 is a warning, 2 is fatal) and a line of text. The client reads it as the answer to whichever step it is in.
				await channel.Stream.WriteAsync(Encoding.UTF8.GetBytes("\u0002" + fault.Text + "\n"), cancellationToken).ConfigureAwait(false);
				CloseAfterTheReply(channel);
				return true;
			}

			if (Connection.Fault is { Stage: ScriptedFaultStage.ScpDisconnect } drop)
			{
				_server.Disconnect(channel.Connection, drop, Connection.Position);
			}

			return false;
		}

		private void StartReading(LibraryChannel channel, ShellChannel received, Shell? shell)
		{
			Reading = Task.Run(() => ReadAsync(channel, received, shell, CancellationToken.None));
			_server._readers.Enqueue(Reading);
		}

		// Reads until the end of the input or of the connection; what had arrived when the connection ended is still read.
		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The reader is a background task: whatever fails is recorded on the server.")]
		private async Task ReadAsync(LibraryChannel channel, ShellChannel received, Shell? shell, CancellationToken cancellationToken = default)
		{
			byte[] buffer = new byte[32 * 1024];
			try
			{
				int read;
				while ((read = await channel.Stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
				{
					ReadOnlyMemory<byte> data = buffer.AsMemory(0, read);
					_server._received?.Data(this, data.Span);
					received.Raise(data);
					shell?.OnData(data);
				}
			}
			catch (Exception ex) when (ex is SshException or ObjectDisposedException or IOException)
			{
				// The connection ended, or the server closed the channel.
				_ = ex;
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				_server._errors.Enqueue("Shell reader failed: " + SocketFailureText(ex));
			}
			finally
			{
				shell?.EndOfInput();
			}
		}

		private sealed class Request(string name, Func<LibraryChannel, SshRequest, ValueTask<bool>> handle) : ISshChannelRequestHandler
		{
			public string ChannelType => SshChannelTypes.SESSION;

			public string RequestName => name;

			public ValueTask<bool> HandleAsync(LibraryChannel channel, SshRequest request, CancellationToken cancellationToken = default) => handle(channel, request);
		}
	}

	/// <summary>What the client sends on one interactive shell (see <see cref="ShellOpened"/>).</summary>
	internal sealed class ShellChannel
	{
		/// <summary>Occurs on the reader of the shell for each block of bytes the client sent; the block is only valid during the call.</summary>
		public event Action<ReadOnlyMemory<byte>>? DataReceived;

		internal void Raise(ReadOnlyMemory<byte> data) => DataReceived?.Invoke(data);
	}
}
