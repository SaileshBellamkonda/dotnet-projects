// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>
/// What a password check or change found.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4252 section 8.
/// </para>
/// </remarks>
public enum SshPasswordStatus
{
	/// <summary>The password is wrong, or was not changed.</summary>
	Rejected = 0,

	/// <summary>The password is right, or was changed.</summary>
	Accepted = 1,

	/// <summary>A new password is needed.</summary>
	ChangeRequired = 2,
}
