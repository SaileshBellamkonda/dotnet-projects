// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Live;

/// <summary>One line the simulated device received.</summary>
/// <param name="Session">The 1-based position of the SSH session that carried it.</param>
/// <param name="Text">The line, as typed (without its terminator).</param>
/// <param name="InConfig">Whether the device was in configuration mode when it arrived (for a Linux host: whether it is a configuration command).</param>
internal sealed record PortDeviceLine(int Session, string Text, bool InConfig);

/// <summary>
/// What a simulated port device was sent, across all of its SSH sessions: the lines in order, the configuration among them, and how many commits it executed. The scenario
/// matrix asserts the ordered configuration lines and the commit count, never a whole transcript: terminal set-up, guard reads and verification polls are not asserted.
/// </summary>
internal sealed class PortDeviceLog
{
	private static readonly HashSet<string> _modeEntryLines = new(StringComparer.Ordinal) { "configure", "configure terminal", "system-view", "sudo -s", "enter candidate private" };

	// Lines of the driver's own configuration-mode wrapper, which are not configuration: leaving the mode (SR Linux: dropping the private candidate with "discard stay", then
	// "enter running"), the terminal and console settings a driver sets inside it, and the read of a shared candidate before the first line.
	private static readonly HashSet<string> _wrapperLines = new(StringComparer.Ordinal)
	{
		"end", "exit", "quit", "return", "abort", "exit discard", "exit configuration-mode", "terminal width 511", "terminal length 0", "set output standard", "set output more", "config system console",
		"discard stay", "enter running", "show | compare", "run show config diff",
	};

	private readonly Lock _sync = new();

	private readonly List<PortDeviceLine> _lines = [];

	private int _sessions;

	private int _commitAttempts;

	private int _commitsExecuted;

	/// <summary>Gets every line the device received, in the order it arrived.</summary>
	public IReadOnlyList<PortDeviceLine> Lines
	{
		get { lock (_sync) { return [.. _lines]; } }
	}

	/// <summary>
	/// Gets the configuration lines the device received, in order: the lines typed in configuration mode, except the lines of the driver's own wrapper (the lines that leave the
	/// mode, <c>terminal width 511</c>, the FortiOS console output mode, the read of a shared candidate) and the commit lines, which <see cref="CommitAttempts"/> and <see cref="CommitsExecuted"/> count. A refused line is in it: the device received it.
	/// </summary>
	public IReadOnlyList<string> ConfigLines => [.. Lines.Where(static line => line.InConfig && !IsWrapperOrCommit(line.Text)).Select(static line => line.Text)];

	/// <summary>Gets the lines that enter configuration mode (<c>configure terminal</c>, <c>system-view</c>, <c>sudo -s</c>, ...): the vendor's configuration-mode wrapper.</summary>
	public IReadOnlyList<string> ModeEntries => [.. Lines.Where(static line => !line.InConfig && IsModeEntry(line.Text)).Select(static line => line.Text)];

	/// <summary>Gets how many SSH sessions the device served.</summary>
	public int Sessions
	{
		get { lock (_sync) { return _sessions; } }
	}

	/// <summary>Gets how many commit lines the device received, including those a fault swallowed before the device saw them.</summary>
	public int CommitAttempts
	{
		get { lock (_sync) { return _commitAttempts; } }
	}

	/// <summary>Gets how many commits the device executed (a commit whose answer was lost after it was applied counts; one that never reached the device does not).</summary>
	public int CommitsExecuted
	{
		get { lock (_sync) { return _commitsExecuted; } }
	}

	/// <summary>Starts a session.</summary>
	/// <returns>The 1-based position of the session.</returns>
	public int StartSession()
	{
		lock (_sync)
		{
			return ++_sessions;
		}
	}

	/// <summary>Records a line.</summary>
	/// <param name="session">The session that carried it.</param>
	/// <param name="text">The line.</param>
	/// <param name="inConfig">Whether it is a configuration line.</param>
	public void Record(int session, string text, bool inConfig)
	{
		ArgumentNullException.ThrowIfNull(text);

		lock (_sync)
		{
			_lines.Add(new PortDeviceLine(session, text, inConfig));
		}
	}

	/// <summary>Counts a commit line that reached the device or was swallowed in front of it.</summary>
	/// <returns>The 1-based number of the commit line.</returns>
	public int CountCommitAttempt()
	{
		lock (_sync)
		{
			return ++_commitAttempts;
		}
	}

	/// <summary>Counts a commit that the device executed.</summary>
	public void CountCommitExecuted()
	{
		lock (_sync)
		{
			_commitsExecuted++;
		}
	}

	/// <summary>Tells whether a line belongs to the driver's own wrapper of configuration mode (it leaves the mode, or sets a terminal or console option) or commits.</summary>
	/// <param name="text">The line.</param>
	/// <returns><see langword="true"/> for a line that is not configuration.</returns>
	public static bool IsWrapperOrCommit(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		return _wrapperLines.Contains(text) || IsCommit(text);
	}

	// SR Linux: the driver names the candidate of each session.
	private static bool IsModeEntry(string text) => _modeEntryLines.Contains(text) || text.StartsWith("enter candidate private name ", StringComparison.Ordinal);

	/// <summary>Tells whether a line is a commit.</summary>
	/// <param name="text">The line.</param>
	/// <returns><see langword="true"/> for a line that starts with <c>commit</c> as a word.</returns>
	public static bool IsCommit(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		return text.Equals("commit", StringComparison.Ordinal) || text.StartsWith("commit ", StringComparison.Ordinal);
	}
}
