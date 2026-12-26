// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Server.Handlers;

// The requests of a session channel. Each is asked of the authorization before anything is done with it, and the
// protocol has already refused those that are out of order. The requests of one channel come one at a time.
// Specification: RFC 4254 sections 6.2, 6.4, 6.5, 6.7, 6.9 and 8; RFC 4335 section 3.
internal sealed partial class SshServerSessionRun
{
	// The largest dimension a terminal of either platform takes.
	private const uint LARGEST_DIMENSION = 32767;

	private readonly Dictionary<string, string> _variables = new(StringComparer.Ordinal);
	private SshTerminalRequest? _terminal;

	private List<ISshChannelRequestHandler> CreateHandlers()
	{
		SshServerSettings settings = _server.Settings;
		List<ISshChannelRequestHandler> handlers = [];

		// A command that a key sets runs in place of what the client asks for.
		string? forced = SshKeyRestrictions.ForcedCommand(_server.User.KeyOptions);

		if (settings.Commands is { } commands)
		{
			handlers.Add(new Starting(this, new Asked(_server, SshSessionRequestNames.EXEC, (channel, request, token) =>
				forced is null
					? RunAsync(channel, commands, SshSessionRequests.ParseCommand(request), token)
					: ForceAsync(channel, commands, forced, SshSessionRequests.ParseCommand(request), token))));
		}

		if (settings.Shell is { } shell)
		{
			handlers.Add(new Starting(this, new Asked(_server, SshSessionRequestNames.SHELL, (channel, _, token) =>
				forced is null ? ShellAsync(channel, shell, token)
					: settings.Commands is { } runner ? ForceAsync(channel, runner, forced, asked: null, token)
					: ValueTask.FromResult(false))));
		}

		// What follows means something only to a program, and a consumer's own handler of a request takes its place.
		if (handlers.Count > 0)
		{
			Add(handlers, SshSessionRequestNames.PSEUDO_TERMINAL, (_, request, _) => ValueTask.FromResult(SetTerminal(request)));
			Add(handlers, SshSessionRequestNames.ENVIRONMENT, (_, request, _) => ValueTask.FromResult(SetVariable(request)));
			handlers.AddRange(CreateRunningHandlers());
		}

		// A hosted session takes no subsystem, whose channel could not move to another connection.
		if (_io is not null)
		{
			handlers.Add(new Refusing(SshSessionRequestNames.SUBSYSTEM));
		}
		else if (SshKeyRestrictions.ReplacesSubsystems(_server.User.KeyOptions))
		{
			// The handler stands before every subsystem of the name, so that none runs, also where nothing can run instead.
			handlers.Add(new Starting(this, new Asked(_server, SshSessionRequestNames.SUBSYSTEM, (channel, _, token) =>
				forced is not null && settings.Commands is { } runner
					? ForceAsync(channel, runner, forced, asked: null, token)
					: ValueTask.FromResult(false))));
		}

		return handlers;
	}

	// What acts on a program that runs.
	private List<ISshChannelRequestHandler> CreateRunningHandlers()
	{
		List<ISshChannelRequestHandler> handlers = [];
		Add(handlers, SshSessionRequestNames.WINDOW_CHANGE, (_, request, token) => ResizeAsync(request, token));
		Add(handlers, SshSessionRequestNames.SIGNAL, (_, request, token) => SignalAsync(request, token));
		Add(handlers, SshSessionRequestNames.BREAK, (_, request, token) => BreakAsync(request, token));

		return handlers;
	}

	private void Add(
		List<ISshChannelRequestHandler> handlers,
		string name,
		Func<ISshChannel, SshRequest, CancellationToken, ValueTask<bool>> act)
	{
		if (!_server.Settings.ChannelRequestHandlers.Any(handler => handler.ChannelType == SshChannelTypes.SESSION && handler.RequestName == name))
		{
			handlers.Add(new Asked(_server, name, act));
		}
	}

	private async ValueTask<bool> RunAsync(ISshChannel channel, ISshCommandHandler commands, string command, CancellationToken cancellationToken) =>
		await _server.Audit.RecordAsync(SshAuditEventTypes.COMMAND, SshAuditOutcome.Success, target: _server.Settings.Redaction.Redact(command), cancellationToken: cancellationToken)
			.ConfigureAwait(false)
		&& await StartAsync(channel, command, (session, token) => commands.StartAsync(session, command, token), cancellationToken).ConfigureAwait(false);

	private async ValueTask<bool> ShellAsync(ISshChannel channel, ISshShellHandler shell, CancellationToken cancellationToken) =>
		await _server.Audit.RecordAsync(SshAuditEventTypes.COMMAND, SshAuditOutcome.Success, SshSessionRequestNames.SHELL, cancellationToken: cancellationToken)
			.ConfigureAwait(false)
		&& await StartAsync(channel, command: null, shell.StartAsync, cancellationToken).ConfigureAwait(false);

