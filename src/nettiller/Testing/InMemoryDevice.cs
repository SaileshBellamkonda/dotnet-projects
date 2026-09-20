// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// A network device that exists only in memory: a model of the configuration of a device, with a running configuration, a candidate that is staged and then committed, a rollback, a startup configuration that a save persists, and faults around the
/// commit, that a session reaches through the same transport seam and the same driver as a real device.
/// </summary>
/// <remarks>
/// <para>
/// <b>The state.</b> <see cref="Running"/> is the configuration that is in force. A line that is entered in configuration mode is staged in <see cref="Candidate"/>, and a commit moves the whole candidate to the end of the running configuration. A rollback puts the
/// running configuration back as it was before the last commit that has not been rolled back, and a commit that was confirmed (<c>commit confirmed</c>) is rolled back by the device itself when the time to confirm it runs out on the clock of the test. <see cref="Startup"/> is
/// the persisted configuration: a save copies the running configuration to it, and <see cref="Reload"/> (a restart of the device) puts it back in force, so what was never saved is lost. The configuration belongs to the device and not to a connection: a second connection sees
/// what the first one left (the candidate is shared by every connection), and a connection that is closed leaves it as it was. The mode (configuration mode or not) belongs to the connection: every connection starts outside configuration mode.
/// </para>
/// <para>
/// <b>The dialogue.</b> The device answers a small command language on the character channel, in the neutral form that a platform description of the same shape reads: outside configuration mode the prompt is the name of the device and <c>&gt;</c>, and
/// <c>configure</c> (exactly that line) enters configuration mode, whose prompt is the name of the device and <c>(cfg)#</c>. In configuration mode a line that starts with <c>bad </c> is refused (<c>% Error: rejected</c>, kept in <see cref="Rejected"/>), every other line is staged, and these commands are
/// understood: <c>commit</c> (answered <c>commit complete</c>), <c>commit check</c> (<c>check ok</c>, changes nothing), <c>commit confirmed N</c> (a commit that is rolled back after N minutes of the clock unless another <c>commit</c> confirms it), <c>rollback</c>
/// (<c>rollback complete</c>, or <c>% Error: nothing to roll back</c>), <c>save</c>, <c>diff</c> (prints the candidate), <c>discard</c> (empties the candidate), <c>exit</c> or <c>end</c> (leaves configuration mode and keeps the candidate) and <c>exit discard</c> (leaves
/// it and empties the candidate). A commit with another option is answered with an error and changes nothing. Every command is echoed, as on a terminal, and every other line outside configuration mode is only echoed.
/// </para>
/// <para>
/// <b>The faults.</b> <see cref="Fault"/> makes the device close every connection when a commit arrives (<see cref="InMemoryDeviceFault.DropBeforeCommit"/>: nothing was applied) or right after it applied the commit and before it answered
/// (<see cref="InMemoryDeviceFault.DropAfterCommit"/>: the commit is in force and the client never heard of it).
/// </para>
/// <para>
/// <b>Thread safety.</b> One lock guards the state of the device, and the timer of a confirmed commit takes the same lock when the clock fires it. A timer that the clock claimed just before the wait it belonged to ended (a commit, a rollback or a reload) is
/// recognised as stale when it gets the lock and does nothing, so it cannot undo a newer commit. No test drives two threads at once: the claim and the callback of a timer follow each other on the thread that advances the clock, so that interleaving cannot be
/// reached from one thread, and it is judged by reading.
/// </para>
/// </remarks>
public sealed class InMemoryDevice
{
	private const string ERROR_REJECTED = "% Error: rejected";

	private const string ERROR_NOTHING_TO_ROLL_BACK = "% Error: nothing to roll back";

	private const string ERROR_CONFIRM_TIME = "% Error: confirm time";

	private const string ERROR_COMMIT_OPTION = "% Error: unknown commit option";

	private const string COMMIT_KEYWORD = "commit";

	private const string CONFIRMED_OPTION = "confirmed ";

	private readonly Lock _gate = new();

	private readonly List<string> _running = [];

	private readonly List<string> _candidate = [];

