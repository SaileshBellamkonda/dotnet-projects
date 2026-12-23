// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>One session channel: what its requests prepare, the program one of them starts and that program's end.</summary>
/// <remarks>Specification: RFC 4254 sections 5.3, 5.4, 6.5 and 6.10.</remarks>
internal sealed partial class SshServerSessionRun
{
	private readonly Lock _gate = new();

	// Set once the channel's fate is in the program's hands, or a start failed that no reply tells of.
	private readonly TaskCompletionSource _decided = new(TaskCreationOptions.RunContinuationsAsynchronously);
	// The connection the session is under; a hosted session moves to another one.
	private volatile SshServerConnection _server;

	// What the program reads and writes, where it is not the channel of the request.
	private readonly ISshChannel? _io;
	private ISshChannel? _observed;
	private SshRequest? _startedWith;
	private ISshSessionProgram? _program;
	private SshServerRecording? _recording;
	private bool _over;

	public SshServerSessionRun(SshServerConnection server, ISshChannel? io = null)
	{
		_server = server;
		_io = io;
		Handlers = CreateHandlers();
	}

	/// <summary>Gets whether a program has started.</summary>
	public bool HasProgram => Program() is not null;

	/// <summary>Gets the request that started the program.</summary>
	public SshRequest? StartedWith
	{
		get
		{
			lock (_gate)
			{
				return _startedWith;
			}
		}
	}

	/// <summary>Puts the session under another connection and gives the handlers of its channel there.</summary>
	public IReadOnlyList<ISshChannelRequestHandler> Move(SshServerConnection next)
	{
		ISshChannel? observed;

		lock (_gate)
		{
			_server = next;
			observed = _observed;
		}

		if (observed is not null)
		{
			next.Output.Adopt(observed);
		}

		return CreateRunningHandlers();
	}

	/// <summary>Gets the request handlers of the channel.</summary>
	public IReadOnlyList<ISshChannelRequestHandler> Handlers { get; }

	/// <summary>Waits for the program or the end of the channel, and sees the program to its end.</summary>
	public async Task RunAsync(ISshChannel channel, CancellationToken cancellationToken)
	{
		_ = await Task.WhenAny(_decided.Task, channel.Closed).ConfigureAwait(false);
		ISshSessionProgram? program;
		SshServerRecording? recording;

		lock (_gate)
		{
			_over = true;
			program = _program;
			recording = _recording;
		}

		if (program is null)
		{
			// The close says what the reply that was not wanted would have said.
			if (_decided.Task.IsCompleted)
			{
				await channel.DisposeAsync().ConfigureAwait(false);
			}

			return;
		}

		try
		{
			await ReportEndAsync(channel, program, recording, cancellationToken).ConfigureAwait(false);
			await channel.DisposeAsync().ConfigureAwait(false);
		}
		finally
		{
			await EndAsync(program).ConfigureAwait(false);

			// After the program, so that what it put out while it ended is in the recording.
			if (recording is not null)
			{
				await recording.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A program's failure closes its channel only.")]
	private async Task ReportEndAsync(ISshChannel channel, ISshSessionProgram program, SshServerRecording? recording, CancellationToken cancellationToken)
	{
		try
		{
			Task<SshSessionExit> completion = program.Completion;

			if (await Task.WhenAny(completion, channel.Closed).ConfigureAwait(false) != completion)
			{
				return;
			}

			SshSessionExit ended = await completion.ConfigureAwait(false);

			// The recording is complete before the client learns that the program ended.
			if (recording is not null)
			{
				await recording.CompleteAsync(ended).ConfigureAwait(false);
			}

			SshRequest exit = SshSessionRequests.Exit(ended);
			_ = await channel.SendRequestAsync(exit, cancellationToken).ConfigureAwait(false);
			await channel.CompleteWritesAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (channel.Closed.IsCompleted || cancellationToken.IsCancellationRequested
			|| exception is ObjectDisposedException or SshException)
		{
			// The channel went first; there is nobody left to tell.
		}
		catch (Exception exception)
		{
			SshServerLog.ProgramFailed(_server.Settings.Logger, SshServerTelemetry.ErrorType(exception));
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A program that fails to stop is logged and left.")]
	private async Task EndAsync(ISshSessionProgram program)
	{
		try
		{
			await program.DisposeAsync().ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			SshServerLog.ProgramFailed(_server.Settings.Logger, SshServerTelemetry.ErrorType(exception));
		}
	}

	private ISshSessionProgram? Program()
	{
		lock (_gate)
		{
			return _program;
		}
	}
}
