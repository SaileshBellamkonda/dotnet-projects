// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Authorization;

/// <summary>
/// What kind of thing is authorized.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4254 sections 4, 5 and 6.
/// </para>
/// </remarks>
public enum SshAuthorizationKind
{
	/// <summary>
	/// Logging in, asked when the required methods have passed. Authentication fails unless a policy allows the login or
	/// holds it for approval, and none denies it.
	/// </summary>
	Login = 0,

	/// <summary>Opening a channel.</summary>
	ChannelOpen = 1,

	/// <summary>A request on a channel.</summary>
	ChannelRequest = 2,

	/// <summary>A request for the connection.</summary>
	GlobalRequest = 3,
}
