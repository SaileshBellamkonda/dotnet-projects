// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;
using static GoldBull.NetTiller.Governance.PolicyEngine.PolicyRules;

namespace GoldBull.NetTiller.Governance.PolicyEngine;

public sealed partial class PolicyRuleSetTests
{
	/// <summary>
	/// Verifies that of two rules with the same specificity a denial wins over an approval and over an allowance, and an approval wins over an allowance, in whichever order the rules are listed.
	/// </summary>
	/// <param name="first">The effect of the first rule.</param>
	/// <param name="second">The effect of the second rule.</param>
	/// <param name="expected">The effect that wins.</param>
	[Theory]
	[InlineData(PolicyEffect.Allow, PolicyEffect.Deny, PolicyEffect.Deny)]
	[InlineData(PolicyEffect.Deny, PolicyEffect.Allow, PolicyEffect.Deny)]
	[InlineData(PolicyEffect.Allow, PolicyEffect.RequireApproval, PolicyEffect.RequireApproval)]
	[InlineData(PolicyEffect.RequireApproval, PolicyEffect.Allow, PolicyEffect.RequireApproval)]
	[InlineData(PolicyEffect.RequireApproval, PolicyEffect.Deny, PolicyEffect.Deny)]
	[InlineData(PolicyEffect.Deny, PolicyEffect.RequireApproval, PolicyEffect.Deny)]
	public void Decide_OfRulesWithEqualSpecificity_PrefersTheStricterEffect(PolicyEffect first, PolicyEffect second, PolicyEffect expected)
	{
		// Arrange
		PolicyRuleSet rules = SetOf(Rule(first, roles: ["operator"], commands: ["^reload"]), Rule(second, deviceTypes: ["cisco_ios"], commands: ["^reload"]));

		// Act
		PolicyVerdict verdict = rules.Decide("cisco_ios", Context(actor: Actor("operator")), ["reload"]);

		// Assert
		Assert.Equal(expected, verdict.Effect);
	}

	/// <summary>
	/// Verifies that specificity never overrides the effect: whatever the effects of two rules that a request meets, and whichever of them is the narrow one, the stricter effect wins, so that a narrow allowance cannot lift a broad denial and a narrow
	/// denial still wins over a broad allowance. A request that meets only the broad rule gets the broad effect.
	/// </summary>
	/// <param name="broad">The effect of the rule with one condition.</param>
	/// <param name="narrow">The effect of the rule with two conditions.</param>
	/// <param name="expected">The effect that wins when the request meets both.</param>
	[Theory]
	[InlineData(PolicyEffect.Deny, PolicyEffect.Allow, PolicyEffect.Deny)]
	[InlineData(PolicyEffect.Allow, PolicyEffect.Deny, PolicyEffect.Deny)]
	[InlineData(PolicyEffect.Allow, PolicyEffect.RequireApproval, PolicyEffect.RequireApproval)]
	[InlineData(PolicyEffect.RequireApproval, PolicyEffect.Allow, PolicyEffect.RequireApproval)]
	[InlineData(PolicyEffect.Deny, PolicyEffect.RequireApproval, PolicyEffect.Deny)]
	[InlineData(PolicyEffect.RequireApproval, PolicyEffect.Deny, PolicyEffect.Deny)]
	public void Decide_OfRulesWithDifferentSpecificity_PrefersTheStricterEffect_WhateverTheSpecificity(PolicyEffect broad, PolicyEffect narrow, PolicyEffect expected)
	{
		// Arrange
		PolicyRule broadRule = Rule(broad, commands: ["^reload"]);
		PolicyRule narrowRule = Rule(narrow, roles: ["admin"], commands: ["^reload"]);

		// Act
		PolicyVerdict byAdmin = SetOf(broadRule, narrowRule).Decide("cisco_ios", Context(actor: Actor("admin")), ["reload"]);
		PolicyVerdict byAdminReversed = SetOf(narrowRule, broadRule).Decide("cisco_ios", Context(actor: Actor("admin")), ["reload"]);
		PolicyVerdict byOperator = SetOf(broadRule, narrowRule).Decide("cisco_ios", Context(actor: Actor("operator")), ["reload"]);

		// Assert
		Assert.Equal(expected, byAdmin.Effect);
		Assert.Equal(expected, byAdminReversed.Effect);
		Assert.Equal(broad, byOperator.Effect);
	}

