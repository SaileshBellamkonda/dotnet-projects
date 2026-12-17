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
	/// Verifies that a request with several commands is as restricted as its most restricted command, whatever the order of the commands, and that a denial wins over an approval across commands.
	/// </summary>
	/// <param name="commands">The commands.</param>
	/// <param name="expected">The effect of the request.</param>
	[Theory]
	[MemberData(nameof(CommandRows))]
	public void Decide_OfSeveralCommands_IsAsRestrictedAsTheMostRestrictedCommand(string[] commands, PolicyEffect expected)
	{
		// Arrange
		PolicyRuleSet rules = SetOf(Rule(PolicyEffect.Deny, commands: ["^reload"]), Rule(PolicyEffect.RequireApproval, commands: ["^write "]));

		// Act
		PolicyVerdict verdict = rules.Decide("cisco_ios", Context(), commands);

		// Assert
		Assert.Equal(expected, verdict.Effect);
	}

	/// <summary>
	/// Verifies that every command of a request is judged on its own, so that in a list of what is allowed a request is allowed only when every command is, and the first command that is not allowed gives the code.
	/// </summary>
	[Fact]
	public void Decide_OfSeveralCommands_JudgesEachCommandOnItsOwn()
	{
		// Arrange
		PolicyRuleSet rules = AllowListOf(Rule(PolicyEffect.Allow, commands: ["^show "]));

		// Act
		PolicyVerdict allowed = rules.Decide("cisco_ios", Context(), ["show clock", "show version"]);
		PolicyVerdict denied = rules.Decide("cisco_ios", Context(), ["show clock", "reload"]);

		// Assert
		Assert.Equal(Allow(), allowed);
		Assert.Equal(Deny(), denied);
	}

	/// <summary>
	/// Verifies which reason code a request gets when several of its commands are equally restricted: the code of the first of them, whichever order the commands come in, for denials and for allowances alike.
	/// </summary>
	[Fact]
	public void Decide_OfSeveralEquallyRestrictedCommands_GivesTheCodeOfTheFirst()
	{
		// Arrange
		PolicyRuleSet denials = SetOf(Rule(PolicyEffect.Deny, "policy.zeta", commands: ["^a"]), Rule(PolicyEffect.Deny, "policy.alpha", commands: ["^b"]));
		PolicyRuleSet allowances = SetOf(Rule(PolicyEffect.Allow, "policy.fine-a", commands: ["^a"]), Rule(PolicyEffect.Allow, "policy.fine-b", commands: ["^b"]));

		// Act
		PolicyVerdict denialsForward = denials.Decide("linux", Context(), ["a1", "b1"]);
		PolicyVerdict denialsBackward = denials.Decide("linux", Context(), ["b1", "a1"]);
		PolicyVerdict allowancesForward = allowances.Decide("linux", Context(), ["a1", "b1"]);
		PolicyVerdict allowancesBackward = allowances.Decide("linux", Context(), ["b1", "a1"]);

		// Assert
		Assert.Equal(Deny("policy.zeta"), denialsForward);
		Assert.Equal(Deny("policy.alpha"), denialsBackward);
		Assert.Equal(Allow("policy.fine-a"), allowancesForward);
		Assert.Equal(Allow("policy.fine-b"), allowancesBackward);
	}

	/// <summary>
	/// Verifies that a request whose commands need approval under one code asks for it under that code, that a request whose commands need approval under different codes is refused with the code <c>policy.approval-mixed</c> because one approval cannot
	/// stand for two codes and the write gate would refuse the later command after the earlier one ran, and that a denial in the request wins over that refusal and gives its own code.
	/// </summary>
	[Fact]
	public void Decide_OfCommandsThatNeedApprovalUnderDifferentCodes_RefusesTheRequestAsMixed()
	{
		// Arrange
		PolicyRuleSet rules = SetOf(
			Rule(PolicyEffect.RequireApproval, "policy.window-a", commands: ["^a"]),
			Rule(PolicyEffect.RequireApproval, "policy.window-b", commands: ["^b"]),
			Rule(PolicyEffect.Deny, "policy.no-c", commands: ["^c"]));

		// Act
		PolicyVerdict same = rules.Decide("linux", Context(), ["a1", "a2", "show clock"]);
		PolicyVerdict mixed = rules.Decide("linux", Context(), ["a1", "show clock", "b1"]);
		PolicyVerdict mixedBackward = rules.Decide("linux", Context(), ["b1", "a1"]);
		PolicyVerdict denied = rules.Decide("linux", Context(), ["a1", "b1", "c1"]);

		// Assert
		Assert.Equal(Approval("policy.window-a"), same);
		Assert.Equal(Deny("policy.approval-mixed"), mixed);
		Assert.Equal(Deny("policy.approval-mixed"), mixedBackward);
		Assert.Equal(Deny("policy.no-c"), denied);
		Assert.Equal("policy.approval-mixed", PolicyRuleSet.MIXED_APPROVAL_CODE);
	}

	/// <summary>
	/// Verifies that one command that meets two rules that ask for approval under different codes is not a mixed request: the more specific rule gives the code, as it does for any rule of the winning effect.
	/// </summary>
	[Fact]
	public void Decide_OfOneCommandThatMeetsTwoRequestsForApproval_GivesTheCodeOfTheMoreSpecificRule()
	{
		// Arrange
		PolicyRuleSet rules = SetOf(Rule(PolicyEffect.RequireApproval, "policy.aaa-broad", commands: ["^write "]), Rule(PolicyEffect.RequireApproval, "policy.zzz-narrow", roles: ["operator"], commands: ["^write "]));

		// Act
		PolicyVerdict verdict = rules.Decide("linux", Context(actor: Actor("operator")), ["write memory", "write memory"]);

		// Assert
		Assert.Equal(Approval("policy.zzz-narrow"), verdict);
	}

	/// <summary>
	/// Verifies that a call without a context (a session that was built by hand) is judged on the device type alone for what it can know: a denial or an approval with a condition that needs the context applies, and an allowance with such a condition does not.
	/// </summary>
	/// <param name="effect">The effect of the rule.</param>
	/// <param name="applies">Whether the rule applies without a context.</param>
	[Theory]
	[InlineData(PolicyEffect.Deny, true)]
	[InlineData(PolicyEffect.RequireApproval, true)]
	[InlineData(PolicyEffect.Allow, false)]
	public void Decide_WithoutAContext_AppliesAConditionThatNeedsTheContextOnlyToARestriction(PolicyEffect effect, bool applies)
	{
		// Arrange
		PolicyRuleSet byRole = SetOf(Rule(effect, roles: ["operator"], commands: ["^show"]));
		PolicyRuleSet bySite = SetOf(Rule(effect, sites: [@"\.lon1\."], commands: ["^show"]));
		PolicyRuleSet byOperation = SetOf(Rule(effect, operations: [DeviceOperationKind.SendConfig], commands: ["^show"]));

		// Act
		PolicyEffect[] effects = [byRole.Decide("cisco_ios", null, ["show clock"]).Effect, bySite.Decide("cisco_ios", null, ["show clock"]).Effect, byOperation.Decide("cisco_ios", null, ["show clock"]).Effect];

		// Assert
		Assert.Equal(applies ? [effect, effect, effect] : [PolicyEffect.Allow, PolicyEffect.Allow, PolicyEffect.Allow], effects);
	}

	/// <summary>
	/// Verifies that a call without a context still meets the device type condition from the type that it is given, and the command condition from its text.
	/// </summary>
	[Fact]
	public void Decide_WithoutAContext_StillJudgesTheDeviceTypeAndTheCommand()
	{
		// Arrange
		PolicyRuleSet rules = SetOf(Rule(PolicyEffect.Deny, deviceTypes: ["cisco_ios"], commands: ["^reload"]));

		// Act
		PolicyVerdict matching = rules.Decide("cisco_ios", null, ["reload"]);
		PolicyVerdict otherType = rules.Decide("cisco_nxos", null, ["reload"]);
		PolicyVerdict otherCommand = rules.Decide("cisco_ios", null, ["show clock"]);

		// Assert
		Assert.Equal(Deny(), matching);
		Assert.Equal(Allow(), otherType);
		Assert.Equal(Allow(), otherCommand);
	}

	/// <summary>
	/// Verifies that in a list of what is allowed an allowance that needs the context (the role, the site or the operation) does not apply without a context, so that nothing is allowed on a condition that cannot be shown to hold, and that the same allowance
	/// applies when the context is there and meets the condition.
	/// </summary>
	/// <param name="condition">The condition of the allowance: <c>role</c>, <c>site</c> or <c>operation</c>.</param>
	[Theory]
	[InlineData("role")]
	[InlineData("site")]
	[InlineData("operation")]
	public void Decide_WithoutAContext_DoesNotApplyAnAllowanceThatNeedsTheContext(string condition)
	{
		// Arrange
		PolicyRule allowance = condition switch
		{
			"role" => Rule(PolicyEffect.Allow, "policy.fine", roles: ["operator"], commands: ["^show"]),
			"site" => Rule(PolicyEffect.Allow, "policy.fine", sites: [@"\.lon1\."], commands: ["^show"]),
			_ => Rule(PolicyEffect.Allow, "policy.fine", operations: [DeviceOperationKind.SendCommand], commands: ["^show"]),
		};
		PolicyRuleSet rules = AllowListOf(allowance);

		// Act
		PolicyVerdict withoutContext = rules.Decide("cisco_ios", null, ["show clock"]);
		PolicyVerdict withContext = rules.Decide("cisco_ios", Context(actor: Actor("operator")), ["show clock"]);

		// Assert
		Assert.Equal(Deny(), withoutContext);
		Assert.Equal(Allow("policy.fine"), withContext);
	}

	/// <summary>
	/// Verifies that without a context an allowance that has no condition on the context (only the command, or also the device type) applies in a list of what is allowed, with its own code, so that a session built by hand is not refused what the list allows.
	/// </summary>
	[Fact]
	public void Decide_WithoutAContext_AppliesAnAllowanceThatHasNoConditionOnTheContext()
	{
		// Arrange
		PolicyRuleSet byCommand = AllowListOf(Rule(PolicyEffect.Allow, "policy.fine-command", commands: ["^show"]));
		PolicyRuleSet byType = AllowListOf(Rule(PolicyEffect.Allow, "policy.fine-type", deviceTypes: ["cisco_ios"], commands: ["^show"]));

		// Act
		PolicyVerdict command = byCommand.Decide("cisco_ios", null, ["show clock"]);
		PolicyVerdict commandDenied = byCommand.Decide("cisco_ios", null, ["reload"]);
		PolicyVerdict type = byType.Decide("cisco_ios", null, ["show clock"]);
		PolicyVerdict otherType = byType.Decide("cisco_nxos", null, ["show clock"]);

		// Assert
		Assert.Equal(Allow("policy.fine-command"), command);
		Assert.Equal(Deny(), commandDenied);
		Assert.Equal(Allow("policy.fine-type"), type);
		Assert.Equal(Deny(), otherType);
	}

	/// <summary>
	/// Verifies that an anonymous caller (a context without an actor) is a caller without roles: a rule on a role does not apply to it, whether it denies or allows, so a list of what is allowed with a denying default is the way to restrict an anonymous caller.
	/// </summary>
	[Fact]
	public void Decide_OfAnAnonymousCaller_HasNoRole()
	{
		// Arrange
		PolicyRuleSet rules = SetOf(Rule(PolicyEffect.Allow, roles: ["admin"], commands: ["^reload"]), Rule(PolicyEffect.Deny, commands: ["^reload"]));

		// Act
		PolicyVerdict verdict = rules.Decide("cisco_ios", Context(actor: null), ["reload"]);

		// Assert
		Assert.Equal(Deny(), verdict);
	}
}
