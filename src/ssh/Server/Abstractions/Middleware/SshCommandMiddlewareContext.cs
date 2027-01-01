// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Channels;

namespace GoldBull.Ssh.Server.Middleware;

/// <summary>
/// A command that is about to run.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshCommandMiddlewareContext : SshRequestMiddlewareContext
{
	/// <summary>Gets the command that runs.</summary>
	/// <value>The forced command when one applies, otherwise the one asked for. It is untrusted.</value>
	public required string Command { get; init; }

	/// <summary>Gets whether the key of the login set the command, which then runs in place of what was asked.</summary>
	/// <value><see langword="true"/> for a forced command.</value>
	public bool Forced { get; init; }

	/// <summary>Gets the pseudo-terminal of the session.</summary>
	/// <value><see langword="null"/> when there is none.</value>
	public SshTerminalRequest? Terminal { get; init; }
}
