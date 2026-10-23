// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// A small Juniper Junos CLI simulator for <see cref="ScriptedDeviceTransport"/>: a login shell (or a plain CLI), the
/// operational CLI, configuration mode with a candidate configuration and the <c>[edit]</c> context line, the
/// <c>Exit with uncommitted changes</c> question, every commit variant (<c>check</c>, <c>confirmed</c>,
/// <c>comment</c>, <c>and-quit</c>), and the two commands that read and discard the candidate (<c>show | compare</c> and
/// <c>rollback 0</c>).
/// </summary>
/// <remarks>
/// <para>
/// Transcripts follow what the Junos driver expects: every command is echoed with <c>\r\n</c>, output lines end with
/// <c>\r\n</c>, and the prompt follows without a trailing newline. CLI prompts look like <c>user@host&gt; </c>, configuration
/// prompts like <c>[edit]</c> on its own line followed by <c>user@host# </c> (with the trailing space that Junos prints).
/// A confirmed commit prints the <c># commit confirmed will be rolled back</c> message line that makes a bare <c>#</c>
/// unreliable as a configuration mode marker.
/// </para>
/// <para>
/// The candidate is shared like on a real device: the lines a user left pending (<see cref="Pending"/>, <see cref="SeedPending"/>) are in the candidate of the next
/// <c>configure</c>. <c>show | compare</c> prints nothing when the candidate is empty and the lines with a <c>+</c> otherwise; <c>rollback 0</c> empties it. The two commands
/// are what the driver assumes for a discard; they are <b>not verified against a real device</b>, so the transcript is an assumption, not a recording.
/// </para>
/// </remarks>
/// <param name="hostname">The device host name.</param>
/// <param name="user">The login user.</param>
/// <param name="startInShell">Whether the login lands in the shell instead of the CLI.</param>
/// <param name="shellPrompt">The login shell prompt, for example <c>root@host:RE:0% </c> or a bare <c>% </c>; defaults to the root prompt.</param>
internal sealed partial class JunosScript(string hostname = "junos1", string user = "netops", bool startInShell = false, string? shellPrompt = null)
{
	private const string INVALID_COMMAND = "unknown command.\r\n";

	private readonly List<string> _candidate = [];

	private readonly List<string> _running = [];

	private readonly List<string> _commits = [];

	private readonly List<string> _pending = [];

	private readonly List<string> _rollbacks = [];

	private Action? _close;

	private Mode _mode = startInShell ? Mode.LoginShell : Mode.Cli;

	private bool _awaitingExitAnswer;

	private string _context = string.Empty;

	private enum Mode
	{
		Cli,
		Config,
		LoginShell,
		StartedShell,
	}

	/// <summary>Gets or sets the host name (a commit of <c>set system host-name</c> changes it).</summary>
	public string Hostname { get; set; } = hostname;

	/// <summary>Gets the login user.</summary>
	public string User { get; } = user;

	/// <summary>Gets the login shell prompt.</summary>
	public string ShellPrompt { get; } = shellPrompt ?? $"root@{hostname}:RE:0% ";

	/// <summary>Gets whether the session is in configuration mode.</summary>
	public bool InConfig => _mode == Mode.Config;

	/// <summary>Gets whether the session is in a shell (login shell or <c>start shell sh</c>).</summary>
	public bool InShell => _mode is Mode.LoginShell or Mode.StartedShell;

	/// <summary>Gets whether the user logged out (the channel is closed).</summary>
	public bool LoggedOut { get; private set; }

	/// <summary>Gets or sets whether commits fail with a check-out error.</summary>
	public bool FailCommits { get; set; }

	/// <summary>Gets or sets whether <c>configure</c> reports another user editing the configuration.</summary>
	public bool OtherUserEditing { get; set; }

