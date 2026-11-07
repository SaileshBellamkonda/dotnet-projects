// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.Approval;

/// <summary>
/// A command policy that asks for approval, under one reason code, for the requests that carry a command with a given text, and allows every other request: the test double of a policy that sends a request for approval, standing in for the policy engine.
/// </summary>
/// <param name="text">The text that a command must contain for the policy to ask for approval.</param>
/// <param name="reasonCode">The reason code under which the policy asks.</param>
internal sealed class AskingPolicy(string text, string reasonCode) : ICommandPolicy
{
	/// <inheritdoc/>
	public CommandPolicyDecision Evaluate(PolicyContext context, IReadOnlyList<string> commands)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(commands);

		return commands.Any(command => command.Contains(text, StringComparison.Ordinal))
			? CommandPolicyDecision.RequireApproval(reasonCode)
			: CommandPolicyDecision.Allow();
	}
}
