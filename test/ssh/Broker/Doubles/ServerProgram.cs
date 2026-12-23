// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Handlers;

namespace GoldBull.Ssh.Broker.Doubles;

/// <summary>
/// A command of the server: <c>echo text</c> writes the text, <c>line</c> writes back one line of its input,
/// <c>wait</c> runs until it is disposed, <c>flood</c> writes 64 MiB, <c>sink</c> reads its input to the end,
/// <c>bytes count</c> writes that many bytes, <c>error text</c> writes the text to standard error, <c>signal</c> ends
/// by the signal TERM, <c>mixed</c> writes 200 KiB to standard error and then 400 KiB, and <c>open</c> tries to open a channel to the client. All but <c>wait</c> and <c>signal</c> end
/// with status 0.
/// </summary>
internal sealed class ServerProgram : ISshSessionProgram
{
	private readonly TaskCompletionSource _disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly ISshServerSession _session;

	public ServerProgram(ISshServerSession session, string command)
	{
		_session = session;
		Command = command;
		Completion = RunAsync();
	}

	public string Command { get; }

	public Task<SshSessionExit> Completion { get; }

	public Task Disposed => _disposed.Task;

	/// <summary>Gets the session identifier of the connection the command runs on.</summary>
	public ReadOnlyMemory<byte> SessionId => _session.Channel.Connection.SessionId;

	/// <summary>Gets what the command read from its input.</summary>
	public ConcurrentQueue<string> Read { get; } = new();

	public ValueTask ResizeAsync(SshTerminalSize size, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

	public ValueTask SignalAsync(string signalName, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

	public ValueTask<bool> BreakAsync(TimeSpan length, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

	public ValueTask DisposeAsync()
	{
		_disposed.TrySetResult();

		return ValueTask.CompletedTask;
	}

	private async Task<SshSessionExit> RunAsync()
	{
		await Task.Yield();
		Stream stream = _session.Channel.Stream;

		if (Command.StartsWith("echo ", StringComparison.Ordinal))
		{
			await stream.WriteAsync(Encoding.UTF8.GetBytes(Command["echo ".Length..] + "\n")).ConfigureAwait(false);
		}
		else if (Command == "line")
		{
			using StreamReader reader = new(stream, leaveOpen: true);
			string line = await reader.ReadLineAsync().ConfigureAwait(false) ?? string.Empty;
			Read.Enqueue(line);
			await stream.WriteAsync(Encoding.UTF8.GetBytes("got:" + line + "\n")).ConfigureAwait(false);
		}
		else if (Command == "flood")
		{
			byte[] block = new byte[64 * 1024];

			for (int index = 0; index < 1024; index++)
			{
				await stream.WriteAsync(block).ConfigureAwait(false);
			}
		}
		else if (Command == "sink")
		{
			await stream.CopyToAsync(Stream.Null).ConfigureAwait(false);
			await stream.WriteAsync("done\n"u8.ToArray()).ConfigureAwait(false);
		}
		else if (Command.StartsWith("bytes ", StringComparison.Ordinal))
		{
			int left = int.Parse(Command["bytes ".Length..], System.Globalization.CultureInfo.InvariantCulture);
			byte[] block = new byte[64 * 1024];
			block.AsSpan().Fill((byte)'b');

			while (left > 0)
			{
				await stream.WriteAsync(block.AsMemory(0, Math.Min(left, block.Length))).ConfigureAwait(false);
				left -= block.Length;
			}
		}
		else if (Command.StartsWith("error ", StringComparison.Ordinal))
		{
			Stream errors = _session.Channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR);
			await errors.WriteAsync(Encoding.UTF8.GetBytes(Command["error ".Length..])).ConfigureAwait(false);
		}
		else if (Command == "mixed")
		{
			await _session.Channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR).WriteAsync(new byte[200 * 1024]).ConfigureAwait(false);
			await stream.WriteAsync(new byte[400 * 1024]).ConfigureAwait(false);
		}
		else if (Command == "signal")
		{
			return new SshSessionExit { SignalName = "TERM" };
		}
		else if (Command == "open")
		{
			string outcome = "opened\n";

			try
			{
				await using ISshChannel channel = await _session.Channel.Connection.OpenChannelAsync("forwarded-tcpip").ConfigureAwait(false);
			}
			catch (SshChannelOpenException)
			{
				outcome = "refused\n";
			}

			await stream.WriteAsync(Encoding.UTF8.GetBytes(outcome)).ConfigureAwait(false);
		}
		else
		{
			await _disposed.Task.ConfigureAwait(false);
		}

		return new SshSessionExit { ExitStatus = 0 };
	}
}
