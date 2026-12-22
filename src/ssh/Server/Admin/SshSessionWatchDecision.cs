// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Admin;

/// <summary>
/// Whether a session may be watched, and whether its user is told.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshSessionWatchDecision
{
	/// <summary>Gets whether the watch is allowed.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool Allowed { get; init; }

	/// <summary>Gets whether the user of the session gets a notice of the watch.</summary>
	/// <value><see langword="true"/> by default.</value>
	public bool TellUser { get; init; } = true;
}
