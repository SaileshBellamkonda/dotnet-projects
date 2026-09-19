// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// The engine as a session write gate: it judges the exact text that a session is about to write, with the context of the call when the session has one.
/// </summary>
/// <remarks>
/// <para>
/// The text of every write of the request is judged as a command is, with the white space around it trimmed (a raw write ends with a line break). The gate is asked, never waited for, so it decides at once and does not observe its token.
/// </para>
/// <para>
/// A gate cannot ask anyone for an approval, and the hooks are asked before the session exists. A write that a rule sends for approval is therefore allowed only when the approval of the code of its own rule was given: a policy asked for it at the preflight, and every hook
/// allowed the call and confirmed the code (<see cref="PolicyContext.ApprovedReasonCodes"/>). Each write is judged on its own, so an approval of one code does not cover a write under another. Otherwise, and when the session has no context, the write is refused with the code
/// <see cref="NOT_GRANTED_CODE"/>, which does not read as a request that is still pending: nobody was asked, as is the case for the commands of a caller-defined operation, of a session that was opened by hand, and of an upload, for which the gate is asked before the hooks. A denial
/// is refused with the code of its rule before a write that is not approved is.
/// </para>
/// </remarks>
/// <param name="rules">The compiled rules.</param>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
	Justification = "This class is instantiated via dependency injection and used as the implementation of ISessionWriteGate, so it is not actually unused.")]
internal sealed class PolicyEngineWriteGate(PolicyRuleSet rules) : ISessionWriteGate
{
	/// <summary>The reason code of a write that a rule sends for approval when the approval of its code was not given.</summary>
	internal const string NOT_GRANTED_CODE = "policy.approval-not-granted";

	/// <inheritdoc/>
	public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(request);

		// Every write is judged on its own, with the code of its own rule: an approval of one code does not cover a write under another. A denial is refused with its own code before a write that is not approved is.
		IReadOnlyList<string> approved = request.Operation?.ApprovedReasonCodes ?? [];
		CommandPolicyDecision? unapproved = null;
		foreach (GatedWrite write in request.Writes)
		{
			PolicyVerdict verdict = rules.Decide(request.DeviceType, request.Operation, [write.Text]);
			switch (verdict.Effect)
			{
				case PolicyEffect.Deny:
					return ValueTask.FromResult(CommandPolicyDecision.Deny(verdict.ReasonCode));
				case PolicyEffect.RequireApproval when !approved.Contains(verdict.ReasonCode, StringComparer.Ordinal):
					unapproved ??= CommandPolicyDecision.Deny(NOT_GRANTED_CODE);
					break;
				default:
					break;
			}
		}

		return ValueTask.FromResult(unapproved ?? CommandPolicyDecision.Allow());
	}
}
