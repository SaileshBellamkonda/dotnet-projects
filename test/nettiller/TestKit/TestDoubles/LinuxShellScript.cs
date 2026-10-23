// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// A small Linux shell simulator for <see cref="ScriptedDeviceTransport"/>: a user shell, <c>sudo -s</c> with a password
/// prompt, and optional bracketed-paste ANSI noise around every prompt.
/// </summary>
/// <remarks>
/// <para>Prompts end in <c>$ </c> (user) or <c># </c> (root) with a trailing space, like a default bash prompt.</para>
/// <para>
/// With <c>splitPrompt</c> every prompt after the first arrives in two pieces, the second (the terminator and the space after it) a moment after the first, like
/// a shell whose prompt is written in two pieces (a real OpenSSH shell under load does this): the text the session has read at some moment ends in the middle
/// of the prompt, before its <c>#</c>.
/// </para>
/// <para>
/// Optionally the first <c>sudo -s</c> prints the sudo lecture before the password request, like a first sudo on a fresh account.
/// The wording is the transcript of the first <c>sudo -s</c> of a user on <c>linuxserver/openssh-server</c> (Alpine, sudo 1.9.17p2,
/// captured in a session log); other sudo builds and distributions may word it differently, but the indented <c>#1)</c>, <c>#2)</c>, and
/// <c>#3)</c> lines are sudo's default lecture text. With
/// <c>splitLecture</c> the output arrives in separate pieces that are cut right after each indented <c>#</c>, so the text the
/// session has read at some moment ends in a <c>#</c>, and the last line of the lecture ("the password you type will not be
/// visible") arrives before the password request does.
/// </para>
/// <para>
/// Like a real terminal, the script does not treat input that arrives before the password request has been printed as the password:
/// the terminal is still in echo mode and sudo discards typed-ahead input when it starts reading the password. Such input is echoed
/// and recorded in <see cref="TypedAhead"/>.
/// </para>
/// </remarks>
/// <param name="userName">The login user; <c>root</c> starts in a root shell.</param>
/// <param name="hostName">The host name.</param>
/// <param name="sudoPassword">The password accepted by <c>sudo -s</c>.</param>
/// <param name="ansiNoise">Whether every prompt is wrapped in bracketed-paste escape sequences.</param>
/// <param name="sudoLecture">Whether the first <c>sudo -s</c> prints the sudo lecture before the password request.</param>
/// <param name="splitLecture">Whether the lecture and the password request arrive in separate pieces, cut right after each indented <c>#</c>.</param>
/// <param name="splitPrompt">Whether every prompt after the first arrives in two pieces, the terminator and the space after it a moment later than the rest.</param>
internal sealed class LinuxShellScript(string userName = "nettiller", string hostName = "linux01", string? sudoPassword = "s3cret", bool ansiNoise = false, bool sudoLecture = false, bool splitLecture = false, bool splitPrompt = false)
{
	private readonly string _userName = userName;

	private readonly string _hostName = hostName;

	private readonly string? _sudoPassword = sudoPassword;

	private readonly bool _ansiNoise = ansiNoise;

	private readonly bool _sudoLecture = sudoLecture;

	private readonly bool _splitLecture = splitLecture;

	private readonly bool _splitPrompt = splitPrompt;

	private Action? _close;

	private bool _lectureShown;

	private ManualTimeProvider? _time;

	private TimeSpan _passwordRequestAt;

	private bool _awaitingSudoPassword;

	/// <summary>Gets whether the shell is a root shell.</summary>
	public bool IsRoot { get; private set; } = string.Equals(userName, "root", StringComparison.Ordinal);

	/// <summary>Gets whether the user logged out (the channel is closed).</summary>
	public bool LoggedOut { get; private set; }

	/// <summary>Gets the input that arrived before a pending password request was printed and was therefore discarded (never the password).</summary>
	public List<string> TypedAhead { get; } = [];

