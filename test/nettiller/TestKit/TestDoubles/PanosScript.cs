// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// A small Palo Alto PAN-OS CLI simulator for <see cref="ScriptedDeviceTransport"/>: operational and configuration mode
/// with a candidate configuration, the three setup commands (scripting mode, pager, terminal width), <c>show system info</c>, the
/// commit job (progress bar, success message, failure text) with configurable timing, and the two commands that read and discard the
/// candidate (<c>run show config diff</c> and <c>revert config</c>).
/// </summary>
/// <remarks>
/// <para>
/// Transcripts follow what the PAN-OS driver expects: every command is echoed with <c>\r\n</c>, output lines end
/// with <c>\r\n</c>, and the prompt follows without a trailing newline. Operational prompts look like
/// <c>admin@PA-VM&gt; </c>; configuration prompts have the <c>[edit]</c> context line above <c>admin@PA-VM# </c>. A commit
/// prints a progress bar with delayed pieces (in fake time), then the success message.
/// </para>
/// <para>
/// The candidate is shared and survives the session: <see cref="SeedCandidate"/> leaves lines in it like another administrator's session. The diff prints nothing when the
/// candidate is empty and the lines with a <c>+</c> otherwise; <c>revert config</c> empties it. The two commands, and the reply text of the diff, are what the driver assumes
/// for a discard; they are <b>not verified against a real device</b>, so the transcript is an assumption, not a recording.
/// </para>
/// </remarks>
/// <param name="hostname">The device host name.</param>
/// <param name="user">The login user.</param>
internal sealed partial class PanosScript(string hostname = "PA-VM", string user = "admin")
{
	private readonly List<string> _candidate = [];

	private readonly List<string> _running = [];

	private readonly List<string> _commits = [];

	private readonly List<string> _reverts = [];

	private Action? _close;

	/// <summary>Gets the host name.</summary>
	public string Hostname { get; } = hostname;

	/// <summary>Gets the login user.</summary>
	public string User { get; } = user;

	/// <summary>Gets whether the session is in configuration mode.</summary>
	public bool InConfig { get; private set; }

	/// <summary>Gets whether the user logged out (the channel is closed).</summary>
	public bool LoggedOut { get; private set; }

	/// <summary>Gets whether scripting mode is on.</summary>
	public bool ScriptingMode { get; private set; }

	/// <summary>Gets or sets whether the commit ends with a failure message instead of the success message.</summary>
	public bool FailCommits { get; set; }

	/// <summary>Gets or sets how long after the <c>100%</c> progress the success (or failure) message arrives.</summary>
	public TimeSpan MessageDelay { get; set; }

	/// <summary>Gets or sets how long the commit job runs before the progress reaches <c>100%</c>.</summary>
	public TimeSpan CommitDuration { get; set; } = TimeSpan.FromSeconds(30);

