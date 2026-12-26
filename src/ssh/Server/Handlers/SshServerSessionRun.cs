// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Separation.Remote;

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>
/// One session channel on the protocol side: the session its authority has for it, the reply that starts a program and
/// what the client is told of the program's end.
/// </summary>
/// <remarks>Specification: RFC 4254 sections 5.3, 5.4, 6.5 and 6.10.</remarks>
internal sealed partial class SshServerSessionRun
{
	private readonly Lock _gate = new();

	// Set once the channel's fate is in the program's hands, or a start failed that no reply tells of.
	private readonly TaskCompletionSource _decided = new(TaskCreationOptions.RunContinuationsAsynchronously);

	// Where the session is: a hosted one moves to another connection, whose authority names it anew.
	private SshServerConnection _server;
	private SshAuthorityProgramId _session;

	// What the program reads and writes, where it is not the channel of the request.
	private readonly ISshChannel? _io;
	private bool? _ended;

	public SshServerSessionRun(SshServerConnection server, ISshChannel? io = null)
	{
		_server = server;
		_io = io;
		_session = server.Authority.OpenSession(io);
		Handlers = CreateHandlers();
	}

	/// <summary>Gets whether a program has started.</summary>
	public bool HasProgram
	{
		get
		{
			lock (_gate)
			{
				return _ended ?? _server.Authority.HasProgram(_session);
			}
		}
	}

	/// <summary>Gets the request handlers of the channel.</summary>
	public IReadOnlyList<ISshChannelRequestHandler> Handlers { get; }

	/// <summary>Judges whether a connection may take the session over.</summary>
	public ValueTask<SshSessionAttachDecision> AuthorizeAttachAsync(
		SshServerConnection attaching,
		ISshConnection connection,
		CancellationToken cancellationToken)
	{
		(SshServerConnection server, SshAuthorityProgramId session) = Current();

		return attaching.Authority.AuthorizeAttachAsync(server.Authority, session, connection, cancellationToken);
	}

	/// <summary>Puts the session under another connection and gives the handlers of its channel there.</summary>
	public IReadOnlyList<ISshChannelRequestHandler> Move(SshServerConnection next)
	{
		lock (_gate)
		{
			_session = next.Authority.Attach(_server.Authority, _session);
			_server = next;
		}

		return CreateRunningHandlers();
	}

	/// <summary>Waits for the program or the end of the channel, and sees the program to its end.</summary>
	public async Task RunAsync(ISshChannel channel, CancellationToken cancellationToken)
	{
		if (Current() is (var server, var session) && server.Authority is SshRemoteAuthority remote)
		{
			remote.Bind(channel, session);
		}

		_ = await Task.WhenAny(_decided.Task, channel.Closed).ConfigureAwait(false);
		bool started;

		// The session is asked for and acted on in one step, so that an attach cannot move it in between.
		lock (_gate)
		{
			started = _server.Authority.Seal(_session);
			_ended = started;
		}

		try
		{
			if (!started)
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
				await ReportEndAsync(channel, cancellationToken).ConfigureAwait(false);
				await channel.DisposeAsync().ConfigureAwait(false);
			}
			finally
			{
				ValueTask ending;

				lock (_gate)
				{
					ending = _server.Authority.EndAsync(_session);
				}

				await ending.ConfigureAwait(false);
			}
		}
		finally
		{
			// A hosted session is asked about until its channel has closed.
			_ = channel.Closed.ContinueWith(
				_ => Abandon(),
				CancellationToken.None,
				TaskContinuationOptions.ExecuteSynchronously,
				TaskScheduler.Default);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A program's failure closes its channel only.")]
	private async Task ReportEndAsync(ISshChannel channel, CancellationToken cancellationToken)
	{
		ValueTask<SshSessionExit?> exiting;

		lock (_gate)
		{
			exiting = _server.Authority.WaitForExitAsync(_session, channel.Closed);
		}

		try
		{
			if (await exiting.ConfigureAwait(false) is not { } ended)
			{
				return;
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
			SshServerLog.ProgramFailed(Current().Server.Settings.Logger, SshServerTelemetry.ErrorType(exception));
		}
	}

	/// <summary>Lets the authority forget the session, which has no channel any more or never got one.</summary>
	public void Abandon()
	{
		lock (_gate)
		{
			_server.Authority.CloseSession(_session);
		}
	}

	private (SshServerConnection Server, SshAuthorityProgramId Session) Current()
	{
		lock (_gate)
		{
			return (_server, _session);
		}
	}
}
