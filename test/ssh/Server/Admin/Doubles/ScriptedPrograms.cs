// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

using GoldBull.Ssh.Server.Handlers;

namespace GoldBull.Ssh.Server.Admin.Doubles;

/// <summary>Starts shells and commands the test writes to, reads from and ends.</summary>
internal sealed class ScriptedPrograms : ISshShellHandler, ISshCommandHandler
{
	private readonly Channel<ScriptedProgram> _started = System.Threading.Channels.Channel.CreateUnbounded<ScriptedProgram>();

	public ValueTask<ScriptedProgram> NextAsync(CancellationToken cancellationToken) => _started.Reader.ReadAsync(cancellationToken);

	public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, CancellationToken cancellationToken = default) => Start(session);

	public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, string command, CancellationToken cancellationToken = default) => Start(session);

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes the program it is given.")]
	private ValueTask<ISshSessionProgram> Start(ISshServerSession session)
	{
		ScriptedProgram program = new(session);
		_started.Writer.TryWrite(program);

		return ValueTask.FromResult<ISshSessionProgram>(program);
	}
}

/// <summary>One program of a session.</summary>
internal sealed class ScriptedProgram(ISshServerSession session) : ISshSessionProgram
{
	private readonly TaskCompletionSource<SshSessionExit> _exit = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly TaskCompletionSource _disposed = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private readonly ISshServerSession _session = session;

	public Task<SshSessionExit> Completion => _exit.Task;

	public Task Disposed => _disposed.Task;

	/// <summary>Gets what carries the program's input and output.</summary>
	public Stream Stream => _session.Channel.Stream;

	public async Task WriteAsync(string text, CancellationToken cancellationToken)
	{
		await Stream.WriteAsync(Encoding.UTF8.GetBytes(text), cancellationToken);
		await Stream.FlushAsync(cancellationToken);
	}

	public void End() => _exit.TrySetResult(new SshSessionExit { ExitStatus = 0 });

	public ValueTask ResizeAsync(SshTerminalSize size, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

	public ValueTask SignalAsync(string signalName, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

	public ValueTask<bool> BreakAsync(TimeSpan length, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

	public ValueTask DisposeAsync()
	{
		_exit.TrySetCanceled();
		_disposed.TrySetResult();

		return ValueTask.CompletedTask;
	}
}
