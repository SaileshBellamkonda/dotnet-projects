// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// A small Huawei VRP CLI simulator for <see cref="ScriptedDeviceTransport"/>: user view and system view with sub-views,
/// <c>screen-length 0 temporary</c>, <c>save</c> with its confirmation (in both wordings), and for VRPv8 a candidate
/// configuration with <c>commit</c>.
/// </summary>
/// <remarks>
/// <para>
/// The script plays the documented Huawei VRP dialogue: every command is echoed with <c>\r\n</c>, output lines end with
/// <c>\r\n</c>, and the prompt follows without a trailing newline. Prompts look like <c>&lt;HUAWEI&gt;</c> (user view) and
/// <c>[HUAWEI]</c> (system view); VRPv8 prints <c>[~HUAWEI]</c> and <c>[*HUAWEI]</c> (uncommitted changes).
/// </para>
/// </remarks>
internal sealed class HuaweiScript
{
	/// <summary>The line a VRPv8 device prints when it refuses a commit: a generic error line, with the reason in free words.</summary>
	private const string COMMIT_REFUSAL_LINE = "Error: The commit was refused.\r\n";

	private readonly List<string> _candidate = [];

	private readonly List<string> _running = [];

	private readonly List<string> _commits = [];

	private Action? _close;

	private Stage _stage;

	private string? _subView;

	private enum Stage
	{
		TelnetUsername,
		TelnetPassword,
		Ready,
		SaveConfirmation,
		ExitQuestion,
	}

	/// <summary>Initializes a new instance of the <see cref="HuaweiScript"/> class.</summary>
	/// <param name="hostname">The device system name.</param>
	/// <param name="vrpv8">Whether the device is a VRPv8 device with a candidate configuration and <c>commit</c>.</param>
	/// <param name="telnetLogin">
	/// Whether the transport starts with a Telnet-style user name/password exchange (the Telnet login reads a fresh user-name question;
	/// over SSH the user is already authenticated at the transport level).
	/// </param>
	public HuaweiScript(string hostname = "HUAWEI", bool vrpv8 = false, bool telnetLogin = false)
	{
		Hostname = hostname;
		Vrpv8 = vrpv8;
		_stage = telnetLogin ? Stage.TelnetUsername : Stage.Ready;
	}

	/// <summary>Gets the system name.</summary>
	public string Hostname { get; private set; }

	/// <summary>Gets whether the device is a VRPv8 device.</summary>
	public bool Vrpv8 { get; }

	/// <summary>Gets whether the session is in system view (or a sub-view).</summary>
	public bool InSystemView { get; private set; }

	/// <summary>Gets whether the user logged out (the channel is closed).</summary>
	public bool LoggedOut { get; private set; }

	/// <summary>Gets how many times the configuration was saved.</summary>
	public int SaveCount { get; private set; }

	/// <summary>Gets or sets whether <c>save</c> asks for confirmation.</summary>
	public bool ConfirmOnSave { get; set; } = true;

	/// <summary>Gets or sets whether the confirmation is worded <c>Are you sure to continue?[Y/N]</c> (older VRP) instead of <c>Continue? [Y/N]</c>.</summary>
	public bool LegacySaveWording { get; set; }

	/// <summary>Gets or sets whether <c>return</c> with uncommitted lines asks in the wording of the NE series instead of that of the CE series.</summary>
	public bool ShortExitQuestion { get; set; }

	/// <summary>Gets or sets whether a VRPv8 device takes a commit line without committing and without a word, so that the candidate stays.</summary>
	public bool IgnoreCommits { get; set; }

	/// <summary>Gets or sets whether a VRPv8 device refuses every commit with a line that starts with <c>Error:</c>.</summary>
	public bool FailCommits { get; set; }

	/// <summary>Gets or sets the prefix of every prompt on hot-standby firewalls (<c>HRP_M</c> or <c>HRP_S</c>).</summary>
	public string HaPrefix { get; set; } = string.Empty;

