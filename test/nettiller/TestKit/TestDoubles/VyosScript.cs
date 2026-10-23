// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// A small VyOS CLI simulator for <see cref="ScriptedDeviceTransport"/>: operational and configuration mode with a
/// candidate configuration and the <c>[edit]</c> context line, <c>commit</c> (with comment and failure), <c>save</c>, the
/// <c>Cannot exit: configuration modified</c> refusal with <c>exit discard</c>, and the terminal width and length commands.
/// </summary>
/// <remarks>
/// <para>
/// The script plays the documented VyOS dialogue: every command is echoed with <c>\r\n</c>, output lines end with
/// <c>\r\n</c>, and the prompt follows without a trailing newline. The operational prompt is <c>vyos@vyos:~$ </c>; in
/// configuration mode the prompt is <c>vyos@vyos# </c> below an <c>[edit]</c> line.
/// </para>
/// <para>
/// The text of a rejected configuration line and of a failed commit is what a real VyOS 2026.03 printed (see <c>VyosCaptures</c> in <c>NetTiller.Core.Tests</c>): <c>Configuration path: [node] is not valid</c> and
/// <c>Set failed</c> for every rejected line (whatever the verb: the double does not model <c>delete</c> separately), and the validation report of the commit followed by
/// <c>Commit failed</c>, with the prompt arriving three seconds later in its own chunk. The framing is the simplified one above, not the captured <c>[edit]\r\r\n</c> and host name; the
/// captured framing is covered by <c>VyosRealDeviceTests</c>.
/// </para>
/// <para>
/// A successful <c>save</c> answers like a real VyOS 2026.03 by default (<see cref="SaveReplyStyle.Silent"/>: nothing but the prompt); <see cref="SaveStyle"/> selects the
/// <c>Saving configuration to ...</c> / <c>Done</c> of older releases, and <see cref="FailSave"/> the line a real VyOS printed for a save that could not write the file.
/// </para>
/// </remarks>
/// <param name="hostname">The device host name.</param>
/// <param name="user">The login user.</param>
internal sealed class VyosScript(string hostname = "vyos", string user = "vyos")
{
	private readonly List<string> _candidate = [];

	private readonly List<string> _running = [];

	private readonly List<string> _commits = [];

	private Action? _close;

	/// <summary>The shapes of the reply to a successful <c>save</c>.</summary>
	internal enum SaveReplyStyle
	{
		/// <summary>VyOS 2026.03: nothing but the prompt.</summary>
		Silent = 0,

		/// <summary>Older releases: <c>Saving configuration to '/config/config.boot'...</c> and <c>Done</c>.</summary>
		Verbose = 1,
	}

	/// <summary>Gets the host name.</summary>
	public string Hostname { get; } = hostname;

	/// <summary>Gets the login user.</summary>
	public string User { get; } = user;

	/// <summary>Gets whether the session is in configuration mode.</summary>
	public bool InConfig { get; private set; }

	/// <summary>Gets whether the user logged out (the channel is closed).</summary>
	public bool LoggedOut { get; private set; }

	/// <summary>Gets how many times the configuration was saved.</summary>
	public int SaveCount { get; private set; }

	/// <summary>Gets or sets whether commits fail with <c>Commit failed</c>.</summary>
	public bool FailCommits { get; set; }

	/// <summary>Gets or sets the message printed when a commit fails.</summary>
	public string CommitFailureText { get; set; } = "Commit failed";

	/// <summary>Gets or sets the validation report printed before <see cref="CommitFailureText"/> when a commit fails (the one a real VyOS printed for a line that is only invalid at commit time).</summary>
	public string CommitFailureDetail { get; set; } = "[ interfaces ethernet eth9 ]\r\nInterface \"eth9\" does not exist!\r\n[[interfaces ethernet eth9]] failed\r\n";

	/// <summary>Gets or sets whether <c>save</c> fails: the device prints the line a real VyOS printed for a save that could not write <c>config.boot</c>.</summary>
	public bool FailSave { get; set; }

	/// <summary>
	/// Gets or sets how long after the stale configuration prompt (which a real VyOS prints first) the text of the refusal to exit arrives; zero delivers both together.
	/// </summary>
	public TimeSpan RefusalGap { get; set; }

	/// <summary>Gets or sets the shape of the reply to a successful <c>save</c>; the default is the silent one of a real VyOS 2026.03.</summary>
	public SaveReplyStyle SaveStyle { get; set; } = SaveReplyStyle.Silent;

