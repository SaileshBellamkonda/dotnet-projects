// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation.Dispatch;

// Sessions: the policies are asked about the channel here, as the network process's word for it counts for nothing, and
// each request and the end of the program go through the authority as in one process.
// Specification: RFC 4254 sections 5.3, 6.5 and 6.10.
internal sealed partial class SshMonitorDispatcher
{
	private async ValueTask OpenSessionAsync(SshMonitorOpenSession request, CancellationToken cancellationToken)
	{
		if (_host is not { } host)
		{
			await RefuseAsync(request.Correlation, SshMonitorRefusal.Unsupported, cancellationToken).ConfigureAwait(false);

			return;
		}

		_ = await AnswerBesideAsync(request.Correlation, () => OpenSessionAsync(host, cancellationToken), cancellationToken).ConfigureAwait(false);
	}

	private async Task<(SshMonitorMessage Reply, Action? Sent)> OpenSessionAsync(SshServerConnection host, CancellationToken cancellationToken)
	{
		SshAuthorizationRequest asked = new()
		{
			Kind = SshAuthorizationKind.ChannelOpen,
			User = host.User,
			Connection = _connection,
			ChannelType = SshChannelTypes.SESSION,
			Data = ReadOnlyMemory<byte>.Empty,
		};

		if (host.Draining
			|| !await host.AllowsAsync(asked, cancellationToken).ConfigureAwait(false)
			|| !await host.Audit.RecordAsync(SshAuditEventTypes.CHANNEL, SshAuditOutcome.Success, target: SshChannelTypes.SESSION, cancellationToken: cancellationToken)
				.ConfigureAwait(false))
		{
			return (Refused(SshMonitorRefusal.Denied), null);
		}

		SshAuthorityProgramId program = _authority.OpenSession(io: null);

		if (AddStream(SshChannelTypes.SESSION, program) is not { } held)
		{
			_authority.CloseSession(program);

			return (Refused(SshMonitorRefusal.Denied), null);
		}

		host.ChannelOpened(SshChannelTypes.SESSION);
		Track(RunSessionAsync(host, held, program));

		return (new SshMonitorOpened { Id = held.Channel.Id }, null);
	}

	private async ValueTask<bool> AskSessionAsync(SshMonitorSessionRequest request, CancellationToken cancellationToken)
	{
		Held? held = FindStream(request.SessionId, out bool issued);

		if (held is null)
		{
			if (!issued)
			{
				return await GoneAsync(issued, request.Type).ConfigureAwait(false);
			}

			await RefuseAsync(request.Correlation, SshMonitorRefusal.Denied, cancellationToken).ConfigureAwait(false);

			return true;
		}

		if ((held.Program is null && held.Handlers is null) || held.Asking)
		{
			// A forwarded connection takes no request, and the requests of one session come one at a time.
			await _gate.ViolateAsync(SshMonitorViolation.OutOfState, request.Type).ConfigureAwait(false);

			return false;
		}

		Active(held);
		held.Asking = true;
		SshRequest asked = new(request.RequestName, request.Data, request.WantReply);

		if (!await AnswerBesideAsync(
			request.Correlation,
			() => held.Program is { } program ? AskSessionAsync(held, program, asked, cancellationToken) : AskHandlerAsync(held, asked, cancellationToken),
			cancellationToken)
			.ConfigureAwait(false))
		{
			held.Asking = false;
		}

		return true;
	}

	private async Task<(SshMonitorMessage Reply, Action? Sent)> AskSessionAsync(
		Held held,
		SshAuthorityProgramId program,
		SshRequest request,
		CancellationToken cancellationToken)
	{
		bool done = false;

		try
		{
			done = await _authority.RequestAsync(program, held.Channel, request, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			// Before the reply goes out, since the next request follows it at once.
			held.Asking = false;
		}

		bool starting = request.Name is SshSessionRequestNames.EXEC or SshSessionRequestNames.SHELL or SshSessionRequestNames.SUBSYSTEM;

		// A start that failed and no reply tells of closes the channel.
		Action? sent = starting && (done ? _authority.HasProgram(program) : !request.WantReply)
			? () => held.Decided.TrySetResult()
			: null;

		return (done ? new SshMonitorDone() : Refused(SshMonitorRefusal.Denied), sent);
	}

	// What SshServerSessionRun does in one process: waits for the program or the end of the channel and sees the program out.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A program's failure closes its channel only.")]
	private async Task RunSessionAsync(SshServerConnection host, Held held, SshAuthorityProgramId program)
	{
		SshMonitorChannel channel = held.Channel;
		_ = await Task.WhenAny(held.Decided.Task, channel.Closed).ConfigureAwait(false);

		try
		{
			if (!_authority.Seal(program))
			{
				if (held.Decided.Task.IsCompleted)
				{
					await channel.DisposeAsync().ConfigureAwait(false);
				}

				return;
			}

			try
			{
				if (await _authority.WaitForExitAsync(program, channel.Closed).ConfigureAwait(false) is { } ended)
				{
					await SendOfStreamAsync(Exit(channel.Id, ended)).ConfigureAwait(false);
					await channel.CompleteWritesAsync().ConfigureAwait(false);
				}
			}
			catch (Exception exception) when (exception is not OutOfMemoryException)
			{
				if (!channel.Closed.IsCompleted && !_endingToken.IsCancellationRequested)
				{
					SshServerLog.ProgramFailed(host.Settings.Logger, SshServerTelemetry.ErrorType(exception));
				}
			}

			await channel.DisposeAsync().ConfigureAwait(false);
		}
		finally
		{
			await _authority.EndAsync(program).ConfigureAwait(false);

			// The authority is asked about the session until its channel has closed.
			await channel.Closed.ConfigureAwait(false);
			_authority.CloseSession(program);
			host.ChannelClosed(SshChannelTypes.SESSION);
		}
	}

	internal static SshMonitorSessionExit Exit(uint id, SshSessionExit ended) => new()
	{
		SessionId = id,
		HasExitStatus = ended.ExitStatus.HasValue,
		ExitStatus = ended.ExitStatus ?? 0,
		SignalName = Cut(ended.SignalName ?? "", SshMonitorMaximum.NAME / 4),
		CoreDumped = ended.CoreDumped,
		ErrorMessage = Cut(ended.ErrorMessage, SshMonitorMaximum.TEXT / 4),
	};

	// A quarter of the bytes a field holds is what fits whatever the characters are.
	private static string Cut(string text, int length) => text.Length > length ? text[..length] : text;
}
