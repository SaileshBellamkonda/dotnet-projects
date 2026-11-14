// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// Simulated devices for the PortDown matrix: the transcript simulators of <c>NetTiller.Core.Tests</c>, wrapped so that what one SSH session configures is what the next session
/// reads. The wrapper renders the status and diagnostic commands from an <see cref="IInterfaceState"/> before each line is answered, and turns the configuration lines that
/// shut an interface down or bring it up into changes of that state.
/// </summary>
/// <remarks>
/// <para>
/// The simulators are used unmodified; this class is the sibling of <see cref="SimulatedDevices"/> (whose <c>Commit</c> wrapper it copies in shape) for devices whose state is
/// an interface table instead of a list of configuration lines. <see cref="ConfigStore"/> is not reused: its de-duplication and its line matching do not fit a table.
/// </para>
/// <para>
/// A platform with a commit model (<see cref="PortPlatformCase.CommitModel"/>) stages a change per session and applies it to the state only when a commit executes, so a session
/// that ends before the commit drops the change (on SR Linux the staged lines really survive the session, but the driver discards them on entry and on exit, so a session of the
/// driver never sees them). <see cref="PortFaults"/> loses a commit before the device applies it, or after, by dropping the SSH connection at the commit
/// line, and refuses the shutdown line with the error text of the platform.
/// </para>
/// </remarks>
internal static class SimulatedPortDevices
{
	private static readonly IReadOnlyList<ScriptChunk> _silence = [];

	/// <summary>
	/// Creates the factory of the device of one shell for a platform of the PortDown matrix.
	/// </summary>
	/// <param name="platform">The platform.</param>
	/// <param name="state">The interface state every session reads and changes.</param>
	/// <param name="names">The names the platform's CLI accepts for the ports of the state.</param>
	/// <param name="log">Where the lines the device receives are recorded.</param>
	/// <param name="faults">The faults the device injects.</param>
	/// <returns>The factory; each call is a new SSH session on the same state.</returns>
	public static Func<ScriptedDevice> Ports(PortPlatformCase platform, IInterfaceState state, InterfaceNameMap names, PortDeviceLog log, PortFaults faults)
	{
		ArgumentNullException.ThrowIfNull(platform);
		ArgumentNullException.ThrowIfNull(state);
		ArgumentNullException.ThrowIfNull(names);
		ArgumentNullException.ThrowIfNull(log);
		ArgumentNullException.ThrowIfNull(faults);

		IReadOnlyList<ShowCommand> showCommands = BuildShowCommands(platform);
		return () =>
		{
			ScriptHandle script = CreateScript(platform);
			if (platform.DetectCommand is { } detect)
			{
				script.Outputs[detect] = [.. platform.DetectOutput];
			}

			if (faults.RejectShutdown && platform.SupportsRemediation && platform.Dialect != PortDialect.Linux)
			{
				_ = script.Rejected!.Add(platform.RejectedShutdownLine);
			}

			PortSession session = new(platform, state, names, log, faults, showCommands, script, log.StartSession());
			return new ScriptedDevice(
				time =>
				{
					ScriptedDeviceTransport transport = script.Attach(time);
					session.Disconnect = transport.Close;
					Func<string, IReadOnlyList<ScriptChunk>?> inner = transport.Responder ?? (static _ => null);
					transport.Responder = data => session.Handle(data, inner);
					return transport;
				},
				script.Applied,
				script.Running,
				script.CommitLines,
				script.Saves,
				script.LoggedOut,
				script.Outputs,
				script.Rejected);
		};
	}

	private static List<ShowCommand> BuildShowCommands(PortPlatformCase platform)
	{
		List<ShowCommand> commands = [];
		foreach (string template in platform.DiagnosticCommands.Append(platform.StatusCommand).Distinct(StringComparer.Ordinal))
		{
			string pattern = "^" + Regex.Escape(template).Replace(@"\{0}", @"(?<name>\S+)", StringComparison.Ordinal) + "$";
			commands.Add(new ShowCommand(new Regex(pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2)), string.Equals(template, platform.StatusCommand, StringComparison.Ordinal)));
		}