	private readonly List<string> _startup = [];

	private readonly List<string> _rejected = [];

	// The running configuration as it was before each commit that has not been rolled back, oldest first: what a rollback puts back.
	private readonly List<string[]> _history = [];

	private readonly List<int> _ports = [];

	private readonly List<InMemoryDeviceTransport> _transports = [];

	// The wait of a commit that was made with commit confirmed; null while no commit waits to be confirmed.
	private PendingConfirmation? _confirmation;

	private int _commits;

	private int _rollbacks;

	private int _saves;

	private InMemoryDeviceFault _fault;

	/// <summary>Initializes a new instance of the <see cref="InMemoryDevice"/> class with an empty configuration.</summary>
	/// <param name="name">The name of the device: the text that its prompt starts with.</param>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="name"/> is empty or white space.</exception>
	public InMemoryDevice(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		Name = name;
	}

	/// <summary>Gets the name of the device.</summary>
	/// <value>The text that its prompt starts with.</value>
	public string Name { get; }

	/// <summary>Gets the configuration that is in force.</summary>
	/// <value>A copy of the running configuration, one entry for each line, oldest first.</value>
	public IReadOnlyList<string> Running => Copy(_running);

	/// <summary>Gets the configuration that is staged and not yet committed.</summary>
	/// <value>A copy of the candidate, one entry for each line in the order they were entered.</value>
	public IReadOnlyList<string> Candidate => Copy(_candidate);

	/// <summary>Gets the configuration that a save persisted.</summary>
	/// <value>A copy of the startup configuration, which is what <see cref="Reload"/> puts in force.</value>
	public IReadOnlyList<string> Startup => Copy(_startup);

	/// <summary>Gets the lines that the device refused.</summary>
	/// <value>A copy of the refused lines, in the order they arrived.</value>
	public IReadOnlyList<string> Rejected => Copy(_rejected);

	/// <summary>Gets the ports of the connections that were opened to the device through the transport factory of the fake-device protocol.</summary>
	/// <value>One port for each connection, in the order they were opened: the port that the call resolved, which is the nominal default port of the protocol when neither the target nor the options named one.</value>
	public IReadOnlyList<int> Ports
	{
		get
		{
			lock (_gate)
			{
				return [.. _ports];
			}
		}
	}

	/// <summary>Gets whether a commit that was made with <c>commit confirmed</c> still waits to be confirmed.</summary>
	/// <value><see langword="true"/> from such a commit until another commit confirms it, a rollback or a reload ends the wait, or the time to confirm runs out and the device rolls it back.</value>
	public bool AwaitsConfirmation
	{
		get
		{
			lock (_gate)
			{
				return _confirmation is not null;
			}
		}
	}

	/// <summary>Gets the number of commits that were applied.</summary>
	/// <value>The commits since the device was created: a reload and a rollback do not change it.</value>
	public int Commits
	{
		get
		{
			lock (_gate)
			{
				return _commits;
			}
		}
	}

	/// <summary>Gets the number of rollbacks that were done, by the command or because a confirmed commit was not confirmed in time.</summary>
	/// <value>The rollbacks since the device was created.</value>
	public int Rollbacks
	{
		get
		{
			lock (_gate)
			{
				return _rollbacks;
			}
		}
	}

	/// <summary>Gets the number of saves that persisted the running configuration.</summary>
	/// <value>The saves since the device was created.</value>
	public int Saves
	{
		get
		{
			lock (_gate)
			{
				return _saves;
			}
		}
	}

	/// <summary>Gets or sets the fault that the device shows when a commit arrives.</summary>
	/// <value><see cref="InMemoryDeviceFault.None"/> (the default) for a healthy device.</value>
	/// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="InMemoryDeviceFault"/>.</exception>
	public InMemoryDeviceFault Fault
	{
		get
		{
			lock (_gate)
			{
				return _fault;
			}
		}

		set
		{
			if (!Enum.IsDefined(value))
			{
				throw new ArgumentOutOfRangeException(nameof(value), "The fault is not one of the faults of the device.");
			}

			lock (_gate)
			{
				_fault = value;
			}
		}
	}

