// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// A small Nokia SR Linux CLI simulator for <see cref="ScriptedDeviceTransport"/>: the two-line prompt with its context line, the redraw phase of the login
/// (until <c>environment cli-engine type basic</c>), private candidates that <b>survive the session</b>, <c>commit stay</c> (with failure), <c>discard stay</c>,
/// <c>save startup</c>, the state of the candidates and of the configuration sessions, <c>tools system configuration candidate &lt;name&gt; clear</c>, and the interface status commands.
/// </summary>
/// <remarks>
/// <para>
/// The replies follow the captures in <see cref="NokiaSrlCaptures"/> (image <c>ghcr.io/nokia/srlinux:26.7.2</c>): a command is echoed with <c>\r\n</c>, the output
/// lines end with <c>\r\n</c>, then come a blank line, the context line (<c>--{ + candidate private private-admin }--[  ]--</c>) and the prompt
/// (<c>A:admin@n1# </c>). The login banner, and the replies to the two preparation commands, are the verbatim ANSI captures with the host name, user and
/// context line replaced. The candidates, the running configuration and the ports belong to the script, not to a session; the CLI engine and the candidate a session is in belong to the session: attach the
/// script twice to model two SSH sessions, one after the other or at the same time.
/// </para>
/// <para>
/// <b>Candidates</b> (verified on the same image). <c>enter candidate private</c> is the candidate of the account (<c>private-admin</c>), the same one for every session of the account;
/// <c>enter candidate private name &lt;name&gt;</c> is a candidate of its own. A candidate without uncommitted lines is gone when its last session leaves it; one that holds lines stays, also after the session
/// ended. The router keeps at most <see cref="MaxCandidates"/> candidates and refuses to create another one.
/// </para>
/// <para>
/// Not modelled (not captured): the result of a comment on <c>commit stay</c>, a conflict between two commits, and a failing <c>save startup</c> (the failure text is invented).
/// </para>
/// </remarks>
internal sealed class NokiaSrlScript
{
	// The options a real parse error lists, shortened; '#' is in the real list and must not end a prompt read.
	private const string ENTER = "enter candidate private";

	private const string ENTER_NAMED = ENTER + " name ";

	private const string PARSING_OPTIONS = "['!!', '!!!', '#', '>', '>>', 'acl', 'bfd', 'interface', 'network-instance', 'platform', 'qos', 'routing-policy', 'system', 'tunnel']";

	// The candidates by name, in the order they were created.
	private readonly Dictionary<string, List<string>> _candidates = new(StringComparer.Ordinal);

	// The sessions that are connected.
	private readonly List<Shell> _shells = [];

	// Lines that wait for the next candidate that is entered.
	private readonly List<string> _seeded = [];

	private readonly List<string> _running = [];

	private readonly List<string> _commits = [];

	private readonly Dictionary<string, Port> _ports = new(StringComparer.Ordinal);

	// The session that wrote last.
	private Shell _shell = new();

	private int _sessions;

	private bool _unsaved;

	/// <summary>Initializes a new instance of the <see cref="NokiaSrlScript"/> class.</summary>
	/// <param name="hostname">The device host name.</param>
	/// <param name="user">The login user.</param>
	public NokiaSrlScript(string hostname = "n1", string user = "admin")
	{
		Hostname = hostname;
		User = user;
		AddPort("ethernet-1/1");
		AddPort("ethernet-1/2");
		AddPort("ethernet-1/9", adminEnabled: false);
	}

	/// <summary>Gets the host name.</summary>
	public string Hostname { get; }

	/// <summary>Gets the login user.</summary>
	public string User { get; }

	/// <summary>Gets whether the session that wrote last is in the candidate datastore.</summary>
	public bool InConfig => _shell.Candidate is not null;

	/// <summary>Gets whether the user of the session that wrote last logged out (the channel is closed).</summary>
	public bool LoggedOut => _shell.LoggedOut;

