// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Live;

/// <summary>How a commit is lost: the SSH connection drops at the commit line, with or without the device having applied the change.</summary>
internal enum CommitLoss
{
	/// <summary>The commit is carried out normally.</summary>
	None = 0,

	/// <summary>The connection drops when the commit line arrives; the device never sees it, so nothing is applied.</summary>
	BeforeApply = 1,

	/// <summary>The device applies the change, then the connection drops before the device confirms it: the change is in effect and the client cannot tell.</summary>
	AfterApply = 2,
}

/// <summary>
/// The faults a simulated port device injects. Commits are numbered from 1 in the order the device receives their lines, across all of its sessions, so a test picks the commit
/// of the shutdown (1) or the commit of the no-shutdown (2) of a bounce.
/// </summary>
internal sealed class PortFaults
{
	private readonly Lock _sync = new();

	private readonly Dictionary<int, CommitLoss> _commitLoss = [];

	private bool _rejectShutdown;

	private IReadOnlyList<string>? _statusText;

	/// <summary>
	/// Gets or sets whether the device refuses the shutdown line of the port under test with its own error text (the transcript simulator of the platform prints it; a Linux host
	/// prints the kernel's permission error). The line that undoes it is never refused.
	/// </summary>
	public bool RejectShutdown
	{
		get { lock (_sync) { return _rejectShutdown; } }
		set { lock (_sync) { _rejectShutdown = value; } }
	}

	/// <summary>
	/// Gets or sets the lines the device prints for its status command INSTEAD of the rendering of its interface table (<see langword="null"/> renders the table). The text is whatever the test sets: a notice,
	/// a banner or another command's output, none of which says anything about the port.
	/// </summary>
	public IReadOnlyList<string>? StatusText
	{
		get { lock (_sync) { return _statusText; } }
		set { lock (_sync) { _statusText = value; } }
	}

	/// <summary>Makes the commit with the given number get lost.</summary>
	/// <param name="commitNumber">The 1-based number of the commit line.</param>
	/// <param name="loss">How it is lost.</param>
	public void LoseCommit(int commitNumber, CommitLoss loss)
	{
		ArgumentOutOfRangeException.ThrowIfLessThan(commitNumber, 1);

		lock (_sync)
		{
			_commitLoss[commitNumber] = loss;
		}
	}

	/// <summary>Gets how the commit with the given number is treated.</summary>
	/// <param name="commitNumber">The 1-based number of the commit line.</param>
	/// <returns>The loss, or <see cref="CommitLoss.None"/>.</returns>
	public CommitLoss ForCommit(int commitNumber)
	{
		lock (_sync)
		{
			return _commitLoss.GetValueOrDefault(commitNumber);
		}
	}
}