	/// <summary>
	/// Verifies the case that made the precedence a rule of safety: a denial on a command is not lifted by an allowance that has more conditions (a role and a device type), which a narrower allowance used to do.
	/// </summary>
	[Fact]
	public void Decide_WithAMoreSpecificAllowance_NeverLiftsADenial()
	{
		// Arrange
		PolicyRuleSet rules = SetOf(Rule(PolicyEffect.Deny, "policy.no-erase", commands: ["^write erase"]), Rule(PolicyEffect.Allow, roles: ["admin"], deviceTypes: ["cisco_ios"]));

		// Act
		PolicyVerdict verdict = rules.Decide("cisco_ios", Context(actor: Actor("admin")), ["write erase"]);

		// Assert
		Assert.Equal(Deny("policy.no-erase"), verdict);
	}

	/// <summary>
	/// Verifies that among the rules of the winning effect the most specific rule gives the reason code, whichever of the rules comes first in the list and whatever the order of the codes, and that a request that meets only the broad rule gets its code.
	/// </summary>
	[Fact]
	public void Decide_OfRulesOfTheSameEffectAndDifferentSpecificity_GivesTheCodeOfTheMoreSpecificRule()
	{
		// Arrange
		PolicyRule broad = Rule(PolicyEffect.Deny, "policy.aaa-broad", commands: ["^reload"]);
		PolicyRule narrow = Rule(PolicyEffect.Deny, "policy.zzz-narrow", roles: ["admin"], commands: ["^reload"]);

		// Act
		PolicyVerdict byAdmin = SetOf(broad, narrow).Decide("cisco_ios", Context(actor: Actor("admin")), ["reload"]);
		PolicyVerdict byAdminReversed = SetOf(narrow, broad).Decide("cisco_ios", Context(actor: Actor("admin")), ["reload"]);
		PolicyVerdict byOperator = SetOf(broad, narrow).Decide("cisco_ios", Context(actor: Actor("operator")), ["reload"]);

		// Assert
		Assert.Equal(Deny("policy.zzz-narrow"), byAdmin);
		Assert.Equal(Deny("policy.zzz-narrow"), byAdminReversed);
		Assert.Equal(Deny("policy.aaa-broad"), byOperator);
	}

	/// <summary>
	/// Verifies that the specificity of a rule is the number of kinds of condition it has and not the number of values in them: a rule that lists three commands has one condition, so a rule with two kinds of condition gives its code over it, and a rule with one role has
	/// as many conditions as the rule with the three commands, so the code that sorts first wins between them.
	/// </summary>
	[Fact]
	public void Decide_CountsTheKindsOfConditionOfARule_NotTheValuesInThem()
	{
		// Arrange
		PolicyRule manyValues = Rule(PolicyEffect.Deny, "policy.zzz-many-values", commands: ["^reload", "^reboot", "^halt"]);
		PolicyRule twoKinds = Rule(PolicyEffect.Deny, "policy.mmm-two-kinds", roles: ["operator"], deviceTypes: ["cisco_ios"]);
		PolicyRule oneKind = Rule(PolicyEffect.Deny, "policy.aaa-one-kind", roles: ["operator"]);

		// Act
		PolicyVerdict valuesAgainstKinds = SetOf(manyValues, twoKinds).Decide("cisco_ios", Context(actor: Actor("operator")), ["reload"]);
		PolicyVerdict oneKindAgainstOne = SetOf(manyValues, oneKind).Decide("cisco_ios", Context(actor: Actor("operator")), ["reload"]);

		// Assert
		Assert.Equal(Deny("policy.mmm-two-kinds"), valuesAgainstKinds);
		Assert.Equal(Deny("policy.aaa-one-kind"), oneKindAgainstOne);
	}

	/// <summary>
	/// Verifies that a rule with no condition that denies denies every request and cannot be lifted by an allowance, whatever the allowance names: a list of what is allowed is not written with a denial and allowances, but with <see cref="PolicyEngineOptions.DefaultEffect"/>.
	/// </summary>
	/// <param name="command">The command.</param>
	[Theory]
	[InlineData("show clock")]
	[InlineData("show version")]
	[InlineData("reload")]
	public void Decide_WithACatchAllDenial_DeniesEverything_AndNoAllowanceLiftsIt(string command)
	{
		// Arrange
		PolicyRuleSet rules = SetOf(Rule(PolicyEffect.Deny, "policy.not-allowed"), Rule(PolicyEffect.Allow, roles: ["operator"], deviceTypes: ["cisco_ios"], commands: ["^show "]));

		// Act
		PolicyVerdict verdict = rules.Decide("cisco_ios", Context(actor: Actor("operator")), [command]);

		// Assert
		Assert.Equal(Deny("policy.not-allowed"), verdict);
	}

