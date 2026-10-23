// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// A small Cisco IOS-XR CLI simulator for <see cref="ScriptedDeviceTransport"/>: an exec mode that is always privileged,
/// an admin exec mode, configuration mode with a candidate configuration, the commit dialog (large-configuration
/// confirmation, replace confirmation, commits from other sessions, failed commits), and the uncommitted-changes question
/// when leaving configuration mode. A commit that follows a trial commit confirms it, and says so below the time line.
/// </summary>
/// <remarks>
/// <para>
/// The script plays the documented IOS-XR dialogue: every command is echoed with <c>\r\n</c>, output lines end with
/// <c>\r\n</c>, and the prompt follows without a trailing newline. Prompts look like <c>RP/0/RP0/CPU0:router#</c>; the
/// host name is never abbreviated, in configuration mode either.
/// </para>
/// <para>
/// Changes made in configuration mode are candidate configuration until committed. Leaving configuration mode with
/// candidate changes asks <c>Uncommitted changes found, commit them before exiting(yes/no/cancel)? [cancel]:</c>.
/// </para>
/// </remarks>
/// <param name="hostname">The device host name.</param>
internal sealed partial class XrScript(string hostname = "router")
{
	private const string LOCATION = "RP/0/RP0/CPU0:";

	private const string TIMESTAMP = "Mon Jan  1 00:00:00.000 UTC";

	private readonly List<string> _candidate = [];

	private readonly List<string> _running = [];

	private readonly List<string> _commits = [];

	private Action? _close;

	private string? _subMode;

	private Pending _pending;

	private string _pendingCommit = string.Empty;

	private bool _trialRunning;

	private enum Pending
	{
		None,
		ExitAnswer,
		LargeConfirmation,
		ReplaceConfirmation,
		OtherCommitsAnswer,
	}

	/// <summary>Gets the host name.</summary>
	public string Hostname { get; } = hostname;

	/// <summary>Gets whether the session is in configuration mode.</summary>
	public bool InConfig { get; private set; }

	/// <summary>Gets whether the session is in admin mode.</summary>
	public bool InAdmin { get; private set; }

	/// <summary>Gets whether the user logged out (the channel is closed).</summary>
	public bool LoggedOut { get; private set; }

	/// <summary>Gets or sets whether a commit asks for confirmation because the configuration is large.</summary>
	public bool RequireLargeConfigConfirmation { get; set; }

	/// <summary>Gets or sets whether the next commit reports that other sessions committed in the meantime.</summary>
	public bool OtherCommitsOccurred { get; set; }

	/// <summary>Gets or sets whether commits fail with a pseudo-atomic operation error.</summary>
	public bool FailCommits { get; set; }

	/// <summary>Gets or sets whether every commit line is answered with the parser's invalid-input error (a commit line the device does not understand).</summary>
	public bool RejectCommits { get; set; }

