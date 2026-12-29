// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>
/// Whether a connection may take over a session.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public enum SshSessionAttachDecision
{
	/// <summary>No decision could be made: a policy failed, or the server takes nothing now.</summary>
	Unavailable = 0,

	/// <summary>A policy refuses it.</summary>
	Refused = 1,

	/// <summary>It is held for approval and no approval was given.</summary>
	NotApproved = 2,

	/// <summary>It may.</summary>
	Allowed = 3,
}