	// The policies are asked about what runs, besides what was asked.
	// The program learns what the client asked to run, where it asked for a command.
	private async ValueTask<bool> ForceAsync(
		ISshChannel channel,
		ISshCommandHandler commands,
		string command,
		string? asked,
		CancellationToken cancellationToken)
	{
		SshAuthorizationRequest runs = SshAuthorizationTarget.Request(_server.User, channel, SshSessionRequests.Command(command));

		if (!await _server.Settings.Authorization
			.AllowsForcedCommandAsync(runs, _server.Approvals.While(channel.Closed), cancellationToken)
			.ConfigureAwait(false))
		{
			_ = await _server.Audit.DeniedAsync(runs, cancellationToken).ConfigureAwait(false);

			return false;
		}

		if (asked is not null)
		{
			lock (_gate)
			{
				_variables[SshTextAuthorizedKeys.ORIGINAL_COMMAND_VARIABLE] = asked;
			}
		}

		return await _server.Audit.RecordAsync(SshAuditEventTypes.COMMAND, SshAuditOutcome.Success, "forced", _server.Settings.Redaction.Redact(command), cancellationToken)
				.ConfigureAwait(false)
			&& await StartAsync(channel, command, (session, token) => commands.StartAsync(session, command, token), cancellationToken).ConfigureAwait(false);
	}

