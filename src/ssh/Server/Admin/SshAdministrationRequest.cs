// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Server.Admin;

/// <summary>
/// One action an administrator asks to carry out.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshAdministrationRequest
{
	/// <summary>Gets who asks.</summary>
	/// <value>The administrator.</value>
	public required SshAdminPrincipal Principal { get; init; }

	/// <summary>Gets what they ask to do.</summary>
	/// <value>The action.</value>
	public required SshAdministrationAction Action { get; init; }

	/// <summary>Gets the session the action is on.</summary>
	/// <value><see langword="null"/> for an action on the whole server, and for a session that does not exist.</value>
	public SshServerConnectionInfo? Session { get; init; }
}
