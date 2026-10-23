// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// A scripted device with a candidate configuration, for tests of the commit, save, and discard flows on a descriptor of the test's own making.
/// </summary>
/// <remarks>
/// <para>
/// The device has two modes: <c>host&gt;</c> and, after <c>configure</c>, <c>host(cfg)#</c> (<c>host(cfg)*#</c> while the candidate holds lines, when <see cref="ShowsDirtyMarker"/> is set). In configuration mode
/// a line that starts with <c>bad </c> is rejected, every other line goes into the candidate. <c>commit</c> (with an optional <c>comment "..."</c> or <c>confirmed N</c>) moves the candidate to the running
/// configuration and prints <see cref="CommitReply"/> after <see cref="CommitDelay"/>; <c>commit check</c> prints <see cref="CheckReply"/>; <c>save</c> prints <see cref="SaveReply"/>; <c>diff</c> prints the
/// candidate; <c>discard</c> empties it; <c>exit</c> leaves the mode and keeps the candidate (a persistent candidate) or refuses while it holds lines when <see cref="RefusesExitWhenDirty"/> is set, in which
/// case <c>exit discard</c> leaves and empties it. Every command is echoed, and the state outlives a connection: <see cref="Attach"/> gives a second transport to the same device.
/// </para>
/// </remarks>
public sealed class CandidateDevice
{
	private readonly ManualTimeProvider _time;

	private readonly string _host;

	private readonly List<ScriptedDeviceTransport> _transports = [];

	private Func<string, ScriptChunk[]>? _continuation;

	/// <summary>Initializes a new instance of the <see cref="CandidateDevice"/> class and attaches its first transport.</summary>
	/// <param name="time">The fake clock.</param>
	/// <param name="host">The host name in the prompt.</param>
	/// <exception cref="ArgumentNullException"><paramref name="time"/> or <paramref name="host"/> is <see langword="null"/>.</exception>
	public CandidateDevice(ManualTimeProvider time, string host = "dev")
	{
		ArgumentNullException.ThrowIfNull(time);
		ArgumentNullException.ThrowIfNull(host);

		_time = time;
		_host = host;
		Transport = Attach();
	}

	/// <summary>Gets the first transport of the device.</summary>
	public ScriptedDeviceTransport Transport { get; }

	/// <summary>Gets the lines of the candidate configuration.</summary>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Test-only fake; a test appends to and asserts against this list directly.")]
	public List<string> Candidate { get; } = [];

	/// <summary>Gets the commit lines the device accepted, in order.</summary>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Test-only fake; a test appends to and asserts against this list directly.")]
	public List<string> Commits { get; } = [];

	/// <summary>Gets the lines that were committed, in order.</summary>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Test-only fake; a test appends to and asserts against this list directly.")]
	public List<string> Running { get; } = [];

	/// <summary>Gets the save lines the device accepted, in order.</summary>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Test-only fake; a test appends to and asserts against this list directly.")]
	public List<string> Saves { get; } = [];

	/// <summary>Gets the lines the device rejected.</summary>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Test-only fake; a test appends to and asserts against this list directly.")]
	public List<string> Rejected { get; } = [];

	/// <summary>Gets a value indicating whether the device is in configuration mode.</summary>
	public bool InConfig { get; private set; }

	/// <summary>Gets or sets whether the prompt of configuration mode carries a <c>*</c> while the candidate holds lines.</summary>
	public bool ShowsDirtyMarker { get; set; }

	/// <summary>Gets or sets whether <c>exit</c> is refused while the candidate holds lines.</summary>
	public bool RefusesExitWhenDirty { get; set; }

	/// <summary>Gets or sets the text the device prints for a commit that worked (one line, no line break).</summary>
	public string CommitReply { get; set; } = string.Empty;

	/// <summary>Gets or sets how long after the echo the reply to a commit appears.</summary>
	public TimeSpan CommitDelay { get; set; }

	/// <summary>Gets or sets the text the device prints for <c>commit check</c>.</summary>
	public string CheckReply { get; set; } = "check ok";

	/// <summary>Gets or sets the text the device prints for a save that worked.</summary>
	public string SaveReply { get; set; } = string.Empty;

	/// <summary>Gets or sets text printed when a commit is refused; when set, the commit changes nothing.</summary>
	public string? CommitRefusal { get; set; }

	/// <summary>Gets or sets a question the device asks for a commit (printed after the echo); the reply to the answer is <see cref="CommitReply"/>.</summary>
	public string? CommitQuestion { get; set; }

