// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Channels;

/// <summary>
/// A request for a pseudo-terminal.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 sections 6.2 and 8.
/// </para>
/// </remarks>
public sealed class SshTerminalRequest
{
	/// <summary>Gets the terminal type, such as <c>xterm</c>.</summary>
	/// <value>Untrusted on a server.</value>
	public required string Type { get; init; }

	/// <summary>Gets the size.</summary>
	/// <value>All zero when none is given.</value>
	public SshTerminalSize Size { get; init; }

	/// <summary>Gets the modes.</summary>
	/// <value>In the order they were given.</value>
	public IReadOnlyList<SshTerminalMode> Modes { get; init; } = [];
}
