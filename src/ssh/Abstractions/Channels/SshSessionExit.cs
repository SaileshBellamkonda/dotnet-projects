// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Channels;

/// <summary>
/// How a remote program ended.
/// </summary>
/// <remarks>
/// <para>
/// A program ends with a status or with a signal. With neither set the peer did not say, which is not a success.
/// </para>
/// <para>
/// Specification: RFC 4254 section 6.10.
/// </para>
/// </remarks>
public sealed class SshSessionExit
{
	/// <summary>Gets the exit status.</summary>
	/// <value><see langword="null"/> when the program was ended by a signal or the peer did not say.</value>
	public uint? ExitStatus { get; init; }

	/// <summary>Gets the signal that ended the program.</summary>
	/// <value>A name without <c>SIG</c>, such as those of <see cref="SshSignalNames"/>, or <see langword="null"/>.</value>
	public string? SignalName { get; init; }

	/// <summary>Gets a value that indicates whether a core was dumped.</summary>
	/// <value>Set with a signal only.</value>
	public bool CoreDumped { get; init; }

	/// <summary>Gets the text that came with a signal.</summary>
	/// <value>Untrusted on a client; empty when there is none.</value>
	public string ErrorMessage { get; init; } = string.Empty;
}