	/// <summary>Gets the canned output of operational commands, keyed by the full command.</summary>
	public Dictionary<string, string[]> ShowOutputs { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the configuration lines that were made and not yet committed.</summary>
	public IReadOnlyList<string> Candidate => _candidate;

	/// <summary>Gets the committed configuration lines.</summary>
	public IReadOnlyList<string> Running => _running;

	/// <summary>Gets the commit commands the device executed, in order.</summary>
	public IReadOnlyList<string> Commits => _commits;

	/// <summary>Gets the configuration commands the device rejects with an invalid-syntax error.</summary>
	public HashSet<string> RejectedConfig { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the <c>revert config</c> commands the device executed, in order.</summary>
	public IReadOnlyList<string> Reverts => _reverts;

	/// <summary>Gets how many times the diff command was answered.</summary>
	public int DiffCount { get; private set; }

	/// <summary>Gets or sets whether <c>revert config</c> is rejected with an invalid-syntax error and leaves the candidate as it is.</summary>
	public bool RejectRevert { get; set; }

	/// <summary>Gets or sets whether the diff command is rejected with an invalid-syntax error.</summary>
	public bool RejectDiff { get; set; }

	/// <summary>Leaves lines in the shared candidate, as another administrator's session that left with uncommitted changes did.</summary>
	/// <param name="lines">The configuration lines.</param>
	public void SeedCandidate(params IEnumerable<string> lines) => _candidate.AddRange(lines);

	/// <summary>Gets the operational prompt (without the configuration context line).</summary>
	public string Prompt => $"{User}@{Hostname}{(InConfig ? "# " : "> ")}";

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

	private string ConfigPrompt => "\r\n[edit]\r\n" + Prompt;

	private IReadOnlyList<ScriptChunk> Respond(string data)
	{
		string line = data.TrimEnd('\r', '\n');
		string echo = line + "\r\n";

		if (line.Length == 0)
		{
			return Say(InConfig ? ConfigPrompt : "\r\n" + Prompt);
		}

		return InConfig ? RespondInConfig(line, echo) : RespondInOperational(line, echo);
	}

	private IReadOnlyList<ScriptChunk> RespondInOperational(string line, string echo)
	{
		switch (line)
		{
			case "set cli scripting-mode on":
				ScriptingMode = true;
				return Say(echo + Prompt);

			case "set cli pager off":
			case "set cli terminal width 500":
				return Say(echo + Prompt);

			case "show system info":
				return Say(echo + $"hostname: {Hostname}\r\nmodel: PA-VM\r\nsw-version: 10.1.6\r\noperational-mode: normal\r\n" + Prompt);

			case "configure":
				InConfig = true;
				return Say(echo + "Entering configuration mode\r\n[edit]\r\n" + Prompt);

			case "exit":
				LoggedOut = true;
				_close?.Invoke();
				return Say(echo);

			default:
				if (ShowOutputs.TryGetValue(line, out string[]? output))
				{
					return Say(echo + string.Concat(output.Select(static text => text + "\r\n")) + Prompt);
				}

				return Say(echo + "Unknown command: " + line + "\r\n" + Prompt);
		}
	}

	private IReadOnlyList<ScriptChunk> RespondInConfig(string line, string echo)
	{
		if (line == "exit")
		{
			InConfig = false;
			return Say(echo + "Exiting configuration mode\r\n" + Prompt);
		}

		Match commit = CommitRegex().Match(line);
		if (commit.Success)
		{
			return StartCommit(line, echo);
		}

		if (line == "run show config diff")
		{
			DiffCount++;
			if (RejectDiff)
			{
				return Say(echo + "Invalid syntax.\r\n" + ConfigPrompt);
			}

			return Say(echo + string.Concat(_candidate.Select(static entry => "+" + entry + "\r\n")) + ConfigPrompt);
		}

		if (line == "revert config")
		{
			_reverts.Add(line);
			if (RejectRevert)
			{
				return Say(echo + "Invalid syntax.\r\n" + ConfigPrompt);
			}

			_candidate.Clear();
			return Say(echo + "Config reverted\r\n" + ConfigPrompt);
		}

		if (RejectedConfig.Contains(line))
		{
			return Say(echo + "Invalid syntax.\r\n" + ConfigPrompt);
		}

		_candidate.Add(line);
		return Say(echo + ConfigPrompt);
	}

	private List<ScriptChunk> StartCommit(string line, string echo)
	{
		TimeSpan half = CommitDuration / 2;
		List<ScriptChunk> chunks =
		[
			new ScriptChunk(echo + "Commit job 42 is in progress. Use Ctrl+C to return to command prompt\r\n"),
			new ScriptChunk("..........55%", half),
			new ScriptChunk("..............98%", CommitDuration),
			new ScriptChunk(".100%", CommitDuration + TimeSpan.FromSeconds(1)),
		];

		TimeSpan messageAt = CommitDuration + TimeSpan.FromSeconds(1) + MessageDelay;
		if (FailCommits)
		{
			// The wording of a validation failure as a PAN-OS 12.1.4 firewall prints it, with a made-up rule name.
			chunks.Add(new ScriptChunk("\r\nValidation Error:\r\n rulebase -> security -> rules -> allow-all  is missing 'to'\r\n rulebase -> security -> rules is invalid\r\n" + ConfigPrompt, messageAt));
			return chunks;
		}

		_commits.Add(line);
		_running.AddRange(_candidate);
		_candidate.Clear();
		chunks.Add(new ScriptChunk("\r\nConfiguration committed successfully\r\n" + ConfigPrompt, messageAt));
		return chunks;
	}

	[GeneratedRegex("^commit(?: description \"[^\"]*\")?(?: force)?(?: partial(?= )(?: vsys \\S+)?(?: no-vsys)?(?: device-and-network excluded)?(?: policy-and-objects excluded)?)?$", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex CommitRegex();
}
