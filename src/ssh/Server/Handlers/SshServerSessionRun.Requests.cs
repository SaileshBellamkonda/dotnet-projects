// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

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
					: ForceAsync(channel, commands, forced, token))));
		}

		if (settings.Shell is { } shell)
		{
			handlers.Add(new Starting(this, new Asked(_server, SshSessionRequestNames.SHELL, (channel, _, token) =>
				forced is null ? ShellAsync(channel, shell, token)
					: settings.Commands is { } runner ? ForceAsync(channel, runner, forced, token)
					: ValueTask.FromResult(false))));
		}

		// What follows means something only to a program, and a consumer's own handler of a request takes its place.
		if (handlers.Count > 0)
		{
			Add(SshSessionRequestNames.PSEUDO_TERMINAL, (_, request, _) => ValueTask.FromResult(SetTerminal(request)));
			Add(SshSessionRequestNames.ENVIRONMENT, (_, request, _) => ValueTask.FromResult(SetVariable(request)));
			Add(SshSessionRequestNames.WINDOW_CHANGE, (_, request, token) => ResizeAsync(request, token));
			Add(SshSessionRequestNames.SIGNAL, (_, request, token) => SignalAsync(request, token));
			Add(SshSessionRequestNames.BREAK, (_, request, token) => BreakAsync(request, token));
		}

		return handlers;

		void Add(string name, Func<ISshChannel, SshRequest, CancellationToken, ValueTask<bool>> act)
		{
			if (!settings.ChannelRequestHandlers.Any(handler => handler.ChannelType == SshChannelTypes.SESSION && handler.RequestName == name))
			{
				handlers.Add(new Asked(_server, name, act));
			}
		}
	}

	private async ValueTask<bool> RunAsync(ISshChannel channel, ISshCommandHandler commands, string command, CancellationToken cancellationToken) =>
		await _server.Audit.RecordAsync(SshAuditEventTypes.COMMAND, SshAuditOutcome.Success, target: command, cancellationToken: cancellationToken)
			.ConfigureAwait(false)
		&& await StartAsync(channel, (session, token) => commands.StartAsync(session, command, token), cancellationToken).ConfigureAwait(false);

	private async ValueTask<bool> ShellAsync(ISshChannel channel, ISshShellHandler shell, CancellationToken cancellationToken) =>
		await _server.Audit.RecordAsync(SshAuditEventTypes.COMMAND, SshAuditOutcome.Success, SshSessionRequestNames.SHELL, cancellationToken: cancellationToken)
			.ConfigureAwait(false)
		&& await StartAsync(channel, shell.StartAsync, cancellationToken).ConfigureAwait(false);

	// The policies are asked about what runs, besides what was asked.
	private async ValueTask<bool> ForceAsync(ISshChannel channel, ISshCommandHandler commands, string command, CancellationToken cancellationToken)
	{
		SshAuthorizationRequest runs = SshAuthorizationTarget.Request(_server.User, channel, SshSessionRequests.Command(command));

		if (!await _server.Settings.Authorization.AllowsForcedCommandAsync(runs, cancellationToken).ConfigureAwait(false))
		{
			_ = await _server.Audit.DeniedAsync(runs, cancellationToken).ConfigureAwait(false);

			return false;
		}

		return await _server.Audit.RecordAsync(SshAuditEventTypes.COMMAND, SshAuditOutcome.Success, "forced", command, cancellationToken)
				.ConfigureAwait(false)
			&& await StartAsync(channel, (session, token) => commands.StartAsync(session, command, token), cancellationToken).ConfigureAwait(false);
	}

	private async ValueTask<bool> StartAsync(
		ISshChannel channel,
		Func<ISshServerSession, CancellationToken, ValueTask<ISshSessionProgram>> start,
		CancellationToken cancellationToken)
	{
		ServerSession session;

		lock (_gate)
		{
			session = new ServerSession(_server.User, channel, _terminal, new Dictionary<string, string>(_variables, StringComparer.Ordinal));
		}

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

		// A zero would cut the type short for whoever hands it to the system.
		if (asked.Type.Length > _server.Settings.SessionOptions.MaximumTerminalTypeLength || asked.Type.Contains('\0', StringComparison.Ordinal))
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

		lock (_gate)
		{
			if (_terminal is not { } terminal)
			{
				return false;
			}

			program = _program;

			if (program is null)
			{
				_terminal = new SshTerminalRequest { Type = terminal.Type, Size = size, Modes = terminal.Modes };

				return true;
			}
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

			return await server.AllowsAsync(SshAuthorizationTarget.Request(server.User, channel, request), cancellationToken).ConfigureAwait(false)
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
		Dictionary<string, string> variables) : ISshServerSession
	{
		public SshAuthenticatedUser User => user;

		public ISshChannel Channel => channel;

		public SshTerminalRequest? Terminal => terminal;

		public Dictionary<string, string> Variables => variables;

		public IReadOnlyDictionary<string, string> Environment => variables;
	}
}
