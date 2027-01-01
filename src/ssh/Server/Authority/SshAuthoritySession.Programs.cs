// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Server.Authority;

// The program of a session: one at most, recorded where a recorder is registered.
// Specification: RFC 4254 sections 6.5 and 6.7.
internal sealed partial class SshAuthoritySession
{
	private async ValueTask<bool> StartAsync(
		ISshChannel channel,
		string? command,
		Func<ISshServerSession, CancellationToken, ValueTask<ISshSessionProgram>> start,
		CancellationToken cancellationToken = default)
	{
		SshTerminalRequest? terminal;
		Dictionary<string, string> variables;

		lock (_gate)
		{
			// One program a session, whatever the protocol side asks.
			if (_starting || _program is not null)
			{
				return false;
			}

			_starting = true;
			terminal = _terminal;
			variables = new Dictionary<string, string>(_variables, StringComparer.Ordinal);
		}

		try
		{
			// Under the recording, so that an observer sees only what the recording took.
			ISshChannel observed = _host.Output.Attach(_io ?? channel);

			lock (_gate)
			{
				_observed = observed;
			}

			(bool allowed, SshServerRecording? recording) = await RecordedAsync(observed, command, terminal, cancellationToken).ConfigureAwait(false);

			if (!allowed)
			{
				return false;
			}

			bool kept = false;

			try
			{
				ServerSession session = new(_host.User, recording?.Channel ?? observed, terminal, variables, recording);
				kept = await RunProgramAsync(session, start, recording, cancellationToken).ConfigureAwait(false);
			}
			finally
			{
				if (!kept && recording is not null)
				{
					await recording.DisposeAsync().ConfigureAwait(false);
				}
			}

			return kept;
		}
		finally
		{
			lock (_gate)
			{
				_starting = false;
			}
		}
	}

	// A session that is to be recorded and cannot be is refused.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A recorder is a plug-in; one that fails asks for a refusal.")]
	private async ValueTask<(bool Allowed, SshServerRecording? Recording)> RecordedAsync(
		ISshChannel channel,
		string? command,
		SshTerminalRequest? terminal,
		CancellationToken cancellationToken = default)
	{
		if (_host.Settings.Recorder is not { } recorder)
		{
			return (true, null);
		}

		SshRecordingContext context = new()
		{
			ConnectionId = _host.Id,
			UserName = _host.UserName,
			RemoteEndPoint = _host.RemoteEndPoint,
			Command = command is null ? null : _host.Settings.Redaction.Redact(command),
			TerminalType = terminal?.Type,
			Columns = terminal?.Size.Columns ?? 0,
			Rows = terminal?.Size.Rows ?? 0,
		};

		try
		{
			ISshSessionRecording? recording = await recorder.StartAsync(context, cancellationToken).ConfigureAwait(false);

			return (true, recording is null ? null : new SshServerRecording(recording, channel, _host.Settings.Logger));
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			SshServerLog.PluginFailed(_host.Settings.Logger, "session recorder", SshServerTelemetry.ErrorType(exception));

			return (false, null);
		}
	}

	private async ValueTask<bool> RunProgramAsync(
		ServerSession session,
		Func<ISshServerSession, CancellationToken, ValueTask<ISshSessionProgram>> start,
		SshServerRecording? recording,
		CancellationToken cancellationToken = default)
	{
		// What the server itself sets wins over what the client asked for.
		foreach (ISshSessionEnvironmentSource source in _host.Settings.EnvironmentSources)
		{
			foreach ((string name, string value) in await source.GetVariablesAsync(session, cancellationToken).ConfigureAwait(false))
			{
				session.Variables[name] = value;
			}
		}

		if (_host.SessionVariables.TryGetValue(session.Channel.Closed, out IReadOnlyDictionary<string, string>? endpoints))
		{
			foreach ((string name, string value) in endpoints)
			{
				session.Variables[name] = value;
			}
		}

		ISshSessionProgram program = await start(session, cancellationToken).ConfigureAwait(false);
		bool kept;

		lock (_gate)
		{
			kept = !_over;

			if (kept)
			{
				_program = program;
				_recording = recording;
			}
		}

		if (!kept)
		{
			// The channel closed while the program started.
			await EndAsync(program).ConfigureAwait(false);
		}

		return kept;
	}

	private sealed class ServerSession(
		SshAuthenticatedUser user,
		ISshChannel channel,
		SshTerminalRequest? terminal,
		Dictionary<string, string> variables,
		SshServerRecording? recording) : ISshServerSession
	{
		public SshAuthenticatedUser User => user;

		public ISshChannel Channel => channel;

		public SshTerminalRequest? Terminal => terminal;

		public Dictionary<string, string> Variables => variables;

		public IReadOnlyDictionary<string, string> Environment => variables;

		public void ReportEcho(Func<bool> echoes)
		{
			ArgumentNullException.ThrowIfNull(echoes);
			recording?.ReportEcho(echoes);
		}
	}
}
