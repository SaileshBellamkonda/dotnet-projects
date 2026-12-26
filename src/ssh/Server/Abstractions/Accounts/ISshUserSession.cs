// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Authorization;

namespace GoldBull.Ssh.Server.Accounts;

/// <summary>The session of one logged-in user, through which work is asked for on their behalf.</summary>
/// <remarks>
/// <para>
/// What a session handler and a subsystem are given is one.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshUserSession
{
	/// <summary>Gets the authenticated user.</summary>
	/// <value>The user and how they authenticated.</value>
	SshAuthenticatedUser User { get; }
}
