// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Policy;

/// <summary>
/// What a matching access rule does.
/// </summary>
/// <remarks>
/// <para>
/// A rule that denies wins over every other rule, and a rule that requires approval wins over one that allows.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public enum SshAccessRuleEffect
{
	/// <summary>Refuse.</summary>
	Deny = 0,

	/// <summary>Carry out.</summary>
	Allow = 1,

	/// <summary>Hold until the approver of the server accepts.</summary>
	RequireApproval = 2,
}
