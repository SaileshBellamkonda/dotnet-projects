// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Server.Doubles;

/// <summary>
/// A program that records what reaches it. It runs until the test ends it, or does what
/// <paramref name="run"/> says.
/// </summary>
internal sealed class ProgramDouble(ISshServerSession session, string? command, Func<ProgramDouble, Task<SshSessionExit>>? run) : ISshSessionProgram
{
	private readonly TaskCompletionSource<SshSessionExit> _ended = new(TaskCreationOptions.RunContinuationsAsynchronously);
	private Task<SshSessionExit>? _completion;

	public ISshServerSession Session => session;

	/// <summary>Gets the command, or <see langword="null"/> for a shell.</summary>
	public string? Command => command;

	public Task<SshSessionExit> Completion => _completion ??= run is null ? _ended.Task : RunAsync(run);

	public ConcurrentQueue<SshTerminalSize> Resizes { get; } = new();

	public ConcurrentQueue<string> Signals { get; } = new();

	public ConcurrentQueue<TimeSpan> Breaks { get; } = new();

	/// <summary>Gets or sets what a break answers.</summary>
	public bool BreakDone { get; set; } = true;

	public void End(SshSessionExit exit) => _ended.TrySetResult(exit);

	public void Fail(Exception error) => _ended.TrySetException(error);

	public ValueTask ResizeAsync(SshTerminalSize size, CancellationToken cancellationToken = default)
	{
		Resizes.Enqueue(size);

		return ValueTask.CompletedTask;
	}

	public ValueTask SignalAsync(string signalName, CancellationToken cancellationToken = default)
	{
		Signals.Enqueue(signalName);

		return ValueTask.CompletedTask;
	}

	public ValueTask<bool> BreakAsync(TimeSpan length, CancellationToken cancellationToken = default)
	{
		Breaks.Enqueue(length);

		return ValueTask.FromResult(BreakDone);
	}

	public ValueTask DisposeAsync()
	{
		_ended.TrySetCanceled();

		return ValueTask.CompletedTask;
	}

	private async Task<SshSessionExit> RunAsync(Func<ProgramDouble, Task<SshSessionExit>> body)
	{
		await Task.Yield();

		return await body(this);
	}
}

/// <summary>The shell and command handler of a test.</summary>
internal sealed class SessionHandlers : ISshShellHandler, ISshCommandHandler
{
	/// <summary>Gets or sets what every program does; without it a program runs until the test ends it.</summary>
	public Func<ProgramDouble, Task<SshSessionExit>>? Run { get; set; }

	/// <summary>Gets or sets what happens before a program is handed out; a throw makes the start fail.</summary>
	public Func<string?, CancellationToken, Task>? Starting { get; set; }

	/// <summary>Gets the programs handed out, in order.</summary>
	public ConcurrentQueue<ProgramDouble> Started { get; } = new();

	public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, CancellationToken cancellationToken = default) =>
		BeginAsync(session, command: null, cancellationToken);

	public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, string command, CancellationToken cancellationToken = default) =>
		BeginAsync(session, command, cancellationToken);

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes the program it is given.")]
	private async ValueTask<ISshSessionProgram> BeginAsync(ISshServerSession session, string? command, CancellationToken cancellationToken)
	{
		if (Starting is not null)
		{
			await Starting(command, cancellationToken).ConfigureAwait(false);
		}

		ProgramDouble program = new(session, command, Run);
		Started.Enqueue(program);

		return program;
	}
}

/// <summary>A policy that allows what <paramref name="allows"/> accepts and says nothing about the rest.</summary>
internal sealed class SelectivePolicy(Func<SshAuthorizationRequest, bool> allows) : ISshAuthorizationPolicy
{
	public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(allows(request) ? SshAuthorizationDecision.Allow : SshAuthorizationDecision.Abstain);
}