	/// <summary>Gets or sets a question the device asks for a save (printed after the echo); the reply to the answer is <see cref="SaveReply"/>.</summary>
	public string? SaveQuestion { get; set; }

	/// <summary>Gets or sets the line the device prints when it leaves configuration mode (a warning, for example).</summary>
	public string LeaveWarning { get; set; } = string.Empty;

	/// <summary>Gets or sets whether the device ignores <c>discard</c>, so the candidate stays dirty.</summary>
	public bool IgnoresDiscard { get; set; }

	/// <summary>Gets or sets whether the device echoes <c>discard</c> and then says nothing.</summary>
	public bool HangsOnDiscard { get; set; }

	/// <summary>Gets or sets whether the device refuses <c>configure</c>: it stays outside the configuration mode.</summary>
	public bool RefusesConfigure { get; set; }

	/// <summary>Gets the number of times the device was told to discard.</summary>
	public int Discards { get; private set; }

	/// <summary>Gets or sets whether the device never answers a commit (it echoes the line and then says nothing).</summary>
	public bool HangsOnCommit { get; set; }

	/// <summary>Gets or sets whether the device closes the channel right after it echoes a commit line.</summary>
	public bool DropsOnCommit { get; set; }

	/// <summary>Gets the prompt of the current mode.</summary>
	public string Prompt => InConfig ? $"{_host}(cfg){(ShowsDirtyMarker && Candidate.Count > 0 ? "*" : string.Empty)}#" : $"{_host}>";

	/// <summary>Gets the answers the device was given to its question, in order.</summary>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Test-only fake; a test appends to and asserts against this list directly.")]
	public List<string> Answers { get; } = [];

	/// <summary>Attaches a new transport (a new connection) to the device.</summary>
	/// <returns>The transport, which greets with a banner and the prompt.</returns>
	public ScriptedDeviceTransport Attach()
	{
		ScriptedDeviceTransport transport = new(_time, Prompt) { Responder = Respond };
		_ = transport.Emit("Welcome\r\n" + Prompt);
		_transports.Add(transport);
		return transport;
	}

	private ScriptChunk[] Respond(string write)
	{
		string line = write.TrimEnd('\r', '\n');
		string echo = line + "\r\n";

		if (_continuation is { } continuation)
		{
			_continuation = null;
			Answers.Add(line);
			return continuation(echo);
		}

		if (line.Length == 0)
		{
			return [new ScriptChunk(Prompt)];
		}

		if (!InConfig)
		{
			if (line == "configure" && !RefusesConfigure)
			{
				InConfig = true;
			}
			else if (line == "configure")
			{
				return [new ScriptChunk(echo + "% Error: not allowed\r\n" + Prompt)];
			}

			return [new ScriptChunk(echo + Prompt)];
		}

		return line switch
		{
			"exit" or "end" => Leave(echo, discard: false),
			"exit discard" => Leave(echo, discard: true),
			"discard" => Discard(echo),
			"diff" => [new ScriptChunk(echo + string.Concat(Candidate.Select(static candidate => candidate + "\r\n")) + Prompt)],
			"save" => Save(echo),
			_ when line.StartsWith("commit", StringComparison.Ordinal) => Commit(line, echo),
			_ when line.StartsWith("bad ", StringComparison.Ordinal) => Reject(line, echo),
			_ => Accept(line, echo),
		};
	}

	private ScriptChunk[] Leave(string echo, bool discard)
	{
		if (!discard && RefusesExitWhenDirty && Candidate.Count > 0)
		{
			return [new ScriptChunk(echo + "Uncommitted changes; use exit discard\r\n" + Prompt)];
		}

		if (discard)
		{
			Candidate.Clear();
		}

		InConfig = false;
		return [new ScriptChunk(echo + (LeaveWarning.Length > 0 ? LeaveWarning + "\r\n" : string.Empty) + Prompt)];
	}

	private ScriptChunk[] Discard(string echo)
	{
		Discards++;
		if (HangsOnDiscard)
		{
			return [new ScriptChunk(echo)];
		}

		if (!IgnoresDiscard)
		{
			Candidate.Clear();
		}

		return [new ScriptChunk(echo + Prompt)];
	}

	private ScriptChunk[] Save(string echo)
	{
		if (SaveQuestion is { } question)
		{
			_continuation = answered => SaveAnswered(answered);
			return [new ScriptChunk(echo + question)];
		}

		return SaveAnswered(echo);
	}