	private async ValueTask<bool> StartAsync(
		ISshChannel channel,
		string? command,
		Func<ISshServerSession, CancellationToken, ValueTask<ISshSessionProgram>> start,
		CancellationToken cancellationToken)
	{
		SshTerminalRequest? terminal;
		Dictionary<string, string> variables;

		lock (_gate)
		{
			terminal = _terminal;
			variables = new Dictionary<string, string>(_variables, StringComparer.Ordinal);
		}

		// Under the recording, so that an observer sees only what the recording took.
		ISshChannel observed = _server.Output.Attach(_io ?? channel);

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
			ServerSession session = new(_server.User, recording?.Channel ?? observed, terminal, variables, recording);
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

	// A session that is to be recorded and cannot be is refused.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A recorder is a plug-in; one that fails asks for a refusal.")]
	private async ValueTask<(bool Allowed, SshServerRecording? Recording)> RecordedAsync(
		ISshChannel channel,
		string? command,
		SshTerminalRequest? terminal,
		CancellationToken cancellationToken)
	{
		if (_server.Settings.Recorder is not { } recorder)
		{
			return (true, null);
		}

		SshRecordingContext context = new()
		{
			ConnectionId = _server.Id,
			UserName = _server.UserName,
			RemoteEndPoint = _server.RemoteEndPoint,
			Command = command is null ? null : _server.Settings.Redaction.Redact(command),
			TerminalType = terminal?.Type,
			Columns = terminal?.Size.Columns ?? 0,
			Rows = terminal?.Size.Rows ?? 0,
		};

		try
		{
			ISshSessionRecording? recording = await recorder.StartAsync(context, cancellationToken).ConfigureAwait(false);

			return (true, recording is null ? null : new SshServerRecording(recording, channel, _server.Settings.Logger));
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			SshServerLog.PluginFailed(_server.Settings.Logger, "session recorder", SshServerTelemetry.ErrorType(exception));

			return (false, null);
		}
	}

	private async ValueTask<bool> RunProgramAsync(
		ServerSession session,
		Func<ISshServerSession, CancellationToken, ValueTask<ISshSessionProgram>> start,
		SshServerRecording? recording,
		CancellationToken cancellationToken)
	{
		// What the server itself sets wins over what the client asked for.
		foreach (ISshSessionEnvironmentSource source in _server.Settings.EnvironmentSources)
		{
			foreach ((string name, string value) in await source.GetVariablesAsync(session, cancellationToken).ConfigureAwait(false))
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

	private bool SetTerminal(SshRequest request)
	{
		SshTerminalRequest asked = SshSessionRequests.ParsePseudoTerminal(request);

		// The type reaches programs, which look up a file of that name: only visible ASCII, and no path.
		if (asked.Type.Length > _server.Settings.SessionOptions.MaximumTerminalTypeLength
			|| asked.Type.AsSpan().ContainsAnyExceptInRange('!', '~') || asked.Type.Contains('/', StringComparison.Ordinal))
		{
			return false;
		}

		lock (_gate)
		{
			_terminal = new SshTerminalRequest
			{
				Type = asked.Type,
				Size = Clamp(asked.Size),
				Modes = [.. asked.Modes.Where(static mode => !IsFlag(mode.Opcode) || mode.Value <= 1)],
			};
		}

		return true;
	}

	private bool SetVariable(SshRequest request)
	{
		(string name, string value) = SshSessionRequests.ParseEnvironmentVariable(request);
		SshServerSessionOptions options = _server.Settings.SessionOptions;

		if (Encoding.UTF8.GetByteCount(value) > options.MaximumEnvironmentValueLength)
		{
			return false;
		}

		lock (_gate)
		{
			if (!_variables.ContainsKey(name) && _variables.Count >= options.MaximumEnvironmentVariables)
			{
				return false;
			}

			_variables[name] = value;
		}

		return true;
	}

	// Before the program starts, the new size is that of the terminal it starts with.
	private async ValueTask<bool> ResizeAsync(SshRequest request, CancellationToken cancellationToken)
	{
		SshTerminalSize size = Clamp(SshSessionRequests.ParseWindowChange(request));
		ISshSessionProgram? program;
		SshServerRecording? recording;

		lock (_gate)
		{
			if (_terminal is not { } terminal)
			{
				return false;
			}

			program = _program;
			recording = _recording;

			if (program is null)
			{
				_terminal = new SshTerminalRequest { Type = terminal.Type, Size = size, Modes = terminal.Modes };

				return true;
			}
		}

		if (recording is not null)
		{
			await recording.ResizeAsync(size, cancellationToken).ConfigureAwait(false);
		}

		await program.ResizeAsync(size, cancellationToken).ConfigureAwait(false);

		return true;
	}

	private async ValueTask<bool> SignalAsync(SshRequest request, CancellationToken cancellationToken)
	{
		if (Program() is not { } program)
		{
			return false;
		}

		await program.SignalAsync(SshSessionRequests.ParseSignal(request), cancellationToken).ConfigureAwait(false);

		return true;
	}

	private async ValueTask<bool> BreakAsync(SshRequest request, CancellationToken cancellationToken) =>
		Program() is { } program && await program.BreakAsync(SshSessionRequests.ParseBreak(request), cancellationToken).ConfigureAwait(false);

	private static SshTerminalSize Clamp(SshTerminalSize size) => new(
		Math.Min(size.Columns, LARGEST_DIMENSION),
		Math.Min(size.Rows, LARGEST_DIMENSION),
		Math.Min(size.PixelWidth, LARGEST_DIMENSION),
		Math.Min(size.PixelHeight, LARGEST_DIMENSION));

	// The input, local, output and control modes, IUTF8 among them, take 0 or 1; the rest are characters and speeds.
	private static bool IsFlag(byte opcode) => opcode is (>= 30 and <= 42) or (>= 50 and <= 62) or (>= 70 and <= 75) or (>= 90 and <= 93);

	// A request the channel does not take, whatever is registered for it.
	private sealed class Refusing(string requestName) : ISshChannelRequestHandler
	{
		public string ChannelType => SshChannelTypes.SESSION;

		public string RequestName => requestName;

		public ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(false);
	}

	// One request of the session: authorization first, then what it asks for.
	private sealed class Asked(
		SshServerConnection server,
		string requestName,
		Func<ISshChannel, SshRequest, CancellationToken, ValueTask<bool>> act) : ISshChannelRequestHandler
	{
		public string ChannelType => SshChannelTypes.SESSION;

		public string RequestName => requestName;

		public async ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default)
		{
			using IDisposable work = server.Work.Enter();

			return await server.AllowsAsync(SshAuthorizationTarget.Request(server.User, channel, request), channel, cancellationToken).ConfigureAwait(false)
				&& await act(channel, request, cancellationToken).ConfigureAwait(false);
		}
	}

	// A request that starts a program.
	private sealed class Starting(SshServerSessionRun run, Asked asked) : ISshChannelRequestReplyHandler
	{
		public string ChannelType => asked.ChannelType;

		public string RequestName => asked.RequestName;

		public async ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default)
		{
			using SshServerOperation starting = SshServerTelemetry.StartSession(asked.RequestName);

			try
			{
				bool started = await asked.HandleAsync(channel, request, cancellationToken).ConfigureAwait(false);

				if (started)
				{
					lock (run._gate)
					{
						run._startedWith = request;
					}

					starting.Succeed();
				}

				return started;
			}
			catch (Exception exception)
			{
				starting.Fail(exception);

				throw;
			}
		}

		// The program may end, and the channel close, only now that the reply is on its way.
		public void Replied(ISshChannel channel, SshRequest request, bool succeeded)
		{
			if (succeeded || !request.WantReply)
			{
				run._decided.TrySetResult();
			}
		}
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