	/// <summary>Gets the canned output of operational commands, keyed by the full command.</summary>
	public Dictionary<string, string[]> ShowOutputs { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the configuration lines that were made and not yet committed.</summary>
	public IReadOnlyList<string> Candidate => _candidate;

	/// <summary>Gets the committed configuration lines.</summary>
	public IReadOnlyList<string> Running => _running;

	/// <summary>Gets the commit commands the device executed, in order.</summary>
	public IReadOnlyList<string> Commits => _commits;

	/// <summary>Gets the configuration commands the device rejects with <c>Configuration path: [node] is not valid</c> and <c>Set failed</c>.</summary>
	public HashSet<string> RejectedConfig { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the current prompt, including the <c>[edit]</c> context line in configuration mode.</summary>
	public string Prompt => InConfig ? $"[edit]\r\n{User}@{Hostname}# " : $"{User}@{Hostname}:~$ ";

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
		transport.Emit("Welcome to VyOS!\r\n\r\n" + Prompt);
		return transport;
	}

	private static IReadOnlyList<ScriptChunk> Say(string text) => [new ScriptChunk(text)];

	private IReadOnlyList<ScriptChunk> Respond(string data)
	{
		string line = data.TrimEnd('\r', '\n');
		string echo = line + "\r\n";

		if (line.Length == 0)
		{
			return Say("\r\n" + Prompt);
		}

		return InConfig ? RespondInConfig(line, echo) : RespondInOperational(line, echo);
	}

	private IReadOnlyList<ScriptChunk> RespondInOperational(string line, string echo)
	{
		switch (line)
		{
			case "set terminal width 512":
			case "set terminal length 0":
				return Say(echo + Prompt);

			case "configure":
				InConfig = true;
				return Say(echo + Prompt);

			case "save":
				return Save(echo);

			case "exit":
				LoggedOut = true;
				_close?.Invoke();
				return Say(echo);

			default:
				if (ShowOutputs.TryGetValue(line, out string[]? output))
				{
					return Say(echo + string.Concat(output.Select(static text => text + "\r\n")) + Prompt);
				}

				return Say(echo + $"\r\nInvalid command: [{line}]\r\n\r\n" + Prompt);
		}
	}

	private IReadOnlyList<ScriptChunk> RespondInConfig(string line, string echo)
	{
		switch (line)
		{
			case "exit":
				if (_candidate.Count > 0)
				{
					// As captured on a real device: the prompt that was showing is printed again first, then the refusal, then the prompt.
					return [new ScriptChunk(echo + Prompt), new ScriptChunk(echo + "Cannot exit: configuration modified.\r\nUse 'exit discard' to discard the changes and exit.\r\n" + Prompt, RefusalGap)];
				}

				InConfig = false;
				return Say(echo + Prompt);

			case "exit discard":
				_candidate.Clear();
				InConfig = false;
				return Say(echo + Prompt);

			case "save":
				return Save(echo);
		}

		if (line == "commit" || line.StartsWith("commit comment ", StringComparison.Ordinal))
		{
			if (FailCommits)
			{
				// The prompt of a commit arrives late (more than 2.5 s on the real device), in a chunk of its own.
				return [new ScriptChunk(echo + CommitFailureDetail + CommitFailureText + "\r\n"), new ScriptChunk(Prompt, TimeSpan.FromSeconds(3))];
			}

			_commits.Add(line);
			bool nothingStaged = _candidate.Count == 0;
			_running.AddRange(_candidate);
			_candidate.Clear();

			// As captured on a real device: a commit with nothing staged says so, and the prompt follows at once.
			return Say(nothingStaged ? echo + "No configuration changes to commit\r\n" + Prompt : echo + Prompt);
		}

		if (RejectedConfig.Contains(line))
		{
			// VyOS brackets the first node it does not accept: "set bogus path" prints "Configuration path: [bogus] is not valid".
			string[] words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
			string node = words.Length > 1 ? words[1] : line;
			return Say(echo + $"\r\n  Configuration path: [{node}] is not valid\r\n  Set failed\r\n\r\n" + Prompt);
		}

		// Setting a value the device already holds changes nothing, so nothing is staged; the device says so, in the words of a note and not of a rejection.
		if (_running.Contains(line))
		{
			string path = line.StartsWith("set ", StringComparison.Ordinal) ? line[4..] : line;
			return Say(echo + $"\r\n  Configuration path: [{path}] already exists\r\n\r\n" + Prompt);
		}

		_candidate.Add(line);
		return Say(echo + Prompt);
	}

	private IReadOnlyList<ScriptChunk> Save(string echo)
	{
		if (FailSave)
		{
			return Say(echo + "failed to write config file, write_file_atomic: rename [Errno 1] Operation not permitted: '/opt/vyatta/etc/config/tmpl8u5b6u9' -> '/opt/vyatta/etc/config/config.boot'\r\n" + Prompt);
		}

		SaveCount++;
		return SaveStyle == SaveReplyStyle.Verbose
			? Say(echo + "Saving configuration to '/config/config.boot'...\r\nDone\r\n" + Prompt)
			: Say(echo + Prompt);
	}
}