	/// <summary>Opens a connection to the device: the character channel that a session reads and writes.</summary>
	/// <param name="time">The clock of the connection: it advances when the session waits for output and nothing is readable, and it measures the time to confirm a commit that was made with <c>commit confirmed</c>.</param>
	/// <returns>A transport that is positioned at the banner and the prompt. The caller owns it and disposes it; disposing it does not change the state of the device.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="time"/> is <see langword="null"/>.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the transport that is returned and disposes it.")]
	public IDeviceTransport Attach(ManualTimeProvider time)
	{
		ArgumentNullException.ThrowIfNull(time);

		return Open(time, port: null);
	}

	/// <summary>Restarts the device: the running configuration becomes the startup configuration, the candidate and the rollback history are lost, a commit that waited to be confirmed is not rolled back and no longer waits, and every connection is closed.</summary>
	/// <remarks>The counters, <see cref="Rejected"/>, <see cref="Ports"/> and <see cref="Fault"/> are not part of the configuration and stay as they are.</remarks>
	public void Reload()
	{
		lock (_gate)
		{
			CancelConfirmation();
			_running.Clear();
			_running.AddRange(_startup);
			_candidate.Clear();
			_history.Clear();
			CloseConnections();
		}
	}

	/// <summary>Opens a connection for the transport factory of the protocol, which records the port that the call resolved.</summary>
	/// <param name="time">The clock of the connection.</param>
	/// <param name="port">The port of the connection, or <see langword="null"/> for a connection that no call opened.</param>
	/// <returns>The transport, positioned at the banner and the prompt.</returns>
	internal InMemoryDeviceTransport Open(ManualTimeProvider time, int? port)
	{
		InMemoryDeviceTransport transport = new(this, time);
		lock (_gate)
		{
			_transports.Add(transport);
			if (port is { } value)
			{
				_ports.Add(value);
			}

			transport.Emit("Welcome\r\n" + PromptOf(transport));
		}

		return transport;
	}

	/// <summary>Answers one write of a connection: changes the state of the device as the command says and returns the text that the connection then reads.</summary>
	/// <param name="connection">The connection that wrote; its mode and its clock are the ones the command runs with.</param>
	/// <param name="write">The text the session wrote; the command is the line without its line ending.</param>
	/// <returns>The echo of the command, its output and the prompt; the prompt alone for an empty line.</returns>
	internal string Respond(InMemoryDeviceTransport connection, string write)
	{
		string line = write.TrimEnd('\r', '\n');
		string echo = line + "\r\n";

		lock (_gate)
		{
			if (line.Length == 0)
			{
				return PromptOf(connection);
			}

			return connection.InConfig ? RespondInConfig(connection, line, echo) : RespondOutsideConfig(connection, line, echo);
		}
	}

	private string RespondOutsideConfig(InMemoryDeviceTransport connection, string line, string echo)
	{
		if (line == "configure")
		{
			connection.InConfig = true;
		}

		return echo + PromptOf(connection);
	}

	private string RespondInConfig(InMemoryDeviceTransport connection, string line, string echo)
	{
		switch (line)
		{
			case "exit" or "end":
				connection.InConfig = false;
				return echo + PromptOf(connection);
			case "exit discard":
				_candidate.Clear();
				connection.InConfig = false;
				return echo + PromptOf(connection);
			case "discard":
				_candidate.Clear();
				return echo + PromptOf(connection);
			case "diff":
				return echo + string.Concat(_candidate.Select(static staged => staged + "\r\n")) + PromptOf(connection);
			case "save":
				_startup.Clear();
				_startup.AddRange(_running);
				_saves++;
				return echo + PromptOf(connection);
			case "rollback":
				return RollBackOnCommand(connection, echo);
		}

		if (line == COMMIT_KEYWORD || line.StartsWith(COMMIT_KEYWORD + " ", StringComparison.Ordinal))
		{
			return Commit(connection, line[COMMIT_KEYWORD.Length..].Trim(), echo);
		}

		if (line.StartsWith("bad ", StringComparison.Ordinal))
		{
			_rejected.Add(line);
			return echo + ERROR_REJECTED + "\r\n" + PromptOf(connection);
		}

		_candidate.Add(line);
		return echo + PromptOf(connection);
	}