		return commands;
	}

	private static ScriptHandle CreateScript(PortPlatformCase platform)
	{
		switch (platform.Dialect)
		{
			case PortDialect.Ios:
				{
					CiscoIosScript script = new("router", ScriptedCredentials.SECRET, startPrivileged: false);
					return new ScriptHandle(script.Attach, () => script.InConfig, () => script.AppliedConfig.Count, () => 0, () => script.Prompt, script.ShowOutputs, script.RejectedConfig, () => script.AppliedConfig, () => script.AppliedConfig, () => [], () => script.SaveCount, () => script.LoggedOut);
				}

			case PortDialect.NxOs:
				{
					NxosScript script = new("switch", ScriptedCredentials.SECRET, startPrivileged: false);
					return new ScriptHandle(script.Attach, () => script.InConfig, () => script.AppliedConfig.Count, () => 0, () => script.Prompt, script.ShowOutputs, script.RejectedConfig, () => script.AppliedConfig, () => script.AppliedConfig, () => [], () => script.SaveCount, () => script.LoggedOut);
				}

			case PortDialect.Asa:
				{
					AsaScript script = new("ciscoasa", ScriptedCredentials.SECRET, ScriptedCredentials.USER, ScriptedCredentials.PASSWORD, startPrivileged: false);
					return new ScriptHandle(script.Attach, () => script.InConfig, () => script.AppliedConfig.Count, () => 0, () => script.Prompt, script.ShowOutputs, script.RejectedConfig, () => script.AppliedConfig, () => script.AppliedConfig, () => [], () => script.SaveCount, () => script.LoggedOut);
				}

			case PortDialect.Eos:
				{
					EosScript script = new("arista1", ScriptedCredentials.SECRET, startPrivileged: false);
					return new ScriptHandle(script.Attach, () => script.InConfig, () => script.AppliedConfig.Count, () => 0, () => script.Prompt, script.ShowOutputs, script.RejectedConfig, () => script.AppliedConfig, () => script.AppliedConfig, () => [], () => script.SaveCount, () => script.LoggedOut);
				}

			case PortDialect.Xr:
				{
					XrScript script = new("router");
					return new ScriptHandle(script.Attach, () => script.InConfig, () => script.Candidate.Count, () => script.Commits.Count, () => script.Prompt, script.ShowOutputs, script.RejectedConfig, () => [.. script.Candidate, .. script.Running], () => script.Running, () => script.Commits, () => 0, () => script.LoggedOut);
				}

			case PortDialect.Junos:
				{
					JunosScript script = new("junos1", ScriptedCredentials.USER);
					return new ScriptHandle(script.Attach, () => script.InConfig, () => script.Candidate.Count, () => script.Commits.Count, () => script.Prompt, script.ShowOutputs, script.RejectedConfig, () => [.. script.Candidate, .. script.Running], () => script.Running, () => script.Commits, () => 0, () => script.LoggedOut);
				}

			case PortDialect.PaloAlto:
				{
					PanosScript script = new("PA-VM", ScriptedCredentials.USER) { CommitDuration = TimeSpan.FromSeconds(3) };
					return new ScriptHandle(script.Attach, () => script.InConfig, () => script.Candidate.Count, () => script.Commits.Count, () => script.Prompt, script.ShowOutputs, script.RejectedConfig, () => [.. script.Candidate, .. script.Running], () => script.Running, () => script.Commits, () => 0, () => script.LoggedOut);
				}

			case PortDialect.Fortinet:
				{
					FortinetScript script = new("FGT-01");
					return new ScriptHandle(script.Attach, () => script.InBlock, () => script.AppliedConfig.Count, () => 0, () => script.Prompt, script.ShowOutputs, script.RejectedConfig, () => script.AppliedConfig, () => script.AppliedConfig, () => [], () => 0, () => script.LoggedOut);
				}

			case PortDialect.Huawei:
			case PortDialect.HuaweiV8:
				{
					bool commitModel = platform.Dialect == PortDialect.HuaweiV8;
					HuaweiScript script = new("HUAWEI", vrpv8: commitModel);
					return new ScriptHandle(script.Attach, () => script.InSystemView, () => script.AppliedConfig.Count, () => script.Commits.Count, () => script.Prompt, script.ShowOutputs, script.RejectedConfig, () => script.AppliedConfig, () => commitModel ? script.Running : script.AppliedConfig, () => script.Commits, () => script.SaveCount, () => script.LoggedOut);
				}

			case PortDialect.VyOs:
				{
					VyosScript script = new("vyos", ScriptedCredentials.USER);
					return new ScriptHandle(script.Attach, () => script.InConfig, () => script.Candidate.Count, () => script.Commits.Count, () => script.Prompt, script.ShowOutputs, script.RejectedConfig, () => [.. script.Candidate, .. script.Running], () => script.Running, () => script.Commits, () => script.SaveCount, () => script.LoggedOut);
				}

			case PortDialect.Linux:
				{
					LinuxShellScript script = new(ScriptedCredentials.USER, "linux01", ScriptedCredentials.SECRET);
					return new ScriptHandle(script.Attach, () => false, () => 0, () => 0, () => script.Prompt, script.Outputs, null, () => [], () => [], () => [], () => 0, () => script.LoggedOut);
				}

			case PortDialect.Frr:
				{
					// vtysh applies a line at once: no commit, no candidate.
					FrrScript script = new("n1");
					return new ScriptHandle(script.Attach, () => script.InConfig, () => script.AppliedConfig.Count, () => 0, () => script.Prompt, script.ShowOutputs, script.RejectedConfig, () => script.AppliedConfig, () => script.AppliedConfig, () => [], () => script.SaveCount, () => script.LoggedOut);
				}

			case PortDialect.NokiaSrl:
				{
					// Every session stages in a candidate of its own name. The real device keeps the lines of a session that ended without a commit or a discard; that is the driver's to clean
					// up (it discards on entry and on exit, and clears abandoned candidates when the router holds no more), and is covered by the driver's own tests, not here.
					NokiaSrlScript script = new("n1", ScriptedCredentials.USER);
					return new ScriptHandle(script.Attach, () => script.InConfig, () => script.Candidate.Count, () => script.Commits.Count, () => script.Prompt, script.ShowOutputs, script.RejectedConfig, () => [.. script.Candidate, .. script.Running], () => script.Running, () => script.Commits, () => script.SaveCount, () => script.LoggedOut);
				}

			case PortDialect.RouterOs:
				{
					// RouterOS has no configuration mode and no commit: the wrapper turns the disable and enable lines into changes of the state at once, as it does for a Linux host.
					MikroTikScript script = new("CHR", ScriptedCredentials.USER);
					return new ScriptHandle(script.Attach, () => false, () => script.Applied.Count, () => 0, () => script.Prompt, script.ShowOutputs, script.RejectedConfig, () => script.Applied, () => script.Applied, () => [], () => 0, () => script.LoggedOut);
				}

			default:
				throw new ArgumentOutOfRangeException(nameof(platform), platform.Dialect, "No transcript simulator plays this dialect.");
		}
	}

	private static IReadOnlyList<ScriptChunk> Reply(string echo, IEnumerable<string> output, string prompt) =>
		[new ScriptChunk(echo + "\r\n" + string.Concat(output.Select(static text => text + "\r\n")) + prompt)];

	/// <summary>A transcript simulator seen through the few members the wrapper needs, whatever its class.</summary>
	private sealed record ScriptHandle(
		Func<ManualTimeProvider, ScriptedDeviceTransport> Attach,
		Func<bool> InConfig,
		Func<int> Accepted,
		Func<int> Commits,
		Func<string> Prompt,
		IDictionary<string, string[]> Outputs,
		ISet<string>? Rejected,
		Func<IReadOnlyList<string>> Applied,
		Func<IReadOnlyList<string>> Running,
		Func<IReadOnlyList<string>> CommitLines,
		Func<int> Saves,
		Func<bool> LoggedOut);

	/// <summary>A command whose output the wrapper renders from the state: the status command, or one of the diagnostics.</summary>
	private sealed record ShowCommand(Regex Pattern, bool IsStatus);

	/// <summary>The wrapper of one SSH session.</summary>
	private sealed class PortSession(
		PortPlatformCase platform,
		IInterfaceState state,
		InterfaceNameMap names,
		PortDeviceLog log,
		PortFaults faults,
		IReadOnlyList<ShowCommand> showCommands,
		ScriptHandle script,
		int session)
	{
		private readonly List<(string LinuxName, bool AdminUp)> _staged = [];

		private string? _context;

		/// <summary>Gets or sets the action that drops the SSH connection from the device's side.</summary>
		public Action? Disconnect { get; set; }

		public IReadOnlyList<ScriptChunk>? Handle(string data, Func<string, IReadOnlyList<ScriptChunk>?> inner)
		{
			string line = data.TrimEnd('\r', '\n');
			if (line.Length == 0)
			{
				return inner(data);
			}

			if (platform.Dialect == PortDialect.Linux)
			{
				return HandleLinux(line, data, inner);
			}

			if (platform.Dialect == PortDialect.RouterOs)
			{
				return HandleRouterOs(line, data, inner);
			}

			bool inConfig = script.InConfig();
			log.Record(session, line, inConfig);
			if (!inConfig)
			{
				SeedShowOutput(line);
			}

			CommitLoss loss = CommitLoss.None;
			if (inConfig && PortDeviceLog.IsCommit(line))
			{
				loss = faults.ForCommit(log.CountCommitAttempt());
				if (loss == CommitLoss.BeforeApply)
				{
					DropConnection();
					return _silence;
				}
			}

			int acceptedBefore = script.Accepted();
			int commitsBefore = script.Commits();
			IReadOnlyList<ScriptChunk>? reply = inner(data);

			if (inConfig)
			{
				InterpretConfigLine(line, accepted: script.Accepted() > acceptedBefore);
			}

			if (script.Commits() > commitsBefore)
			{
				log.CountCommitExecuted();
				ApplyStaged();
				if (loss == CommitLoss.AfterApply)
				{
					DropConnection();
					return _silence;
				}
			}

			if (!script.InConfig())
			{
				_context = null;
			}

			return reply;
		}

		private IReadOnlyList<ScriptChunk>? HandleLinux(string line, string data, Func<string, IReadOnlyList<ScriptChunk>?> inner)
		{
			PortConfigLine parsed = PortConfigLine.Parse(line);
			bool isChange = (parsed.Kind is PortConfigKind.Shutdown or PortConfigKind.NoShutdown) && parsed.Name is not null;
			log.Record(session, line, isChange);
			if (!isChange)
			{
				SeedShowOutput(line);
				return inner(data);
			}

			bool adminUp = parsed.Kind == PortConfigKind.NoShutdown;
			if (!names.TryResolve(parsed.Name!, out string linuxName, out _))
			{
				return Reply(line, [$"Cannot find device \"{parsed.Name}\""], script.Prompt());
			}

			if (!adminUp && faults.RejectShutdown && string.Equals(linuxName, platform.LinuxName, StringComparison.Ordinal))
			{
				return Reply(line, ["RTNETLINK answers: Operation not permitted"], script.Prompt());
			}

			state.SetAdmin(linuxName, adminUp);
			return Reply(line, [], script.Prompt());
		}

		private IReadOnlyList<ScriptChunk>? HandleRouterOs(string line, string data, Func<string, IReadOnlyList<ScriptChunk>?> inner)
		{
			PortConfigLine parsed = PortConfigLine.Parse(line);
			bool isChange = (parsed.Kind is PortConfigKind.Shutdown or PortConfigKind.NoShutdown) && parsed.Name is not null;
			log.Record(session, line, isChange);
			if (!isChange)
			{
				SeedShowOutput(line);
				return inner(data);
			}

			if (script.Rejected?.Contains(line) == true)
			{
				// The refused line: the device answers "bad command name" and changes nothing.
				return inner(data);
			}

			if (!names.TryResolve(parsed.Name!, out string linuxName, out _))
			{
				// Captured: the disable or the enable of a name the device does not have answers "no such item".
				return Reply(line, ["no such item"], script.Prompt());
			}

			state.SetAdmin(linuxName, parsed.Kind == PortConfigKind.NoShutdown);
			return Reply(line, [], script.Prompt());
		}

		private void SeedShowOutput(string line)
		{
			foreach (ShowCommand command in showCommands)
			{
				Match match = command.Pattern.Match(line);
				if (!match.Success)
				{
					continue;
				}

				string name = match.Groups["name"].Value;
				if (command.IsStatus && faults.StatusText is { } statusText)
				{
					script.Outputs[line] = [.. statusText];
					return;
				}

				if (command.IsStatus && platform.Dialect == PortDialect.Linux && state is IKernelLinkText kernel)
				{
					// A Linux host backed by a real kernel prints what the kernel's own "ip link show" printed, for a port it has and for one it has not.
					script.Outputs[line] = [.. kernel.ShowLink(name)];
					return;
				}

				bool found = names.TryResolve(name, out string linuxName, out string canonicalName);
				script.Outputs[line] = command.IsStatus
					? PortStatusRenderer.Status(platform.Dialect, found ? canonicalName : name, found ? state.Read(linuxName) : InterfaceStatus.Missing)
					: found ? PortStatusRenderer.Diagnostic(line) : PortStatusRenderer.NotFound(platform.Dialect, name);
				return;
			}
		}

		private void InterpretConfigLine(string line, bool accepted)
		{
			if (line is "exit" or "end" or "quit" or "return")
			{
				_context = null;
				return;
			}

			if (!accepted)
			{
				return;
			}

			PortConfigLine parsed = PortConfigLine.Parse(line);
			switch (parsed.Kind)
			{
				case PortConfigKind.EntersInterface:
					_context = names.TryResolve(parsed.Name!, out string entered, out _) ? entered : null;
					break;
				case PortConfigKind.Shutdown or PortConfigKind.NoShutdown:
					string? linuxName = _context;
					if (parsed.Name is not null)
					{
						linuxName = names.TryResolve(parsed.Name, out string named, out _) ? named : null;
					}

					if (linuxName is not null)
					{
						Change(linuxName, parsed.Kind == PortConfigKind.NoShutdown);
					}

					break;
			}
		}

		private void Change(string linuxName, bool adminUp)
		{
			if (platform.CommitModel)
			{
				_staged.Add((linuxName, adminUp));
			}
			else
			{
				state.SetAdmin(linuxName, adminUp);
			}
		}

		private void ApplyStaged()
		{
			foreach ((string linuxName, bool adminUp) in _staged)
			{
				state.SetAdmin(linuxName, adminUp);
			}

			_staged.Clear();
		}

		private void DropConnection() => Disconnect?.Invoke();
	}
}