	/// <summary>Gets the canned output of commands, keyed by the full command.</summary>
	public Dictionary<string, string[]> Outputs { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the current prompt without ANSI noise.</summary>
	public string Prompt => IsRoot ? $"root@{_hostName}:~# " : $"{_userName}@{_hostName}:~$ ";

	/// <summary>Creates a transport that plays this shell.</summary>
	/// <param name="time">The fake clock.</param>
	/// <returns>A transport positioned at the first prompt.</returns>
	public ScriptedDeviceTransport Attach(ManualTimeProvider time)
	{
		ArgumentNullException.ThrowIfNull(time);

		_time = time;
		ScriptedDeviceTransport transport = new(time, Prompt)
		{
			Responder = Respond,
		};
		_close = transport.Close;
		transport.Emit("Welcome to Ubuntu 24.04 LTS\r\n" + Decorated());
		return transport;
	}

	private const string LECTURE_TEXT =
		"\r\nWe trust you have received the usual lecture from the local System\r\nAdministrator. It usually boils down to these three things:\r\n\r\n"
		+ "    #1) Respect the privacy of others.\r\n    #2) Think before you type.\r\n    #3) With great power comes great responsibility.\r\n\r\nFor security reasons, the password you type will not be visible.\r\n\r\n";

	private IReadOnlyList<ScriptChunk> Say(string text)
	{
		// The prompt is the last thing of a response; its terminator and the space after it are cut off and arrive a moment later.
		if (_splitPrompt && text.EndsWith(Prompt, StringComparison.Ordinal))
		{
			int cut = text.Length - 2;
			return [new ScriptChunk(text[..cut]), new ScriptChunk(text[cut..], TimeSpan.FromMilliseconds(5))];
		}

		return [new ScriptChunk(text)];
	}

	private IReadOnlyList<ScriptChunk> SudoRequest(string echo)
	{
		string request = $"[sudo] password for {_userName}: ";
		if (!_sudoLecture || _lectureShown)
		{
			return Say(echo + request);
		}

		_lectureShown = true;
		if (!_splitLecture)
		{
			return Say(echo + LECTURE_TEXT + request);
		}

		_passwordRequestAt = (_time?.Elapsed ?? TimeSpan.Zero) + TimeSpan.FromMilliseconds(50);

		// The read that has the first piece ends in "    #", and the rest of that line follows later, then the request.
		return
		[
			new ScriptChunk(echo),
			new ScriptChunk("\r\nWe trust you have received the usual lecture from the local System\r\nAdministrator. It usually boils down to these three things:\r\n\r\n    #", TimeSpan.FromMilliseconds(10)),
			new ScriptChunk("1) Respect the privacy of others.\r\n    #", TimeSpan.FromMilliseconds(20)),
			new ScriptChunk("2) Think before you type.\r\n    #", TimeSpan.FromMilliseconds(30)),
			new ScriptChunk("3) With great power comes great responsibility.\r\n\r\nFor security reasons, the password you type will not be visible.\r\n\r\n", TimeSpan.FromMilliseconds(40)),
			new ScriptChunk(request, TimeSpan.FromMilliseconds(50)),
		];
	}

	private string Decorated() => _ansiNoise ? "\u001b[?2004h" + Prompt : Prompt;

	private IReadOnlyList<ScriptChunk> Respond(string data)
	{
		string line = data.TrimEnd('\r', '\n');
		string echo = line + "\r\n";
		string preface = _ansiNoise ? "\u001b[?2004l\r" : string.Empty;

		if (_awaitingSudoPassword && _time is not null && _time.Elapsed < _passwordRequestAt)
		{
			// Typed ahead of the password request: echoed by the terminal, discarded when sudo reads the password.
			TypedAhead.Add(line);
			return Say(echo);
		}

		if (_awaitingSudoPassword)
		{
			_awaitingSudoPassword = false;
			if (string.Equals(line, _sudoPassword, StringComparison.Ordinal))
			{
				IsRoot = true;
				return Say("\r\n" + preface + Decorated());
			}

			return Say($"\r\nsudo: 1 incorrect password attempt\r\n{preface}{Decorated()}");
		}

		if (line.Length == 0)
		{
			return Say("\r\n" + Decorated());
		}

		switch (line)
		{
			case "sudo -s":
				if (IsRoot)
				{
					return Say(echo + preface + Decorated());
				}

				_awaitingSudoPassword = true;
				return SudoRequest(echo);

			case "exit":
				if (IsRoot && !string.Equals(_userName, "root", StringComparison.Ordinal))
				{
					IsRoot = false;
					return Say(echo + "exit\r\n" + preface + Decorated());
				}

				LoggedOut = true;
				_close?.Invoke();
				return Say(echo + "logout\r\n");

			default:
				if (Outputs.TryGetValue(line, out string[]? output))
				{
					return Say(echo + preface + string.Concat(output.Select(static text => text + "\r\n")) + Decorated());
				}

				return Say(echo + preface + $"bash: {line}: command not found\r\n{Decorated()}");
		}
	}
}