	private string RollBackOnCommand(InMemoryDeviceTransport connection, string echo)
	{
		if (_history.Count == 0)
		{
			return echo + ERROR_NOTHING_TO_ROLL_BACK + "\r\n" + PromptOf(connection);
		}

		RollBack();
		return echo + "rollback complete\r\n" + PromptOf(connection);
	}

	private string Commit(InMemoryDeviceTransport connection, string options, string echo)
	{
		if (options == "check")
		{
			return echo + "check ok\r\n" + PromptOf(connection);
		}

		TimeSpan? window = null;
		if (options.StartsWith(CONFIRMED_OPTION, StringComparison.Ordinal))
		{
			if (!int.TryParse(options[CONFIRMED_OPTION.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out int minutes) || minutes < 1)
			{
				return echo + ERROR_CONFIRM_TIME + "\r\n" + PromptOf(connection);
			}

			window = TimeSpan.FromMinutes(minutes);
		}
		else if (options.Length > 0)
		{
			return echo + ERROR_COMMIT_OPTION + "\r\n" + PromptOf(connection);
		}

		if (_fault == InMemoryDeviceFault.DropBeforeCommit)
		{
			CloseConnections();
			return echo;
		}

		Apply(window, connection.Time);
		if (_fault == InMemoryDeviceFault.DropAfterCommit)
		{
			CloseConnections();
			return echo;
		}

		return echo + "commit complete\r\n" + PromptOf(connection);
	}

	// A commit confirms the commit that waited to be confirmed (its timer is cancelled and the change stays), moves the candidate to the running configuration, and, for a confirmed commit, starts the wait on the clock of the connection.
	private void Apply(TimeSpan? window, ManualTimeProvider time)
	{
		CancelConfirmation();
		_history.Add([.. _running]);
		_running.AddRange(_candidate);
		_candidate.Clear();
		_commits++;
		if (window is { } wait)
		{
			_confirmation = new PendingConfirmation(this, time, wait);
		}
	}

	// Puts the running configuration back as it was before the last commit; the caller made sure that there is one.
	private void RollBack()
	{
		CancelConfirmation();
		string[] before = _history[^1];
		_history.RemoveAt(_history.Count - 1);
		_running.Clear();
		_running.AddRange(before);
		_rollbacks++;
	}

	// The time to confirm a commit ran out. The clock may have claimed the timer just before a commit, a rollback or a reload ended that wait (and a newer commit may have started another), so the wait that the timer was armed for is compared with the
	// current one under the lock: a stale callback does nothing.
	private void ExpireConfirmation(PendingConfirmation expired)
	{
		lock (_gate)
		{
			if (ReferenceEquals(_confirmation, expired))
			{
				RollBack();
			}
		}
	}

	private void CancelConfirmation()
	{
		_confirmation?.Cancel();
		_confirmation = null;
	}

	private void CloseConnections()
	{
		foreach (InMemoryDeviceTransport transport in _transports)
		{
			transport.Close();
		}
	}

	private string PromptOf(InMemoryDeviceTransport connection) => connection.InConfig ? $"{Name}(cfg)#" : $"{Name}>";

	private IReadOnlyList<string> Copy(List<string> lines)
	{
		lock (_gate)
		{
			return [.. lines];
		}
	}

	// The wait of one commit that was made with commit confirmed: the timer that ends it, which hands the wait itself to its callback, so the callback knows which wait it was armed for.
	private sealed class PendingConfirmation
	{
		private readonly InMemoryDevice _device;

		private readonly ITimer _timer;

		public PendingConfirmation(InMemoryDevice device, ManualTimeProvider time, TimeSpan wait)
		{
			_device = device;
			_timer = time.CreateTimer(static state => ((PendingConfirmation)state!).Expire(), this, wait, Timeout.InfiniteTimeSpan);
		}

		public void Cancel() => _timer.Dispose();

		private void Expire() => _device.ExpireConfirmation(this);
	}
}
