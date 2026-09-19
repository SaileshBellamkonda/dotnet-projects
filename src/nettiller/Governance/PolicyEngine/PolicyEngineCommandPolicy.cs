// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// The engine as a command policy: it judges the commands of a request next to the preflight of the client, with the context of the call.
/// </summary>
/// <remarks>
/// <para>
/// An allowance is an allowance, a denial is a denial with the code of the rule, and a request for approval is the decision that is not allowed and asks for approval (<see cref="CommandPolicyDecision.RequireApproval"/>), which the client does not refuse: it notes the code on the
/// operation, and the approval hooks decide. The decision holds a reason code only, never a command or a pattern.
/// </para>
/// </remarks>
/// <param name="rules">The compiled rules.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of ICommandPolicy, so it is not actually unused.")]
internal sealed class PolicyEngineCommandPolicy(PolicyRuleSet rules) : ICommandPolicy
{
	/// <inheritdoc/>
	public CommandPolicyDecision Evaluate(PolicyContext context, IReadOnlyList<string> commands)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(commands);

		PolicyVerdict verdict = rules.Decide(context.DeviceType, context, commands);
		return verdict.Effect switch
		{
			PolicyEffect.Allow => CommandPolicyDecision.Allow(verdict.ReasonCode),
			PolicyEffect.RequireApproval => CommandPolicyDecision.RequireApproval(verdict.ReasonCode),
			_ => CommandPolicyDecision.Deny(verdict.ReasonCode),
		};
	}
}
