// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// How an SSH channel ended, as far as the remote side reported it.
/// </summary>
/// <remarks>
/// A command reports its exit status or the signal that ended it only when it finishes, so this value is available at the end of an exec channel and not before. A subsystem or a TCP channel
/// reports neither.
/// </remarks>
public sealed record SshChannelExit
{
	/// <summary>Gets the exit status of the command.</summary>
	/// <value>The status, or <see langword="null"/> when the command was ended by a signal or the channel reports none.</value>
	public int? ExitStatus { get; init; }

	/// <summary>Gets the name of the signal that ended the command.</summary>
	/// <value>The signal name without the <c>SIG</c> prefix (for example <c>TERM</c>), or <see langword="null"/> when no signal ended it.</value>
	public string? ExitSignal { get; init; }
}
