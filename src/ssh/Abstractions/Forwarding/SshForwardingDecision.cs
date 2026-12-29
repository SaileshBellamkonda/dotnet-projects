// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Forwarding;

/// <summary>
/// The answer of a forwarding policy.
/// </summary>
/// <remarks>
/// <para>
/// With several policies, one <see cref="Deny"/> refuses; otherwise one <see cref="RequireApproval"/> holds the
/// operation; otherwise one <see cref="Allow"/> permits; otherwise the operation is refused. Nothing is forwarded
/// without a policy that allows it.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public enum SshForwardingDecision
{
	/// <summary>The policy has nothing to say about this operation.</summary>
	Abstain,

	/// <summary>The policy permits it.</summary>
	Allow,

	/// <summary>The policy refuses it, whatever another one says.</summary>
	Deny,

	/// <summary>The policy permits it only when an approver accepts; without an approver it is refused.</summary>
	RequireApproval,
}