	/// <summary>Gets the canned output of <c>show</c> commands, keyed by the full command.</summary>
	public Dictionary<string, string[]> ShowOutputs { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the configuration lines that were made and not yet committed.</summary>
	public IReadOnlyList<string> Candidate => _candidate;

	/// <summary>Gets the committed configuration lines.</summary>
	public IReadOnlyList<string> Running => _running;

	/// <summary>Gets the commit commands the device executed, in order.</summary>
	public IReadOnlyList<string> Commits => _commits;

	/// <summary>Gets the configuration lines the device keeps pending after the user left configuration mode with uncommitted changes.</summary>
	public IReadOnlyList<string> Pending => _pending;

	/// <summary>Gets the configuration commands the device rejects with a syntax error.</summary>
	public HashSet<string> RejectedConfig { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the <c>rollback</c> commands the device executed, in order.</summary>
	public IReadOnlyList<string> Rollbacks => _rollbacks;

	/// <summary>Gets how many times <c>show | compare</c> was answered.</summary>
	public int CompareCount { get; private set; }

	/// <summary>Gets or sets whether <c>rollback 0</c> is rejected with a syntax error and leaves the candidate as it is.</summary>
	public bool RejectRollback { get; set; }

	/// <summary>Gets or sets whether <c>show | compare</c> is rejected with a syntax error.</summary>
	public bool RejectCompare { get; set; }

	/// <summary>Leaves lines pending in the shared candidate, as another administrator's session that left with uncommitted changes did.</summary>
	/// <param name="lines">The configuration lines.</param>
	public void SeedPending(params IEnumerable<string> lines) => _pending.AddRange(lines);

	/// <summary>Gets the current prompt.</summary>
	public string Prompt => _mode switch
	{
		Mode.LoginShell => ShellPrompt,
		Mode.StartedShell => "$ ",
		Mode.Config => $"[edit{_context}]\r\n{User}@{Hostname}# ",
		_ => $"{User}@{Hostname}> ",
	};

	/// <summary>Creates a transport that plays this device.</summary>
	/// <param name="time">The fake clock.</param>
	/// <returns>A transport positioned at the login banner and prompt.</returns>
	public ScriptedDeviceTransport Attach(ManualTimeProvider time)
	{
		ArgumentNullException.ThrowIfNull(time);

		ScriptedDeviceTransport transport = new(time, Prompt)
		{
			Responder = Respond,
		};
		_close = transport.Close;
		transport.Emit("\r\n" + Prompt);
		return transport;
	}

	private static IReadOnlyList<ScriptChunk> Say(string text) => [new ScriptChunk(text)];

	private IReadOnlyList<ScriptChunk> Respond(string data)
	{
		string line = data.TrimEnd('\r', '\n');
		string echo = line + "\r\n";

		if (_awaitingExitAnswer)
		{
			return RespondToExitQuestion(line, echo);
		}

		if (line.Length == 0)
		{
			return Say("\r\n" + Prompt);
		}

		return _mode switch
		{
			Mode.LoginShell or Mode.StartedShell => RespondInShell(line, echo),
			Mode.Config => RespondInConfig(line, echo),
			_ => RespondInCli(line, echo),
		};
	}

	private IReadOnlyList<ScriptChunk> RespondInShell(string line, string echo)
	{
		switch (line)
		{
			case "cli" when _mode == Mode.LoginShell:
				_mode = Mode.Cli;
				return Say(echo + Prompt);

			case "exit" when _mode == Mode.StartedShell:
				_mode = Mode.Cli;
				return Say(echo + Prompt);

			case "exit":
				return LogOut(echo);

			default:
				return Say(echo + "sh: " + line + ": command not found\r\n" + Prompt);
		}
	}

	private IReadOnlyList<ScriptChunk> RespondInCli(string line, string echo)
	{
		switch (line)
		{
			case "set cli screen-length 0":
				return Say(echo + "Screen length set to 0\r\n\r\n" + Prompt);

			case "set cli complete-on-space off":
				return Say(echo + "Disabling complete-on-space\r\n\r\n" + Prompt);

			case "set cli screen-width 511":
				return Say(echo + "Screen width set to 511\r\n\r\n" + Prompt);

			case "configure":
				_mode = Mode.Config;
				_context = string.Empty;
				_candidate.AddRange(_pending);
				_pending.Clear();
				string editors = OtherUserEditing ? "Users currently editing the configuration:\r\n  admin (pid 4321) on since 2025-01-01 00:00:00 UTC\r\n" : string.Empty;
				return Say(echo + editors + "Entering configuration mode\r\n\r\n" + Prompt);

			case "start shell sh":
				_mode = Mode.StartedShell;
				return Say(echo + Prompt);

			case "exit":
				return LogOut(echo);

			default:
				if (ShowOutputs.TryGetValue(line, out string[]? output))
				{
					return Say(echo + string.Concat(output.Select(static text => text + "\r\n")) + Prompt);
				}

				return Say(echo + INVALID_COMMAND + "\r\n" + Prompt);
		}
	}

	private IReadOnlyList<ScriptChunk> RespondInConfig(string line, string echo)
	{
		if (line == "exit configuration-mode" || (line == "exit" && _context.Length == 0))
		{
			if (_candidate.Count > 0)
			{
				_awaitingExitAnswer = true;
				return Say(echo + "Exit with uncommitted changes? [yes,no] (yes) ");
			}

			return LeaveConfig(echo);
		}

		if (line == "show | compare")
		{
			CompareCount++;
			if (RejectCompare)
			{
				return Say(echo + "syntax error.\r\n\r\n" + Prompt);
			}

			return Say(_candidate.Count == 0
				? echo + "\r\n" + Prompt
				: echo + "[edit]\r\n" + string.Concat(_candidate.Select(static entry => "+  " + entry + "\r\n")) + "\r\n" + Prompt);
		}

		if (line.StartsWith("rollback ", StringComparison.Ordinal))
		{
			_rollbacks.Add(line);
			if (RejectRollback)
			{
				return Say(echo + "syntax error.\r\n\r\n" + Prompt);
			}

			_candidate.Clear();
			return Say(echo + "load complete\r\n\r\n" + Prompt);
		}

		Match commit = CommitRegex().Match(line);
		if (commit.Success)
		{
			return StartCommit(line, echo, commit);
		}

		if (line == "exit")
		{
			_context = string.Empty;
			return Say(echo + "\r\n" + Prompt);
		}

		if (RejectedConfig.Contains(line))
		{
			return Say(echo + "syntax error.\r\n\r\n" + Prompt);
		}

		if (line.StartsWith("edit ", StringComparison.Ordinal))
		{
			_context = " " + line["edit ".Length..];
			return Say(echo + "\r\n" + Prompt);
		}

		_candidate.Add(line);
		return Say(echo + "\r\n" + Prompt);
	}

	private IReadOnlyList<ScriptChunk> RespondToExitQuestion(string line, string echo)
	{
		_awaitingExitAnswer = false;
		if (string.Equals(line, "yes", StringComparison.Ordinal))
		{
			// The uncommitted candidate stays pending and inactive.
			_pending.AddRange(_candidate);
			_candidate.Clear();
			return LeaveConfig(echo);
		}

		return Say(echo + "\r\n" + Prompt);
	}

	private IReadOnlyList<ScriptChunk> LeaveConfig(string echo)
	{
		_mode = Mode.Cli;
		_context = string.Empty;
		return Say(echo + "Exiting configuration mode\r\n\r\n" + Prompt);
	}

	private IReadOnlyList<ScriptChunk> StartCommit(string line, string echo, Match commit)
	{
		if (FailCommits && !commit.Groups["check"].Success)
		{
			return Say(echo + "error: configuration check-out failed: (missing mandatory statement)\r\n\r\n" + Prompt);
		}

		if (commit.Groups["check"].Success)
		{
			return Say(echo + "configuration check succeeds\r\n\r\n" + Prompt);
		}

		_commits.Add(line);
		_running.AddRange(_candidate);
		string? renamed = _candidate.FirstOrDefault(static entry => entry.StartsWith("set system host-name ", StringComparison.Ordinal));
		_candidate.Clear();
		if (renamed is not null)
		{
			Hostname = renamed["set system host-name ".Length..];
		}

		string confirmed = commit.Groups["confirmed"].Success
			? $"commit confirmed will be automatically rolled back in {(commit.Groups["delay"].Success ? commit.Groups["delay"].Value : "10")} minutes unless confirmed\r\ncommit complete\r\n\r\n# commit confirmed will be rolled back in {(commit.Groups["delay"].Success ? commit.Groups["delay"].Value : "10")} minutes\r\n\r\n"
			: "commit complete\r\n\r\n";
		if (commit.Groups["quit"].Success)
		{
			_mode = Mode.Cli;
			return Say(echo + "commit complete\r\nExiting configuration mode\r\n\r\n" + Prompt);
		}

		return Say(echo + confirmed + Prompt);
	}

	private IReadOnlyList<ScriptChunk> LogOut(string echo)
	{
		LoggedOut = true;
		_close?.Invoke();
		return Say(echo);
	}

	[GeneratedRegex("^commit(?: (?<check>check)| (?<confirmed>confirmed)(?: (?<delay>\\d+))?)?(?: comment \"[^\"]*\")?(?<quit> and-quit)?$", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex CommitRegex();
}
