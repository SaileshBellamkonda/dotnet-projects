// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Authority;

/// <summary>Where one connection stands with its authority. Only the authority moves it, and never back.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal enum SshAuthorityState
{
	/// <summary>Nobody has logged in.</summary>
	BeforeLogin,

	/// <summary>Every required method, the account checks and the audit of the login have succeeded.</summary>
	LoggedIn,

	/// <summary>The connection is ending; no request is taken any more.</summary>
	Closing,
}
