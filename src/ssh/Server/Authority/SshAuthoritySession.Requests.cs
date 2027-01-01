// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Middleware;
using GoldBull.Ssh.Server.Separation.UserProcess;

namespace GoldBull.Ssh.Server.Authority;

// The requests of a session. The authority parses each itself, asks the authorization before anything is done with it and
// applies the key restrictions, the command a key sets and the limits of the environment. The requests of one session
// come one at a time.
// Specification: RFC 4254 sections 6.2, 6.4, 6.5, 6.7, 6.9 and 8; RFC 4335 section 3.
internal sealed partial class SshAuthoritySession
{
	// The largest dimension a terminal of either platform takes.
	private const uint LARGEST_DIMENSION = 32767;

	private readonly Dictionary<string, string> _variables = new(StringComparer.Ordinal);
	private SshTerminalRequest? _terminal;

	/// <summary>Judges one request of the session and does what it asks.</summary>
	/// <returns><see langword="false"/> when it was refused.</returns>
	public async ValueTask<bool> RequestAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken)
	{
		SshServerConnection host = _host;

		SshAuthorizationRequest asked = SshAuthorizationTarget.Request(host.User, channel, request);

		// What starts a program is passed to the custom slot once what runs is known, which the command a key sets decides.
		bool starts = request.Name is SshSessionRequestNames.EXEC or SshSessionRequestNames.SHELL or SshSessionRequestNames.SUBSYSTEM;
		bool done = starts
			? await StartsAsync(channel, request, asked, cancellationToken).ConfigureAwait(false)
			: await host.AllowsAsync(asked, channel, token => ActAsync(channel, request, SshPendingAllowance.Settled, token), cancellationToken)
				.ConfigureAwait(false);

		if (done && starts)
		{
			lock (_gate)
			{
				_startedWith = request;
			}
		}

		return done;
	}

	private async ValueTask<bool> StartsAsync(ISshChannel channel, SshRequest request, SshAuthorizationRequest asked, CancellationToken cancellationToken = default)
	{
		if (!await SshServerRequestPipeline.JudgesAsync(_host, asked, _host.Approvals.While(channel.Closed), cancellationToken).ConfigureAwait(false))
		{
			return false;
		}

		// Where middleware may refuse what starts, the allowance of the request waits for them.
		SshServerConnection host = _host;
		SshPendingAllowance allowance = new(token => SshServerRequestPipeline.RecordAllowedAsync(host, asked, token));

		if (!SshServerRequestPipeline.Observes<SshCommandMiddlewareContext>(host)
			&& !SshServerRequestPipeline.Observes<SshShellMiddlewareContext>(host)
			&& !await allowance.RecordAsync(cancellationToken).ConfigureAwait(false))
		{
			return false;
		}

		bool done = await ActAsync(channel, request, allowance, cancellationToken).ConfigureAwait(false);

		// What did not come as far as the slot was allowed all the same.
		return await allowance.RecordAsync(cancellationToken).ConfigureAwait(false) && done;
	}

	private ValueTask<bool> ActAsync(ISshChannel channel, SshRequest request, SshPendingAllowance allowance, CancellationToken cancellationToken)
	{
		SshServerSettings settings = _host.Settings;

		// A command that a key sets runs in place of what the client asks for.
		string? forced = SshKeyRestrictions.ForcedCommand(_host.User.KeyOptions);

		ISshCommandHandler? runsCommands = settings.Commands;
		ISshShellHandler? runsShell = settings.Shell;

		// With accounts the registered handlers never run here, as the server: the process of the account runs them, and
		// where there is none nothing runs.
		if (settings.RunsAsAccount)
		{
			SshUserPrograms? programs = _host.UserPrograms;
			runsCommands = runsCommands is null ? null : programs;
			runsShell = runsShell is null ? null : programs;
		}

		switch (request.Name)
		{
			case SshSessionRequestNames.EXEC when runsCommands is { } commands:
				return forced is null
					? RunAsync(channel, commands, SshSessionRequests.ParseCommand(request), request, allowance, cancellationToken)
					: ForceAsync(channel, commands, forced, SshSessionRequests.ParseCommand(request), request, allowance, cancellationToken);
			case SshSessionRequestNames.SHELL when runsShell is { } shell:
				return forced is null ? ShellAsync(channel, shell, request, allowance, cancellationToken)
					: runsCommands is { } runner ? ForceAsync(channel, runner, forced, asked: null, request, allowance, cancellationToken)
					: ValueTask.FromResult(false);
			case SshSessionRequestNames.SUBSYSTEM:
				// Only the command of a key runs here; a subsystem itself is not a program of the session.
				return _io is null && forced is not null && SshKeyRestrictions.ReplacesSubsystems(_host.User.KeyOptions)
					&& runsCommands is { } replacing
						? ForceAsync(channel, replacing, forced, asked: null, request, allowance, cancellationToken)
						: ValueTask.FromResult(false);
			case SshSessionRequestNames.PSEUDO_TERMINAL:
				return ValueTask.FromResult(SetTerminal(request));
			case SshSessionRequestNames.ENVIRONMENT:
				return ValueTask.FromResult(SetVariable(request));
			case SshSessionRequestNames.WINDOW_CHANGE:
				return ResizeAsync(request, cancellationToken);
			case SshSessionRequestNames.SIGNAL:
				return SignalAsync(request, cancellationToken);
			case SshSessionRequestNames.BREAK:
				return BreakAsync(request, cancellationToken);
			default:
				return ValueTask.FromResult(false);
		}
	}

	private ValueTask<bool> RunAsync(
		ISshChannel channel,
		ISshCommandHandler commands,
		string command,
		SshRequest request,
		SshPendingAllowance allowance,
		CancellationToken cancellationToken) =>
		PassCommandAsync(
			channel,
			request,
			command,
			forced: false,
			allowance,
			async token =>
				await _host.Audit.RecordAsync(SshAuditEventTypes.COMMAND, SshAuditOutcome.Success, target: _host.Settings.Redaction.Redact(command), cancellationToken: token)
					.ConfigureAwait(false)
				&& await StartAsync(channel, command, (session, starting) => commands.StartAsync(session, command, starting), token).ConfigureAwait(false),
			cancellationToken);

	private ValueTask<bool> ShellAsync(
		ISshChannel channel,
		ISshShellHandler shell,
		SshRequest request,
		SshPendingAllowance allowance,
		CancellationToken cancellationToken)
	{
		SshAuthorizationRequest asked = SshAuthorizationTarget.Request(_host.User, channel, request);

		return SshServerRequestPipeline.PassAsync(
			_host,
			() =>
			{
				lock (_gate)
				{
					return SshServerMiddlewareContexts.Shell(
						_host, asked, _terminal, new Dictionary<string, string>(_variables, StringComparer.Ordinal));
				}
			},
			async token =>
				await allowance.RecordAsync(token).ConfigureAwait(false)
				&& await _host.Audit.RecordAsync(SshAuditEventTypes.COMMAND, SshAuditOutcome.Success, SshSessionRequestNames.SHELL, cancellationToken: token)
					.ConfigureAwait(false)
				&& await StartAsync(channel, command: null, shell.StartAsync, token).ConfigureAwait(false),
			(middleware, token) => RefusedAsync(asked, allowance, middleware, token),
			cancellationToken);
	}

	// The custom slot of what runs as a command.
	private ValueTask<bool> PassCommandAsync(
		ISshChannel channel,
		SshRequest request,
		string command,
		bool forced,
		SshPendingAllowance allowance,
		Func<CancellationToken, ValueTask<bool>> next,
		CancellationToken cancellationToken = default)
	{
		SshAuthorizationRequest asked = SshAuthorizationTarget.Request(_host.User, channel, request);
		// What is refused is named by what would run.
		SshAuthorizationRequest runs = forced
			? SshAuthorizationTarget.Request(_host.User, channel, SshSessionRequests.Command(command))
			: asked;

		return SshServerRequestPipeline.PassAsync(
			_host,
			() =>
			{
				lock (_gate)
				{
					return SshServerMiddlewareContexts.Command(_host, asked, command, forced, _terminal);
				}
			},
			async token => await allowance.RecordAsync(token).ConfigureAwait(false) && await next(token).ConfigureAwait(false),
			(middleware, token) => RefusedAsync(runs, allowance, middleware, token),
			cancellationToken);
	}

	private ValueTask RefusedAsync(SshAuthorizationRequest asked, SshPendingAllowance allowance, string? middleware, CancellationToken cancellationToken = default)
	{
		allowance.Withhold();

		return SshServerRequestPipeline.RefusedAsync(_host, asked, middleware, cancellationToken);
	}

	// The policies are asked about what runs, besides what was asked. The program learns what the client asked to run,
	// where it asked for a command.
	private async ValueTask<bool> ForceAsync(
		ISshChannel channel,
		ISshCommandHandler commands,
		string command,
		string? asked,
		SshRequest request,
		SshPendingAllowance allowance,
		CancellationToken cancellationToken)
	{
		SshAuthorizationRequest runs = SshAuthorizationTarget.Request(_host.User, channel, SshSessionRequests.Command(command));

		if (!await SshServerRequestPipeline.JudgesForcedCommandAsync(_host, runs, _host.Approvals.While(channel.Closed), cancellationToken).ConfigureAwait(false))
		{
			return false;
		}

		return await PassCommandAsync(
			channel,
			request,
			command,
			forced: true,
			allowance,
			async token =>
			{
				if (asked is not null)
				{
					lock (_gate)
					{
						_variables[SshTextAuthorizedKeys.ORIGINAL_COMMAND_VARIABLE] = asked;
					}
				}

				return await _host.Audit.RecordAsync(SshAuditEventTypes.COMMAND, SshAuditOutcome.Success, "forced", _host.Settings.Redaction.Redact(command), token)
						.ConfigureAwait(false)
					&& await StartAsync(channel, command, (session, starting) => commands.StartAsync(session, command, starting), token).ConfigureAwait(false);
			},
			cancellationToken).ConfigureAwait(false);
	}

	private bool SetTerminal(SshRequest request)
	{
		SshTerminalRequest asked = SshSessionRequests.ParsePseudoTerminal(request);

		// The type reaches programs, which look up a file of that name: only visible ASCII, and no path.
		if (asked.Type.Length > _host.Settings.SessionOptions.MaximumTerminalTypeLength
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
		SshServerSessionOptions options = _host.Settings.SessionOptions;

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
}
