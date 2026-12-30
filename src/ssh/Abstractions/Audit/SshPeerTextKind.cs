// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Audit;

/// <summary>
/// What a piece of text from a peer is, for <see cref="ISshPeerTextFilter"/>.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public enum SshPeerTextKind
{
	/// <summary>The software version in the identification line of the peer.</summary>
	SoftwareVersion,

	/// <summary>The description the peer gave when it ended the connection.</summary>
	DisconnectDescription,

	/// <summary>The name of the service a client asked a server for.</summary>
	ServiceName,

	/// <summary>The text of a debug message of the peer.</summary>
	DebugMessage,
}
