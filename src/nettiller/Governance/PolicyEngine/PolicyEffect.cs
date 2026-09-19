// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// What a rule of the policy engine does with a request that it matches.
/// </summary>
/// <remarks>
/// <para>
/// When several rules match one request, the most specific one decides (see <see cref="PolicyRule"/>), and on equal specificity a denial wins over a request for approval and a request for approval wins over an allowance.
/// </para>
/// </remarks>
public enum PolicyEffect
{
	/// <summary>The request may go on.</summary>
	Allow = 0,

	/// <summary>The request is refused.</summary>
	Deny = 1,

	/// <summary>The request may go on only when the approval hooks of the container allow it (see <see cref="CommandPolicyDecision.RequireApproval"/>).</summary>
	RequireApproval = 2,
}