	/// <summary>Gets the canned output of <c>show</c> commands, keyed by the full command.</summary>
	public Dictionary<string, string[]> ShowOutputs { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the configuration lines that were made and not yet committed.</summary>
	public IReadOnlyList<string> Candidate => _candidate;

	/// <summary>Gets the committed configuration lines.</summary>
	public IReadOnlyList<string> Running => _running;

	/// <summary>Gets the commit commands the device executed, in order.</summary>
	public IReadOnlyList<string> Commits => _commits;

	/// <summary>Gets the configuration commands the device rejects with an invalid-input error.</summary>
	public HashSet<string> RejectedConfig { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the current prompt.</summary>
	public string Prompt
	{
		get
		{
			string prefix = LOCATION + Hostname;
			if (InConfig)
			{
				string mode = (InAdmin ? "admin-" : string.Empty) + "config" + (_subMode is null ? string.Empty : "-" + _subMode);
				return $"{prefix}({mode})#";
			}

			return InAdmin ? $"{prefix}(admin)#" : $"{prefix}#";
		}
	}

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
		transport.Emit("\r\n\r\n" + Prompt);
		return transport;
	}

	private static IReadOnlyList<ScriptChunk> Say(string text) => [new ScriptChunk(text)];

	private IReadOnlyList<ScriptChunk> Respond(string data)
	{
		string line = data.TrimEnd('\r', '\n');
		string echo = line + "\r\n";

		if (_pending != Pending.None)
		{
			return RespondToQuestion(line, echo);
		}

		if (line.Length == 0)
		{
			return Say("\r\n" + Prompt);
		}

		if (InConfig)
		{
			return RespondInConfig(line, echo);
		}

		switch (line)
		{
			case "terminal width 511":
			case "terminal length 0":
				return Say(echo + Prompt);

			case "configure":
			case "configure terminal":
				InConfig = true;
				_subMode = null;
				return Say(echo + TIMESTAMP + "\r\n" + Prompt);

			case "admin":
				InAdmin = true;
				return Say(echo + Prompt);

			case "exit":
				if (InAdmin)
				{
					InAdmin = false;
					return Say(echo + Prompt);
				}

				LoggedOut = true;
				_close?.Invoke();
				return Say(echo);

			default:
				if (ShowOutputs.TryGetValue(line, out string[]? output))
				{
					return Say(echo + string.Concat(output.Select(static text => text + "\r\n")) + Prompt);
				}

				return Say(echo + "% Invalid input detected at '^' marker.\r\n" + Prompt);
		}
	}

	private IReadOnlyList<ScriptChunk> RespondInConfig(string line, string echo)
	{
		switch (line)
		{
			case "end":
			case "exit" when _subMode is null:
				if (_candidate.Count > 0)
				{
					_pending = Pending.ExitAnswer;
					return Say(echo + "Uncommitted changes found, commit them before exiting(yes/no/cancel)? [cancel]:");
				}

				InConfig = false;
				_subMode = null;
				return Say(echo + Prompt);

			case "exit":
				_subMode = null;
				return Say(echo + Prompt);
		}

		if (line.StartsWith("commit", StringComparison.Ordinal))
		{
			// A commit line the parser does not understand (an unknown keyword, or a second word after 'label') is invalid input, like on the device.
			return RejectCommits || !CommitRegex().IsMatch(line)
				? Say(echo + "% Invalid input detected at '^' marker.\r\n" + Prompt)
				: StartCommit(line, echo);
		}

		if (RejectedConfig.Contains(line))
		{
			return Say(echo + "% Invalid input detected at '^' marker.\r\n" + Prompt);
		}

		if (line.StartsWith("interface ", StringComparison.Ordinal))
		{
			_subMode = "if";
		}

		_candidate.Add(line);
		return Say(echo + Prompt);
	}

	private IReadOnlyList<ScriptChunk> StartCommit(string line, string echo)
	{
		if (FailCommits)
		{
			// The setup widens the terminal to 511 columns, so the device does not wrap this text.
			return Say(echo + "% Failed to commit one or more configuration items during a pseudo-atomic operation. All changes made have been reverted. Please issue 'show configuration failed [inheritance]' from this session to view the errors\r\n" + Prompt);
		}

		_pendingCommit = line;
		if (OtherCommitsOccurred)
		{
			OtherCommitsOccurred = false;
			_pending = Pending.OtherCommitsAnswer;
			return Say(echo + "One or more commits have occurred from other configuration sessions since this session started or since the last commit was made from this session. You can use the 'show configuration commit changes' command to browse the changes.\r\nDo you wish to proceed with this commit anyway? [no]:");
		}

		if (line.StartsWith("commit replace", StringComparison.Ordinal))
		{
			_pending = Pending.ReplaceConfirmation;
			return Say(echo + "This commit will replace or remove the entire running configuration. This\r\noperation can be service affecting.\r\nProceed? [no]:");
		}

		if (RequireLargeConfigConfirmation)
		{
			_pending = Pending.LargeConfirmation;
			return Say(echo + "This could be a few minutes if your config is large.  Confirm? [y/n][confirm]");
		}

		return Say(echo + FinishCommit());
	}

	private IReadOnlyList<ScriptChunk> RespondToQuestion(string line, string echo)
	{
		Pending pending = _pending;
		_pending = Pending.None;

		switch (pending)
		{
			case Pending.ExitAnswer:
				if (string.Equals(line, "yes", StringComparison.Ordinal))
				{
					_commits.Add("commit (on exit)");
					_running.AddRange(_candidate);
					_candidate.Clear();
				}
				else if (string.Equals(line, "no", StringComparison.Ordinal))
				{
					_candidate.Clear();
				}
				else
				{
					// Cancel: stay in configuration mode.
					return Say(echo + Prompt);
				}

				InConfig = false;
				_subMode = null;
				return Say(echo + Prompt);

			case Pending.LargeConfirmation:
				return line is "y" or "yes" or ""
					? Say(echo + FinishCommit())
					: Say(echo + Prompt);

			case Pending.ReplaceConfirmation:
				return string.Equals(line, "yes", StringComparison.Ordinal)
					? Say(echo + FinishCommit())
					: Say(echo + "% Commit replace aborted.\r\n" + Prompt);

			default:
				return line is "y" or "yes"
					? Say(echo + FinishCommit())
					: Say(echo + Prompt);
		}
	}

	private string FinishCommit()
	{
		_commits.Add(_pendingCommit);
		if (_pendingCommit.StartsWith("commit replace", StringComparison.Ordinal))
		{
			_running.Clear();
		}

		_running.AddRange(_candidate);
		_candidate.Clear();

		bool trial = CommitRegex().Match(_pendingCommit).Groups["trial"].Success;
		string confirmation = _trialRunning && !trial ? "\r\n% Confirming commit for trial session.\r\n" : string.Empty;
		_trialRunning = trial;
		return TIMESTAMP + "\r\n" + confirmation + Prompt;
	}

	[GeneratedRegex(@"^commit(?: replace)?(?: label \S+)?(?<trial> confirmed \d+)?(?: comment .+)?$", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex CommitRegex();
}