	/// <summary>Gets how many times the configuration was saved.</summary>
	public int SaveCount { get; private set; }

	/// <summary>Gets how many times a session discarded the candidate.</summary>
	public int DiscardCount { get; private set; }

	/// <summary>Gets or sets whether commits fail the way the device rejects a line at commit time (<c>Error: Commit failed</c>, the candidate keeps its lines).</summary>
	public bool FailCommits { get; set; }

	/// <summary>Gets or sets whether <c>save startup</c> fails.</summary>
	public bool FailSave { get; set; }

	/// <summary>Gets the canned output of commands, keyed by the full command.</summary>
	public Dictionary<string, string[]> ShowOutputs { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the configuration lines that were made and not yet committed, of every candidate; they stay after the session ends.</summary>
	public IReadOnlyList<string> Candidate => [.. _candidates.Values.SelectMany(static lines => lines)];

	/// <summary>Gets the names of the candidates the router holds, in the order they were created.</summary>
	public IReadOnlyList<string> CandidateNames => [.. _candidates.Keys];

	/// <summary>Gets or sets how many candidates the router keeps (<c>system configuration max-candidates</c>).</summary>
	public int MaxCandidates { get; set; } = 10;

	/// <summary>Gets the committed configuration lines.</summary>
	public IReadOnlyList<string> Running => _running;

	/// <summary>Gets the commit commands the device executed, in order.</summary>
	public IReadOnlyList<string> Commits => _commits;

	/// <summary>Gets the configuration lines the device rejects with a parse error.</summary>
	public HashSet<string> RejectedConfig { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the current context line and prompt line (the part of the prompt that follows the blank line).</summary>
	public string Prompt => Context() + "\r\n" + PromptLine;

	private string PromptLine => $"A:{User}@{Hostname}# ";

	/// <summary>Adds an interface.</summary>
	/// <param name="name">The interface name, for example <c>ethernet-1/3</c>.</param>
	/// <param name="adminEnabled">Whether it is administratively enabled.</param>
	/// <param name="carrierUp">Whether the link partner is up.</param>
	public void AddPort(string name, bool adminEnabled = true, bool carrierUp = true) => _ports[name] = new Port { AdminEnabled = adminEnabled, CarrierUp = carrierUp };

	/// <summary>Sets whether the link partner of an interface is up (the Linux peer's <c>ip link set eth1 down</c>).</summary>
	/// <param name="name">The interface name.</param>
	/// <param name="carrierUp">Whether the link is up.</param>
	public void SetCarrier(string name, bool carrierUp) => _ports[name].CarrierUp = carrierUp;

	/// <summary>Gets whether an interface is administratively enabled in the running configuration.</summary>
	/// <param name="name">The interface name.</param>
	/// <returns><see langword="true"/> when it is enabled.</returns>
	public bool IsAdminEnabled(string name) => _ports[name].AdminEnabled;

	/// <summary>Puts uncommitted lines into the candidate that a session enters next, as an earlier visit of that candidate that was not discarded.</summary>
	/// <param name="lines">The lines.</param>
	public void SeedCandidate(params IEnumerable<string> lines) => _seeded.AddRange(lines);

	/// <summary>Leaves a candidate that holds lines and that no session is on, as a client that ended without a commit or a discard.</summary>
	/// <param name="name">The name of the candidate.</param>
	/// <param name="lines">The lines.</param>
	public void LeaveCandidate(string name, params IEnumerable<string> lines) => _candidates[name] = [.. lines];

	/// <summary>Gets the uncommitted lines of one candidate.</summary>
	/// <param name="name">The name of the candidate.</param>
	/// <returns>The lines; empty when the router holds no candidate of that name.</returns>
	public IReadOnlyList<string> LinesOf(string name) => _candidates.TryGetValue(name, out List<string>? lines) ? lines : [];

	/// <summary>Ends the session that wrote last as a lost connection does: no command runs, and its candidate stays when it holds lines.</summary>
	public void Disconnect() => End(_shell);

	/// <summary>Takes the names that a driver gave its candidates out of the entry commands, so that the writes of a session can be compared as text.</summary>
	/// <param name="writes">The writes of a session.</param>
	/// <returns>The writes, with <c>enter candidate private name &lt;name&gt;</c> read as <c>enter candidate private</c>.</returns>
	public static IReadOnlyList<string> WithoutCandidateNames(IEnumerable<string> writes) =>
		[.. writes.Select(static write => write.StartsWith(ENTER_NAMED, StringComparison.Ordinal) ? ENTER + "\n" : write)];

	/// <summary>Creates a transport that plays this device for one SSH session.</summary>
	/// <param name="time">The fake clock.</param>
	/// <returns>A transport positioned at the login banner and the first prompt.</returns>
	public ScriptedDeviceTransport Attach(ManualTimeProvider time)
	{
		ArgumentNullException.ThrowIfNull(time);

		Shell shell = new() { Id = ++_sessions };
		_shell = shell;
		_shells.Add(shell);
		ScriptedDeviceTransport transport = new(time, PromptLine)
		{
			Responder = data =>
			{
				_shell = shell;
				return Respond(data);
			},
		};
		shell.Close = transport.Close;
		transport.Emit(Localize(NokiaSrlCaptures.Initial));
		return transport;
	}

	private static IReadOnlyList<ScriptChunk> Say(string text) => [new ScriptChunk(text)];

	private string Context()
	{
		string flags = (_unsaved ? "+" : string.Empty) + (InConfig && LinesOf(_shell.Candidate!).Count > 0 ? "*" : string.Empty);
		string mode = InConfig ? $"candidate private {_shell.Candidate}" : "running";
		return $"--{{ {(flags.Length > 0 ? flags + " " : string.Empty)}{mode} }}--[  ]--";
	}

	// A capture with this script's host name, user and context line.
	private string Localize(string capture) =>
		capture.Replace("A:admin@n1", $"A:{User}@{Hostname}", StringComparison.Ordinal).Replace("--{ running }--[  ]--", Context(), StringComparison.Ordinal);

	private IReadOnlyList<ScriptChunk> Respond(string data)
	{
		string line = data.TrimEnd('\r', '\n');
		return _shell.PlainEngine ? RespondPlain(line) : RespondRedrawing(line);
	}

	// Before "environment cli-engine type basic" the device redraws its prompt with cursor movements.
	private IReadOnlyList<ScriptChunk> RespondRedrawing(string line)
	{
		switch (line)
		{
			case "environment complete-on-space false":
				return Say(Localize(NokiaSrlCaptures.CompleteOnSpaceReply));

			case "environment cli-engine type basic":
				_shell.PlainEngine = true;
				return Say(Localize(NokiaSrlCaptures.BasicEngineReply));

			default:
				// An Enter key: the prompt is redrawn (the preparation sends nothing else before the plain engine).
				return Say("\r\r\n\u001b[0m" + Context() + "\u001b[0m\r\r\n\u001b[0m" + PromptLine.TrimEnd() + "\u001b[11D\u001b[12C\u001b[?7h\u001b[0m\u001b[?12l\u001b[?25h");
		}
	}

	private IReadOnlyList<ScriptChunk> RespondPlain(string line)
	{
		if (line.Length == 0)
		{
			return Say("\r\n" + Block());
		}

		if (line == ENTER)
		{
			return Enter(line, "private-" + User);
		}

		if (line.StartsWith(ENTER_NAMED, StringComparison.Ordinal))
		{
			return Enter(line, line[ENTER_NAMED.Length..]);
		}

		if (line.StartsWith("tools system configuration candidate ", StringComparison.Ordinal) && line.EndsWith(" clear", StringComparison.Ordinal))
		{
			return Clear(line, line["tools system configuration candidate ".Length..^" clear".Length]);
		}

		switch (line)
		{
			case "enter running":
				Leave(_shell);
				return Reply(line);

			case "info from state / system configuration candidate *":
				return Reply(line, _candidates.Keys.SelectMany(name => new[] { $"    candidate {name} {{", "        type private", $"        username {User}", "    }" }));

			case "info from state / system configuration session *":
				return Reply(line, _shells.Where(static shell => shell.Candidate is not null).SelectMany(shell => new[] { $"    session {shell.Id} {{", "        type private", $"        name {shell.Candidate}", $"        username {User}", "    }" }));

			case "exit":
				// Captured: inside a candidate with changes it does nothing.
				return Reply(line);

			case "quit":
				_shell.LoggedOut = true;
				End(_shell);
				_shell.Close?.Invoke();
				return Say(line + "\r\n");

			case "save startup":
				return SaveStartup(line);

			case "commit stay" when InConfig:
				return Commit(line);

			case "discard stay" when InConfig:
				DiscardCount++;
				_candidates[_shell.Candidate!].Clear();
				return Reply(line, "All changes have been discarded. Starting new transaction.");
		}

		if (InConfig && (line.StartsWith("set / ", StringComparison.Ordinal) || line.StartsWith("delete / ", StringComparison.Ordinal)))
		{
			if (RejectedConfig.Contains(line))
			{
				string[] words = line.Split(' ');
				return Reply(line, $"Parsing error: Unknown token '{(words.Length > 2 ? words[2] : words[^1])}'. Options are {PARSING_OPTIONS}");
			}

			_candidates[_shell.Candidate!].Add(line);
			return Reply(line);
		}

		if (ShowOutputs.TryGetValue(line, out string[]? output))
		{
			return Reply(line, output);
		}

		if (line.StartsWith("show interface ", StringComparison.Ordinal))
		{
			return ShowInterface(line, line["show interface ".Length..]);
		}

		if (line.StartsWith("info from state interface ", StringComparison.Ordinal))
		{
			return InfoStateInterface(line, line["info from state interface ".Length..]);
		}

		if (line == "show system lldp neighbor")
		{
			return Say(Localize(NokiaSrlCaptures.LldpNeighborEmpty));
		}

		string token = line.Split(' ')[0];
		return Reply(line, $"Parsing error: Unknown token '{token}'. Options are {PARSING_OPTIONS}");
	}

	private string Block() => "\r\n" + Context() + "\r\n" + PromptLine;

	private IReadOnlyList<ScriptChunk> Reply(string line, params IEnumerable<string> body) =>
		Say(line + "\r\n" + string.Concat(body.Select(static text => text + "\r\n")) + Block());

	private IReadOnlyList<ScriptChunk> Enter(string line, string name)
	{
		if (!_candidates.TryGetValue(name, out List<string>? lines))
		{
			if (_candidates.Count >= MaxCandidates)
			{
				return Reply(line, $"Error: Reached maximum of {MaxCandidates} configuration candidates");
			}

			_candidates.Add(name, lines = []);
		}

		lines.AddRange(_seeded);
		_seeded.Clear();
		bool leftovers = lines.Count > 0;
		_shell.Candidate = name;
		return leftovers ? Reply(line, "Candidate '" + name + "' is not empty") : Reply(line);
	}

	private IReadOnlyList<ScriptChunk> Clear(string line, string name)
	{
		_ = _candidates.Remove(name);
		return Reply(line, $"/system/configuration/candidate[name={name}]:", $"    Cleared candidate '{name}'", string.Empty);
	}

	// A candidate without lines is gone when the last session leaves it.
	private void Leave(Shell shell)
	{
		if (shell.Candidate is not { } name)
		{
			return;
		}

		shell.Candidate = null;
		if (LinesOf(name).Count == 0 && !_shells.Exists(other => other.Candidate == name))
		{
			_ = _candidates.Remove(name);
		}
	}

	private void End(Shell shell)
	{
		Leave(shell);
		_ = _shells.Remove(shell);
	}

	private IReadOnlyList<ScriptChunk> Commit(string line)
	{
		if (FailCommits)
		{
			return Reply(line, "Error in /network-instance[name=default]/interface[name=ethernet-1/1.0]:", "    subinterface ethernet-1/1.0 not found", "Error: Commit failed");
		}

		_commits.Add(line);
		List<string> staged = _candidates[_shell.Candidate!];
		if (staged.Count == 0)
		{
			return Reply(line, "Nothing to commit. Starting new transaction.");
		}

		foreach (string candidate in staged)
		{
			string[] words = candidate.Split(' ');
			if (words.Length == 6 && words[0] == "set" && words[2] == "interface" && words[4] == "admin-state" && _ports.TryGetValue(words[3], out Port? port))
			{
				port.AdminEnabled = words[5] == "enable";
			}
		}

		_running.AddRange(staged);
		staged.Clear();
		_unsaved = true;
		return Reply(line, "All changes have been committed. Starting new transaction.");
	}

	private IReadOnlyList<ScriptChunk> SaveStartup(string line)
	{
		if (FailSave)
		{
			return Reply(line, "Error: Failed to write the startup configuration");
		}

		SaveCount++;
		_unsaved = false;
		return Reply(line, "/system:", "    Saved current running configuration as initial (startup) configuration '/etc/opt/srlinux/config.json'", string.Empty);
	}

	private IReadOnlyList<ScriptChunk> ShowInterface(string line, string argument)
	{
		string equals = NokiaSrlCaptures.EqualsRule;
		string dash = NokiaSrlCaptures.DashRule;
		bool detail = argument.EndsWith(" detail", StringComparison.Ordinal);
		string name = detail ? argument[..^" detail".Length] : argument;

		if (name == "mgmt0")
		{
			return Reply(line, equals, "mgmt0 is up, speed 1G, type None", "  mgmt0.0 is up", dash, equals);
		}

		if (!_ports.TryGetValue(name, out Port? port))
		{
			// A port that does not exist: two rule lines and nothing between them.
			return Reply(line, equals, equals);
		}

		string header = detail
			? $"Interface: {name}"
			: port.AdminEnabled ? (port.CarrierUp ? $"{name} is up, speed 25G, type None" : $"{name} is down, reason lower-layer-down") : $"{name} is down, reason port-admin-disabled";
		if (detail)
		{
			return Reply(line, equals, header, dash, $"  Oper state          : {OperState(port)}", $"  Down reason         : {DownReason(port)}", dash, equals);
		}

		return Reply(line, equals, header, dash, equals);
	}

	private IReadOnlyList<ScriptChunk> InfoStateInterface(string line, string argument)
	{
		string[] words = argument.Split(' ');
		if (!_ports.TryGetValue(words[0], out Port? port))
		{
			// A port that does not exist: nothing at all.
			return Reply(line);
		}

		List<string> all = [$"    admin-state {(port.AdminEnabled ? "enable" : "disable")}", $"    oper-state {OperState(port)}"];
		if (!port.AdminEnabled || !port.CarrierUp)
		{
			all.Add($"    oper-down-reason {DownReason(port)}");
		}

		// With a leaf name after the interface, only that leaf.
		return Reply(line, words.Length == 1 ? [.. all] : [.. all.Where(text => text.TrimStart().StartsWith(words[1], StringComparison.Ordinal))]);
	}

	private static string OperState(Port port) => port.AdminEnabled && port.CarrierUp ? "up" : "down";

	private static string DownReason(Port port) => !port.AdminEnabled ? "port-admin-disabled" : port.CarrierUp ? "N/A" : "lower-layer-down";

	private sealed class Shell
	{
		public int Id { get; init; }

		public bool PlainEngine { get; set; }

		public string? Candidate { get; set; }

		public bool LoggedOut { get; set; }

		public Action? Close { get; set; }
	}

	private sealed class Port
	{
		public bool AdminEnabled { get; set; }

		public bool CarrierUp { get; set; }
	}
}
