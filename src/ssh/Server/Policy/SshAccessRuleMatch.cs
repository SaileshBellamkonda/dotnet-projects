// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Policy;

/// <summary>What the rules of every kind have in common.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static class SshAccessRuleMatch
{
	// A back end may take a name in any case: a restriction then still holds, and a grant does not spread.
	public static bool IsFor(string? ruleUser, string user, SshAccessRuleEffect effect) =>
		ruleUser is null || string.Equals(ruleUser, user, effect == SshAccessRuleEffect.Allow ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);

	/// <summary>Gets the decision of the rules that matched, by the effects among them.</summary>
	public static SshAuthorizationDecision Combine(bool denied, bool held, bool allowed) =>
		denied ? SshAuthorizationDecision.Deny
		: held ? SshAuthorizationDecision.RequireApproval
		: allowed ? SshAuthorizationDecision.Allow
		: SshAuthorizationDecision.Abstain;
}
