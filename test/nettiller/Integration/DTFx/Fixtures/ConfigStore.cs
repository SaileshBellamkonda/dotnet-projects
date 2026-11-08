// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// How a simulated commit-model device treats the <c>commit</c> command while a test wants the outcome of a commit to be unknown to the client.
/// </summary>
internal enum CommitFault
{
	/// <summary>Commits behave normally.</summary>
	None = 0,

	/// <summary>The device never sees the command (a hung session): nothing is committed and nothing is answered.</summary>
	NeverExecuted = 1,

	/// <summary>The device executes the commit but the answer never reaches the client: the change is active and the client cannot tell.</summary>
	ExecutedButSilent = 2,
}

/// <summary>
/// The state of one simulated device that survives its connections. Every activity of an orchestration opens a new SSH connection and the transcript simulators
/// start from scratch on each one, so what a push changed (and what a later read, verification or read-back must see) lives here.
/// </summary>
internal sealed class ConfigStore
{
	private readonly Lock _sync = new();

	private readonly List<string> _lines = [];

	private readonly List<string> _commits = [];

	private readonly HashSet<string> _rejected = new(StringComparer.Ordinal);

	private int _saves;

	private int _reads;

	private int _readinessReads;

	private int _pendingReadinessReads;

	private CommitFault _fault;

	/// <summary>Gets or sets whether the device silently ignores what is written to it (a read-only disk): the commands succeed and change nothing.</summary>
	public bool IgnoreWrites { get; set; }

	/// <summary>Gets or sets how the device treats a commit; changing it takes effect on the next commit.</summary>
	public CommitFault Fault
	{
		get { lock (_sync) { return _fault; } }
		set { lock (_sync) { _fault = value; } }
	}

	/// <summary>Gets or sets how many reads of the readiness probe (see <see cref="ReadReadiness"/>) answer that the device is not ready yet, before it is; zero means it is ready at once.</summary>
	public int PendingReadinessReads
	{
		get { lock (_sync) { return _pendingReadinessReads; } }
		set { lock (_sync) { _pendingReadinessReads = value; } }
	}

	/// <summary>Gets how many times the readiness probe was read (across all connections): a count kept by the device, so a test can compare it with what the orchestration says it asked.</summary>
	public int ReadinessReads
	{
		get { lock (_sync) { return _readinessReads; } }
	}

	/// <summary>Gets the configuration lines that are active now, in the order they were applied.</summary>
	public IReadOnlyList<string> Lines
	{
		get { lock (_sync) { return [.. _lines]; } }
	}

	/// <summary>Gets the commit commands the device executed (across all connections).</summary>
	public IReadOnlyList<string> Commits
	{
		get { lock (_sync) { return [.. _commits]; } }
	}

	/// <summary>Gets how many times the device saved its configuration.</summary>
	public int Saves
	{
		get { lock (_sync) { return _saves; } }
	}

	/// <summary>Gets the configuration lines the device refuses.</summary>
	public IReadOnlyCollection<string> Rejected
	{
		get { lock (_sync) { return [.. _rejected]; } }
	}

	/// <summary>Adds a configuration line the device refuses.</summary>
	/// <param name="line">The line, as typed.</param>
	public void Reject(string line)
	{
		lock (_sync)
		{
			_ = _rejected.Add(line);
		}
	}

	/// <summary>Makes a configuration line active. A <c>no X</c> or <c>delete X</c> line removes the line it negates; a line that is already active changes nothing.</summary>
	/// <param name="line">The line, as typed.</param>
	public void Apply(string line)
	{
		ArgumentNullException.ThrowIfNull(line);

		lock (_sync)
		{
			if (line.StartsWith("no ", StringComparison.Ordinal))
			{
				RemoveMatching(line["no ".Length..]);
			}
			else if (line.StartsWith("delete ", StringComparison.Ordinal))
			{
				RemoveMatching("set " + line["delete ".Length..]);
			}
			else if (!_lines.Contains(line))
			{
				_lines.Add(line);
			}
		}
	}

	/// <summary>Removes every active line that contains a text (what the simulated <c>sed -i '/text/d'</c> does).</summary>
	/// <param name="text">The text.</param>
	public void RemoveContaining(string text)
	{
		lock (_sync)
		{
			_ = _lines.RemoveAll(line => line.Contains(text, StringComparison.Ordinal));
		}
	}

	/// <summary>Records a commit.</summary>
	/// <param name="command">The commit command.</param>
	public void RecordCommit(string command)
	{
		lock (_sync)
		{
			_commits.Add(command);
		}
	}

	/// <summary>Records a save.</summary>
	public void RecordSave()
	{
		lock (_sync)
		{
			_saves++;
		}
	}

	/// <summary>Counts a read of the configuration and returns the count (simulated volatile lines change with it).</summary>
	/// <returns>The number of reads including this one.</returns>
	public int NextRead()
	{
		lock (_sync)
		{
			return ++_reads;
		}
	}

	/// <summary>
	/// Counts a read of the readiness probe and tells whether the device is ready for it: the first <see cref="PendingReadinessReads"/> reads are not ready, later ones are. It lets a
	/// test drive a verification that passes on an attempt of its own choosing, whatever the latency of the connections that make the attempts.
	/// </summary>
	/// <returns><see langword="true"/> when the device is ready.</returns>
	public bool ReadReadiness()
	{
		lock (_sync)
		{
			return ++_readinessReads > _pendingReadinessReads;
		}
	}

	/// <summary>Gets whether an active line contains a text.</summary>
	/// <param name="text">The text.</param>
	/// <returns><see langword="true"/> when some active line contains it.</returns>
	public bool Contains(string text) => Lines.Any(line => line.Contains(text, StringComparison.Ordinal));

	private void RemoveMatching(string prefix) =>
		_ = _lines.RemoveAll(line => string.Equals(line, prefix, StringComparison.Ordinal) || line.StartsWith(prefix + " ", StringComparison.Ordinal) || string.Equals(prefix, line, StringComparison.Ordinal));
}
