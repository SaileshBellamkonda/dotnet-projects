// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Policy;

namespace GoldBull.Ssh.Server.Authorization;

/// <summary>
/// What a policy says.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public enum SshAuthorizationDecision
{
	/// <summary>The policy has nothing to say.</summary>
	Abstain = 0,

	/// <summary>Allowed, unless another policy denies.</summary>
	Allow = 1,

	/// <summary>Denied.</summary>
	Deny = 2,

	/// <summary>Allowed only when the <see cref="ISshApprover"/> accepts; denied without one.</summary>
	RequireApproval = 3,
}
