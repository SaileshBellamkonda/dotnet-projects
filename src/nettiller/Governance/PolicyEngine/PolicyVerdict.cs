// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// What the rules of the engine decided for a request: an effect and the reason code that goes with it.
/// </summary>
/// <param name="Effect">What the engine does with the request.</param>
/// <param name="ReasonCode">The reason code of the decision: the code of the rule that decided, or the code of <see cref="CommandPolicyDecision.ALLOWED_CODE"/> when no rule matched.</param>
internal readonly record struct PolicyVerdict(PolicyEffect Effect, string ReasonCode)
{
	/// <summary>Gets the verdict of a request that no rule matched.</summary>
	/// <value>An allowance with the code <see cref="CommandPolicyDecision.ALLOWED_CODE"/>.</value>
	internal static PolicyVerdict Allowed { get; } = new(PolicyEffect.Allow, CommandPolicyDecision.ALLOWED_CODE);
}
