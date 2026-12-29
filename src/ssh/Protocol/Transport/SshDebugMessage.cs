// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Transport;

/// <summary>SSH_MSG_DEBUG from the peer, with its untrusted text already escaped.</summary>
/// <remarks>Specification: RFC 4253 section 11.3; RFC 4251 section 9.2.</remarks>
public sealed record SshDebugMessage
{
	/// <summary>Gets a value indicating whether the peer asks for the message to be shown.</summary>
	/// <value>The <c>always_display</c> field.</value>
	public required bool AlwaysDisplay { get; init; }

	/// <summary>Gets the text for a log record.</summary>
	/// <value>Every control character is a visible escape.</value>
	public required string LogText { get; init; }

	/// <summary>Gets the text for a terminal.</summary>
	/// <value>Tab and LF are kept and CR LF is turned into LF; every other control character is a visible escape.</value>
	public required string TerminalText { get; init; }
}