	/// <summary>
	/// Verifies that a list of what is allowed, which is the default effect of a denial and rules that allow, allows what an allowing rule matches and denies the rest with the code <c>policy.denied</c>, and that a rule that denies or asks for approval still wins over an allowing rule.
	/// </summary>
	/// <param name="command">The command.</param>
	/// <param name="expected">The verdict.</param>
	[Theory]
	[InlineData("show clock", PolicyEffect.Allow)]
	[InlineData("show version", PolicyEffect.Allow)]
	[InlineData("reload", PolicyEffect.Deny)]
	[InlineData("configure terminal", PolicyEffect.Deny)]
	[InlineData("show running-config", PolicyEffect.Deny)]
	[InlineData("show tech-support", PolicyEffect.RequireApproval)]
	public void Decide_WithTheDefaultEffectOfADenial_AllowsOnlyWhatARuleAllows(string command, PolicyEffect expected)
	{
		// Arrange
		PolicyRuleSet rules = AllowListOf(
			Rule(PolicyEffect.Allow, "policy.read-only", commands: ["^show "]),
			Rule(PolicyEffect.Deny, "policy.secrets", commands: ["running-config"]),
			Rule(PolicyEffect.RequireApproval, "policy.window", commands: ["tech-support"]));

		// Act
		PolicyVerdict verdict = rules.Decide("cisco_ios", Context(), [command]);

		// Assert
		Assert.Equal(expected, verdict.Effect);
		Assert.Equal(
			expected switch
			{
				PolicyEffect.Allow => "policy.read-only",
				PolicyEffect.RequireApproval => "policy.window",
				_ => command == "show running-config" ? "policy.secrets" : DENIED,
			},
			verdict.ReasonCode);
	}

	/// <summary>
	/// Verifies the default effect when no rule matches: an allowance with the code <c>policy.allowed</c> by default, a denial with the code <c>policy.denied</c> when the option says so, whatever the commands, and the same for a request with no command; a rule that matches
	/// decides over the default in both directions.
	/// </summary>
	[Fact]
	public void Decide_WhenNoRuleMatches_GivesTheDefaultEffect()
	{
		// Arrange
		PolicyRuleSet allowing = SetOf(Rule(PolicyEffect.Deny, commands: ["^reload"]));
		PolicyRuleSet denying = AllowListOf(Rule(PolicyEffect.Allow, commands: ["^show "]));
		PolicyRuleSet nothing = AllowListOf();

		// Act
		PolicyVerdict allowedByDefault = allowing.Decide("linux", Context(), ["show clock"]);
		PolicyVerdict deniedByDefault = denying.Decide("linux", Context(), ["reload"]);
		PolicyVerdict allowedByARule = denying.Decide("linux", Context(), ["show clock"]);
		PolicyVerdict deniedByARule = allowing.Decide("linux", Context(), ["reload"]);
		PolicyVerdict noCommandAllowed = allowing.Decide("linux", Context(), []);
		PolicyVerdict noCommandDenied = denying.Decide("linux", Context(), []);
		PolicyVerdict emptyDenied = nothing.Decide("linux", Context(), ["show clock"]);

		// Assert
		Assert.Equal(Allow(), allowedByDefault);
		Assert.Equal(Deny(), deniedByDefault);
		Assert.Equal(Allow(), allowedByARule);
		Assert.Equal(Deny(), deniedByARule);
		Assert.Equal(Allow(), noCommandAllowed);
		Assert.Equal(Deny(), noCommandDenied);
		Assert.Equal(Deny(), emptyDenied);
	}

	/// <summary>
	/// Verifies that rules of one effect and one specificity with different reason codes give the code that sorts first, whatever their order in the list.
	/// </summary>
	[Fact]
	public void Decide_OfRulesWithTheSameEffectAndDifferentCodes_GivesTheFirstCodeInOrdinalOrder_WhateverTheListOrder()
	{
		// Arrange
		PolicyRule zeta = Rule(PolicyEffect.Deny, "policy.zeta", commands: ["^reload"]);
		PolicyRule alpha = Rule(PolicyEffect.Deny, "policy.alpha", commands: ["^reload"]);
		PolicyRule plain = Rule(PolicyEffect.Deny, commands: ["^reload"]);

		// Act
		PolicyVerdict forward = SetOf(zeta, alpha, plain).Decide("linux", Context(), ["reload"]);
		PolicyVerdict backward = SetOf(plain, alpha, zeta).Decide("linux", Context(), ["reload"]);

		// Assert
		Assert.Equal(Deny("policy.alpha"), forward);
		Assert.Equal(Deny("policy.alpha"), backward);
	}
}
