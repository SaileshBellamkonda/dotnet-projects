// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace GoldBull.Ssh.Server.Doubles;

/// <summary>
/// Runs the commands of a test. <see cref="WAIT"/> runs until it is disposed and reads nothing; any other command is
/// written back to the client and ends with status 0.
/// </summary>
internal sealed class TestCommands : ISshCommandHandler
{
	public const string WAIT = "wait";

	/// <summary>Gets the programs started, in order.</summary>
	public ConcurrentQueue<Program> Started { get; } = new();

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes the program it is given.")]
	public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, string command, CancellationToken cancellationToken = default)
	{
		Program program = new(session, command);
		Started.Enqueue(program);

		return ValueTask.FromResult<ISshSessionProgram>(program);
	}

	internal sealed class Program : ISshSessionProgram
	{
		private readonly TaskCompletionSource _disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private int _signals;

		public Program(ISshServerSession session, string command)
		{
			Session = session;
			Command = command;
			Completion = RunAsync();
		}

		public ISshServerSession Session { get; }

		public string Command { get; }

		public Task<SshSessionExit> Completion { get; }

		/// <summary>Gets a task that completes when the server has disposed the program.</summary>
		public Task Disposed => _disposed.Task;

		public int Signals => Volatile.Read(ref _signals);

		public ValueTask ResizeAsync(SshTerminalSize size, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask SignalAsync(string signalName, CancellationToken cancellationToken = default)
		{
			_ = Interlocked.Increment(ref _signals);

			return ValueTask.CompletedTask;
		}

		public ValueTask<bool> BreakAsync(TimeSpan length, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

		public ValueTask DisposeAsync()
		{
			_disposed.TrySetResult();

			return ValueTask.CompletedTask;
		}

		private async Task<SshSessionExit> RunAsync()
		{
			await Task.Yield();

			if (Command == WAIT)
			{
				await _disposed.Task;
			}
			else
			{
				await Session.Channel.Stream.WriteAsync(Encoding.UTF8.GetBytes(Command));
				await Session.Channel.CompleteWritesAsync();
			}

			return new SshSessionExit { ExitStatus = 0 };
		}
	}
}