	private ScriptChunk[] SaveAnswered(string echo)
	{
		Saves.Add("save");
		return [new ScriptChunk(echo + (SaveReply.Length > 0 ? SaveReply + "\r\n" : string.Empty) + Prompt)];
	}

	private ScriptChunk[] Reject(string line, string echo)
	{
		Rejected.Add(line);
		return [new ScriptChunk(echo + "% Error: rejected\r\n" + Prompt)];
	}

	private ScriptChunk[] Accept(string line, string echo)
	{
		Candidate.Add(line);
		return [new ScriptChunk(echo + Prompt)];
	}

	private ScriptChunk[] Commit(string line, string echo)
	{
		if (HangsOnCommit)
		{
			return [new ScriptChunk(echo)];
		}

		if (DropsOnCommit)
		{
			foreach (ScriptedDeviceTransport transport in _transports)
			{
				transport.Close();
			}

			return [new ScriptChunk(echo)];
		}

		if (line == "commit check")
		{
			return [new ScriptChunk(echo + CheckReply + "\r\n" + Prompt)];
		}

		if (CommitQuestion is { } question)
		{
			_continuation = answered => Answers[^1].StartsWith('n') ? Decline(answered) : Finish(line, answered);
			return [new ScriptChunk(echo + question)];
		}

		return Finish(line, echo);
	}

	private ScriptChunk[] Decline(string echo) => [new ScriptChunk(echo + "Commit aborted\r\n" + Prompt)];

	private ScriptChunk[] Finish(string commit, string echo)
	{
		string text;
		if (CommitRefusal is { } refusal)
		{
			text = refusal + "\r\n";
		}
		else
		{
			Commits.Add(commit);
			Running.AddRange(Candidate);
			Candidate.Clear();
			text = CommitReply.Length > 0 ? CommitReply + "\r\n" : string.Empty;
		}

		return CommitDelay > TimeSpan.Zero
			? [new ScriptChunk(echo.TrimEnd('\r', '\n')), new ScriptChunk("\r\n" + text + Prompt, CommitDelay)]
			: [new ScriptChunk(echo + text + Prompt)];
	}
}

/// <summary>
/// The descriptors that go with <see cref="CandidateDevice"/>: a platform with a candidate configuration and nothing else, which a test varies with <see langword="with"/> expressions.
/// </summary>
public static class CandidateDescriptors
{
	/// <summary>Creates the descriptor of the plain candidate platform: a candidate private to the session, a commit that is a success when it prints nothing or <c>commit complete</c>, and a save that is a success when it prints nothing.</summary>
	/// <returns>A valid descriptor.</returns>
	public static PlatformDescriptor Base() => new()
	{
		Name = "candidate_test",
		Prompt = new PromptSpec
		{
			Terminators = ["#", ">"],
			Modes = [new ModeRule { Mode = PlatformMode.Config, Pattern = @"\(cfg\)\*?#[ \t]*\z" }],
		},
		Config = new ConfigSpec { EnterCommand = "configure", ExitCommand = "exit" },
		ErrorPatterns =
		[
			new ErrorPattern { Pattern = "^% Error", Options = RegexOptions.Multiline, Origin = PatternOrigin.Capture, Source = "the scripted test device" },
		],
		Commit = new CommitSpec
		{
			Model = CommitModel.Candidate,
			Lifetime = CandidateLifetime.Session,
			Reject = RejectModel.DiscardsAll,
			DiscardOnExit = true,
			Command = "commit",
			SuccessPatterns = ["commit complete"],
			EmptyReplyIsSuccess = true,
		},
		Save = new SaveSpec { Command = "save", RunsIn = PlatformMode.Config, EmptyReplyIsSuccess = true },
	};

	/// <summary>Opens a session on a scripted candidate device.</summary>
	/// <param name="descriptor">The descriptor.</param>
	/// <param name="device">The device.</param>
	/// <param name="time">The fake clock.</param>
	/// <returns>The prepared session.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="descriptor"/>, <paramref name="device"/> or <paramref name="time"/> is <see langword="null"/>.</exception>
	public static Task<DeviceSession> OpenAsync(PlatformDescriptor descriptor, CandidateDevice device, ManualTimeProvider time)
	{
		ArgumentNullException.ThrowIfNull(device);

		return DescriptorDriver.OpenAsync(descriptor, device.Transport, time);
	}
}