	/// <summary>Gets the canned output of <c>display</c> commands, keyed by the full command.</summary>
	public Dictionary<string, string[]> ShowOutputs { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the configuration lines that were made and not yet committed (VRPv8).</summary>
	public IReadOnlyList<string> Candidate => _candidate;

	/// <summary>Gets the committed configuration lines (VRPv8).</summary>
	public IReadOnlyList<string> Running => _running;

	/// <summary>Gets the commit commands the device executed, in order.</summary>
	public IReadOnlyList<string> Commits => _commits;

	/// <summary>Gets the configuration lines the device accepted, in order (VRPv5: applied at once).</summary>
	public List<string> AppliedConfig { get; } = [];

	/// <summary>Gets the configuration commands the device rejects with an unrecognized-command error.</summary>
	public HashSet<string> RejectedConfig { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the current prompt.</summary>
	public string Prompt
	{
		get
		{
			string prompt;
			if (!InSystemView)
			{
				prompt = $"<{Hostname}>";
			}
			else
			{
				string marker = Vrpv8 ? (_candidate.Count > 0 ? "*" : "~") : string.Empty;
				prompt = _subView is null ? $"[{marker}{Hostname}]" : $"[{marker}{Hostname}-{_subView}]";
			}

			return HaPrefix + prompt;
		}
	}

	/// <summary>Creates a transport that plays this device.</summary>
	/// <param name="time">The fake clock.</param>
	/// <returns>A transport positioned at the user-name question or the prompt.</returns>
	public ScriptedDeviceTransport Attach(ManualTimeProvider time)
	{
		ArgumentNullException.ThrowIfNull(time);

		ScriptedDeviceTransport transport = new(time, Prompt)
		{
			Responder = Respond,
		};
		_close = transport.Close;
		transport.Emit(_stage == Stage.TelnetUsername ? "\r\nUsername: " : "\r\n" + Prompt);
		return transport;
	}

	private static IReadOnlyList<ScriptChunk> Say(string text) => [new ScriptChunk(text)];

	private IReadOnlyList<ScriptChunk> Respond(string data)
	{
		string line = data.TrimEnd('\r', '\n');
		string echo = line + "\r\n";

		if (_stage == Stage.TelnetUsername)
		{
			_stage = Stage.TelnetPassword;
			return Say("Password: ");
		}

		if (_stage == Stage.TelnetPassword)
		{
			_stage = Stage.Ready;
			return Say("\r\n" + Prompt);
		}

		if (_stage == Stage.SaveConfirmation)
		{
			return RespondToSaveQuestion(line, echo);
		}

		if (_stage == Stage.ExitQuestion)
		{
			return RespondToExitQuestion(line, echo);
		}

		if (line.Length == 0)
		{
			return Say("\r\n" + Prompt);
		}

		return InSystemView ? RespondInSystemView(line, echo) : RespondInUserView(line, echo);
	}

	private IReadOnlyList<ScriptChunk> RespondToSaveQuestion(string line, string echo)
	{
		_stage = Stage.Ready;
		if (string.Equals(line, "y", StringComparison.OrdinalIgnoreCase))
		{
			SaveCount++;
			return Say(echo + SaveSuccessText() + Prompt);
		}

		return Say(echo + "\r\n" + Prompt);
	}

	private IReadOnlyList<ScriptChunk> RespondToExitQuestion(string line, string echo)
	{
		_stage = Stage.Ready;
		if (!string.Equals(line, "c", StringComparison.OrdinalIgnoreCase))
		{
			if (string.Equals(line, "y", StringComparison.OrdinalIgnoreCase))
			{
				_running.AddRange(_candidate);
			}

			_candidate.Clear();
			InSystemView = false;
			_subView = null;
		}

		return Say(echo + Prompt);
	}

	private IReadOnlyList<ScriptChunk> RespondInUserView(string line, string echo)
	{
		switch (line)
		{
			case "screen-length 0 temporary":
				return Say(echo + "Info: The configuration takes effect on the current user terminal interface only.\r\n" + Prompt);

			case "system-view":
				InSystemView = true;
				return Say(echo + "Enter system view, return user view with Ctrl+Z.\r\n" + Prompt);

			case "save":
				return Save(echo);

			case "quit":
				LoggedOut = true;
				_close?.Invoke();
				return Say(echo);

			default:
				if (ShowOutputs.TryGetValue(line, out string[]? output))
				{
					return Say(echo + string.Concat(output.Select(static text => text + "\r\n")) + Prompt);
				}

				return Say(echo + "                     ^\r\nError: Unrecognized command found at '^' position.\r\n" + Prompt);
		}
	}

	private IReadOnlyList<ScriptChunk> RespondInSystemView(string line, string echo)
	{
		switch (line)
		{
			case "return" when _candidate.Count > 0:
				_stage = Stage.ExitQuestion;
				return Say(echo + (ShortExitQuestion
					? "Warning: Uncommitted configurations found, commit them before exiting? [Y(yes)/N(no)/C(cancel)]:"
					: "Warning: Uncommitted configurations found. Are you sure to commit them before exiting? [Y(yes)/N(no)/C(cancel)]:"));

			case "return":
				InSystemView = false;
				_subView = null;
				return Say(echo + Prompt);

			case "quit":
				if (_subView is null)
				{
					InSystemView = false;
				}

				_subView = null;
				return Say(echo + Prompt);

			case "save":
				return Save(echo);

			case "commit" when Vrpv8 && IgnoreCommits:
				return Say(echo + Prompt);

			case "commit" when Vrpv8:
				if (FailCommits)
				{
					return Say(echo + COMMIT_REFUSAL_LINE + Prompt);
				}

				_commits.Add(line);
				_running.AddRange(_candidate);
				_candidate.Clear();
				return Say(echo + Prompt);
		}

		if (line.StartsWith("commit comment ", StringComparison.Ordinal) && Vrpv8)
		{
			return Say(echo + "                     ^\r\nError: Too many parameters found at '^' position.\r\n" + Prompt);
		}

		if (line.StartsWith("commit description ", StringComparison.Ordinal) && Vrpv8)
		{
			if (FailCommits)
			{
				return Say(echo + COMMIT_REFUSAL_LINE + Prompt);
			}

			_commits.Add(line);
			_running.AddRange(_candidate);
			_candidate.Clear();
			return Say(echo + Prompt);
		}

		if (RejectedConfig.Contains(line))
		{
			return Say(echo + "                     ^\r\nError: Unrecognized command found at '^' position.\r\n" + Prompt);
		}

		if (line.StartsWith("sysname ", StringComparison.Ordinal))
		{
			Hostname = line["sysname ".Length..];
		}
		else if (line.StartsWith("interface ", StringComparison.Ordinal))
		{
			_subView = line["interface ".Length..];
		}

		AppliedConfig.Add(line);
		if (Vrpv8)
		{
			_candidate.Add(line);
		}

		return Say(echo + Prompt);
	}

	private IReadOnlyList<ScriptChunk> Save(string echo)
	{
		if (!ConfirmOnSave)
		{
			SaveCount++;
			return Say(echo + SaveSuccessText() + Prompt);
		}

		_stage = Stage.SaveConfirmation;
		return Say(echo + (LegacySaveWording ? "Are you sure to continue?[Y/N]:" : "Continue? [Y/N]:"));
	}

	private string SaveSuccessText() => LegacySaveWording
		? "\r\nThe configuration file was saved.\r\n"
		: "\r\nInfo: The running configuration was saved.\r\n";
}
