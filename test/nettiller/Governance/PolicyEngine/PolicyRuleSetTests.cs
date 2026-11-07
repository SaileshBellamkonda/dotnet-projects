// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;
using static GoldBull.NetTiller.Governance.PolicyEngine.PolicyRules;

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// Tests of the decision that the rules of the engine give for a request: every condition (role, device type, site, operation and command), the precedence between rules, the commands of a request taken together, a call without a context,
/// and the way the patterns are compiled.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PolicyRuleSetTests
{
	private const string DENIED = "policy.denied";

	private const string APPROVAL = "policy.approval-required";

	private const string ALLOWED = "policy.allowed";

	/// <summary>Gets the rows of the role test: the roles of the actor (<see langword="null"/> for an anonymous caller) and whether the rule applies.</summary>
	/// <value>The rows.</value>
	public static TheoryData<string[]?, bool> RoleRows => new()
	{
		{ ["operator"], true },
		{ ["admin", "operator"], true },
		{ ["admin"], false },
		{ ["Operator"], false },
		{ [], false },
		{ null, false },
	};

	/// <summary>Gets the rows of the test of several commands: the commands of the request and the effect of the request.</summary>
	/// <value>The rows.</value>
	public static TheoryData<string[], PolicyEffect> CommandRows => new()
	{
		{ ["show clock", "show version"], PolicyEffect.Allow },
		{ ["show clock", "write memory", "show version"], PolicyEffect.RequireApproval },
		{ ["write memory", "show clock"], PolicyEffect.RequireApproval },
		{ ["show clock", "reload"], PolicyEffect.Deny },
		{ ["reload", "show clock"], PolicyEffect.Deny },
		{ ["write memory", "reload"], PolicyEffect.Deny },
		{ ["reload", "write memory"], PolicyEffect.Deny },
	};

	private static PolicyVerdict Deny(string code = DENIED) => new(PolicyEffect.Deny, code);

	private static PolicyVerdict Approval(string code = APPROVAL) => new(PolicyEffect.RequireApproval, code);

	private static PolicyVerdict Allow(string code = ALLOWED) => new(PolicyEffect.Allow, code);

	/// <summary>
	/// Verifies that a set of no rules allows every request with the code of an allowance.
	/// </summary>
	[Fact]
	public void Decide_WithNoRules_AllowsEveryRequest()
	{
		// Arrange
		PolicyRuleSet rules = SetOf();

		// Act
		PolicyVerdict verdict = rules.Decide("cisco_ios", Context(), ["reload"]);

		// Assert
		Assert.Equal(Allow(), verdict);
	}

	/// <summary>
	/// Verifies that a rule on a role applies to an actor that has the role, among others, and not to an actor without it, to an actor whose role differs in case, or to an anonymous caller.
	/// </summary>
	/// <param name="roles">The roles of the actor, or <see langword="null"/> for an anonymous caller.</param>
	/// <param name="denied">Whether the rule applies.</param>
	[Theory]
	[MemberData(nameof(RoleRows))]
	public void Decide_WithARoleCondition_AppliesToAnActorThatHasTheRole(string[]? roles, bool denied)
	{
		// Arrange
		PolicyRuleSet rules = SetOf(Rule(PolicyEffect.Deny, roles: ["operator"]));
		PolicyContext context = Context(actor: roles is null ? null : Actor(roles));

		// Act
		PolicyVerdict verdict = rules.Decide("cisco_ios", context, ["show clock"]);

		// Assert
		Assert.Equal(denied ? Deny() : Allow(), verdict);
	}

	/// <summary>
	/// Verifies that a rule on a base device type applies whichever session protocol the domain uses and whatever the case of the name, and that a name with a protocol suffix, or another device type, matches nothing.
	/// </summary>
	/// <param name="ruleType">The device type of the rule.</param>
	/// <param name="deviceType">The device type of the call.</param>
	/// <param name="transport">The session protocol of the domain.</param>
	/// <param name="denied">Whether the rule applies.</param>
	[Theory]
	[InlineData("cisco_ios", "cisco_ios", "ssh", true)]
	[InlineData("cisco_ios", "cisco_ios", "telnet", true)]
	[InlineData("CISCO_IOS", "cisco_ios", "ssh", true)]
	[InlineData("cisco_ios", "CISCO_IOS", "telnet", true)]
	[InlineData("cisco_ios", "cisco_nxos", "ssh", false)]
	[InlineData("cisco_ios_ssh", "cisco_ios", "ssh", false)]
	[InlineData("cisco_ios_telnet", "cisco_ios", "telnet", false)]
	[InlineData("cisco", "cisco_ios", "ssh", false)]
	public void Decide_WithADeviceTypeCondition_ComparesTheBaseKeyWhateverTheProtocol(string ruleType, string deviceType, string transport, bool denied)
	{
		// Arrange
		PolicyRuleSet rules = SetOf(Rule(PolicyEffect.Deny, deviceTypes: [ruleType]));

		// Act
		PolicyVerdict verdict = rules.Decide(deviceType, Context(deviceType: deviceType, transport: transport), ["show clock"]);

		// Assert
		Assert.Equal(denied ? Deny() : Allow(), verdict);
	}

	/// <summary>
	/// Verifies that a rule on a site applies to a host that matches one of its patterns, ignoring case by default, and not to a host in another site.
	/// </summary>
	/// <param name="host">The host of the device.</param>
	/// <param name="denied">Whether the rule applies.</param>
	[Theory]
	[InlineData(LONDON_HOST, true)]
	[InlineData("R1.LON1.EXAMPLE.NET", true)]
	[InlineData("edge.fra2.example.net", true)]
	[InlineData(NEW_YORK_HOST, false)]
	public void Decide_WithASiteCondition_AppliesToAHostThatMatchesAPattern(string host, bool denied)
	{
		// Arrange
		PolicyRuleSet rules = SetOf(Rule(PolicyEffect.Deny, sites: [@"\.lon1\.", @"\.fra2\."]));

		// Act
		PolicyVerdict verdict = rules.Decide("cisco_ios", Context(host: host), ["show clock"]);

		// Assert
		Assert.Equal(denied ? Deny() : Allow(), verdict);
	}

	/// <summary>
	/// Verifies that a rule on an operation applies to a call of that operation and not to another.
	/// </summary>
	/// <param name="kind">The operation of the call.</param>
	/// <param name="denied">Whether the rule applies.</param>
	[Theory]
	[InlineData(DeviceOperationKind.SendConfig, true)]
	[InlineData(DeviceOperationKind.TransferFile, true)]
	[InlineData(DeviceOperationKind.SendCommand, false)]
	[InlineData(DeviceOperationKind.GetConfig, false)]
	public void Decide_WithAnOperationCondition_AppliesToACallOfThatOperation(DeviceOperationKind kind, bool denied)
	{
		// Arrange
		PolicyRuleSet rules = SetOf(Rule(PolicyEffect.Deny, operations: [DeviceOperationKind.SendConfig, DeviceOperationKind.TransferFile]));

		// Act
		PolicyVerdict verdict = rules.Decide("cisco_ios", Context(kind), ["show clock"]);

		// Assert
		Assert.Equal(denied ? Deny() : Allow(), verdict);
	}

	/// <summary>
	/// Verifies that a rule on commands searches the pattern anywhere in the command, trims the white space around the command, and ignores case by default.
	/// </summary>
	/// <param name="command">The command.</param>
	/// <param name="denied">Whether the rule applies.</param>
	[Theory]
	[InlineData("reload", true)]
	[InlineData("reload in 5", true)]
	[InlineData("  \treload in 5 \t", true)]
	[InlineData("RELOAD", true)]
	[InlineData("show reload cause", false)]
	[InlineData("show clock", false)]
	public void Decide_WithACommandCondition_SearchesTheTrimmedCommandIgnoringCase(string command, bool denied)
	{
		// Arrange
		PolicyRuleSet rules = SetOf(Rule(PolicyEffect.Deny, commands: ["^reload"]));

		// Act
		PolicyVerdict verdict = rules.Decide("cisco_ios", Context(), [command]);

		// Assert
		Assert.Equal(denied ? Deny() : Allow(), verdict);
	}

	/// <summary>
	/// Verifies that a pattern that is not anchored is found in the middle of a command.
	/// </summary>
	[Fact]
	public void Decide_WithAnUnanchoredCommandPattern_FindsItInTheMiddleOfTheCommand()
	{
		// Arrange
		PolicyRuleSet rules = SetOf(Rule(PolicyEffect.Deny, commands: ["reload"]));

		// Act
		PolicyVerdict verdict = rules.Decide("cisco_ios", Context(), ["show reload cause"]);

		// Assert
		Assert.Equal(Deny(), verdict);
	}

	/// <summary>
	/// Verifies that the option that turns off the case-insensitivity makes the patterns of the sites and of the commands match case-sensitively.
	/// </summary>
	/// <param name="host">The host of the device.</param>
	/// <param name="command">The command.</param>
	/// <param name="denied">Whether the rules apply.</param>
	[Theory]
	[InlineData("r1.lon1.example.net", "reload", true)]
	[InlineData("R1.LON1.EXAMPLE.NET", "reload", false)]
	[InlineData("r1.lon1.example.net", "RELOAD", false)]
	public void Decide_WithCaseSensitiveOptions_MatchesThePatternsCaseSensitively(string host, string command, bool denied)
	{
		// Arrange
		PolicyEngineOptions options = Options(Rule(PolicyEffect.Deny, sites: [@"\.lon1\."], commands: ["^reload"]));
		options.IgnoreCase = false;
		PolicyRuleSet rules = PolicyRuleSet.Create(options);

		// Act
		PolicyVerdict verdict = rules.Decide("cisco_ios", Context(host: host), [command]);

		// Assert
		Assert.Equal(denied ? Deny() : Allow(), verdict);
	}

	/// <summary>
	/// Verifies that a rule needs every condition it has: the same rule applies to a request that meets all of them and to none of the requests that miss one.
	/// </summary>
	/// <param name="kind">The operation.</param>
	/// <param name="host">The host.</param>
	/// <param name="deviceType">The device type.</param>
	/// <param name="role">The role of the actor.</param>
	/// <param name="command">The command.</param>
	/// <param name="denied">Whether the rule applies.</param>
	[Theory]
	[InlineData(DeviceOperationKind.SendConfig, LONDON_HOST, "cisco_ios", "operator", "no router bgp 1", true)]
	[InlineData(DeviceOperationKind.SendCommand, LONDON_HOST, "cisco_ios", "operator", "no router bgp 1", false)]
	[InlineData(DeviceOperationKind.SendConfig, NEW_YORK_HOST, "cisco_ios", "operator", "no router bgp 1", false)]
	[InlineData(DeviceOperationKind.SendConfig, LONDON_HOST, "cisco_nxos", "operator", "no router bgp 1", false)]
	[InlineData(DeviceOperationKind.SendConfig, LONDON_HOST, "cisco_ios", "admin", "no router bgp 1", false)]
	[InlineData(DeviceOperationKind.SendConfig, LONDON_HOST, "cisco_ios", "operator", "router bgp 1", false)]
	public void Decide_WithAllFiveConditions_NeedsEveryOne(DeviceOperationKind kind, string host, string deviceType, string role, string command, bool denied)
	{
		// Arrange
		PolicyRuleSet rules = SetOf(Rule(PolicyEffect.Deny, roles: ["operator"], deviceTypes: ["cisco_ios"], sites: [@"\.lon1\."], operations: [DeviceOperationKind.SendConfig], commands: ["^no router bgp"]));

		// Act
		PolicyVerdict verdict = rules.Decide(deviceType, Context(kind, host, deviceType, Actor(role)), [command]);

		// Assert
		Assert.Equal(denied ? Deny() : Allow(), verdict);
	}

	/// <summary>
	/// Verifies that a rule without a reason code decides with the code of its effect, and that a rule with a code decides with it.
	/// </summary>
	[Fact]
	public void Decide_GivesTheReasonCodeOfTheRuleOrOfItsEffect()
	{
		// Arrange
		PolicyRuleSet plain = SetOf(Rule(PolicyEffect.Deny, commands: ["^a"]), Rule(PolicyEffect.RequireApproval, commands: ["^b"]));
		PolicyRuleSet coded = SetOf(Rule(PolicyEffect.Deny, "policy.no-a", commands: ["^a"]), Rule(PolicyEffect.RequireApproval, "policy.window-b", commands: ["^b"]), Rule(PolicyEffect.Allow, "policy.fine-c", commands: ["^c"]));

		// Act
		PolicyVerdict[] plainVerdicts = [plain.Decide("linux", Context(), ["a"]), plain.Decide("linux", Context(), ["b"]), plain.Decide("linux", Context(), ["c"])];
		PolicyVerdict[] codedVerdicts = [coded.Decide("linux", Context(), ["a"]), coded.Decide("linux", Context(), ["b"]), coded.Decide("linux", Context(), ["c"])];

		// Assert
		Assert.Equal([Deny(), Approval(), Allow()], plainVerdicts);
		Assert.Equal([Deny("policy.no-a"), Approval("policy.window-b"), Allow("policy.fine-c")], codedVerdicts);
	}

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

	/// <summary>
	/// Verifies that a request with no command is judged by the rules that have no command condition only: a rule on a command never applies to it, and a rule on the operation does.
	/// </summary>
	[Fact]
	public void Decide_OfARequestWithNoCommand_AppliesTheRulesWithoutACommandConditionOnly()
	{
		// Arrange
		PolicyRuleSet onCommand = SetOf(Rule(PolicyEffect.Deny, commands: [".*"]));
		PolicyRuleSet onOperation = SetOf(Rule(PolicyEffect.Deny, operations: [DeviceOperationKind.SendCommands]));

		// Act
		PolicyVerdict command = onCommand.Decide("linux", Context(DeviceOperationKind.SendCommands), []);
		PolicyVerdict operation = onOperation.Decide("linux", Context(DeviceOperationKind.SendCommands), []);

		// Assert
		Assert.Equal(Allow(), command);
		Assert.Equal(Deny(), operation);
	}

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

	/// <summary>
	/// Verifies that a match that runs out of time is a denial with the code <c>policy.timeout</c> and nothing else, even when the rule that was being matched allows, and that a short text is decided normally with a generous time.
	/// </summary>
	[Fact]
	public void Decide_WhenAMatchRunsOutOfTime_DeniesWithTheTimeoutCode()
	{
		// Arrange
		string text = string.Concat(Enumerable.Repeat("ab", 2_000_000));
		PolicyEngineOptions hurried = Options(Rule(PolicyEffect.Allow, commands: ["^(a|b)*c$"]));
		hurried.MatchTimeout = TimeSpan.FromTicks(1);
		PolicyRuleSet generous = SetOf(Rule(PolicyEffect.Allow, commands: ["^(a|b)*c$"]));

		// Act
		PolicyVerdict timedOut = PolicyRuleSet.Create(hurried).Decide("linux", Context(), [text]);
		PolicyVerdict decided = generous.Decide("linux", Context(), ["abab"]);

		// Assert
		Assert.Equal(Deny("policy.timeout"), timedOut);
		Assert.Equal(Allow(), decided);
	}

	/// <summary>
	/// Verifies that every compiled pattern runs on the linear-time engine, with the invariant culture and the configured backstop time, and ignores case only when the options say so.
	/// </summary>
	/// <param name="ignoreCase">The option.</param>
	/// <param name="expected">The options that every compiled pattern carries.</param>
	[Theory]
	[InlineData(true, RegexOptions.NonBacktracking | RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
	[InlineData(false, RegexOptions.NonBacktracking | RegexOptions.CultureInvariant)]
	public void Create_CompilesEveryPatternOnTheLinearTimeEngineWithTheConfiguredTimeout(bool ignoreCase, RegexOptions expected)
	{
		// Arrange
		PolicyEngineOptions options = Options(Rule(PolicyEffect.Deny, sites: ["a", "b"], commands: ["c"]), Rule(PolicyEffect.Allow, commands: ["d", "e"]));
		options.IgnoreCase = ignoreCase;
		options.MatchTimeout = TimeSpan.FromMilliseconds(250);

		// Act
		PolicyRuleSet rules = PolicyRuleSet.Create(options);

		// Assert
		Assert.Equal(5, rules.Patterns.Count);
		Assert.All(rules.Patterns, pattern => Assert.Equal(expected, pattern.Options));
		Assert.All(rules.Patterns, static pattern => Assert.Equal(TimeSpan.FromMilliseconds(250), pattern.MatchTimeout));
	}

	/// <summary>
	/// Verifies that the rules are read when the set is created: a rule added to the options afterwards changes nothing.
	/// </summary>
	[Fact]
	public void Create_ReadsTheRulesOnce()
	{
		// Arrange
		PolicyEngineOptions options = Options(Rule(PolicyEffect.Deny, commands: ["^reload"]));
		PolicyRuleSet rules = PolicyRuleSet.Create(options);

		// Act
		options.Rules[0].Commands[0] = "^nothing";
		options.Rules.Add(Rule(PolicyEffect.Deny, commands: ["^show"]));
		PolicyVerdict reload = rules.Decide("linux", Context(), ["reload"]);
		PolicyVerdict show = rules.Decide("linux", Context(), ["show clock"]);

		// Assert
		Assert.Equal(Deny(), reload);
		Assert.Equal(Allow(), show);
	}

	/// <summary>
	/// Verifies that a pattern the validation would refuse is refused when the set is created as well, with fixed text that never repeats the pattern.
	/// </summary>
	/// <param name="pattern">The pattern, with a canary in it.</param>
	/// <param name="expected">The message.</param>
	[Theory]
	[InlineData("   ", "A policy rule pattern is null, empty or white space.")]
	[InlineData("(canary-4711", "A policy rule pattern is not a valid regular expression.")]
	[InlineData("(?=canary-4711)x", "A policy rule pattern uses a construct that the linear-time regular expression engine cannot run. A lookaround, a back reference, an atomic group or a conditional is not allowed.")]
	public void Create_WithAPatternThatCannotBeCompiled_ThrowsFixedTextWithoutThePattern(string pattern, string expected)
	{
		// Arrange
		PolicyEngineOptions options = Options(Rule(PolicyEffect.Deny, commands: [pattern]));

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => PolicyRuleSet.Create(options));

		// Assert
		Assert.StartsWith(expected, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("canary", failure.ToString(), StringComparison.Ordinal);
		Assert.Null(failure.InnerException);
	}

	/// <summary>
	/// Verifies that a pattern longer than the limit of the options is refused when the set is created, with fixed text that names the limit and not the pattern.
	/// </summary>
	[Fact]
	public void Create_WithAPatternLongerThanTheLimit_ThrowsFixedTextWithoutThePattern()
	{
		// Arrange
		PolicyEngineOptions options = Options(Rule(PolicyEffect.Deny, commands: ["canary-4711" + new string('x', 10)]));
		options.MaxPatternLength = 20;

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => PolicyRuleSet.Create(options));

		// Assert
		Assert.StartsWith("A policy rule pattern has more than 20 characters.", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("canary", failure.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a pattern of exactly the limit is accepted.
	/// </summary>
	[Fact]
	public void Create_WithAPatternOfExactlyTheLimit_Accepts()
	{
		// Arrange
		PolicyEngineOptions options = Options(Rule(PolicyEffect.Deny, commands: [new string('x', 20)]));
		options.MaxPatternLength = 20;

		// Act
		Exception? failure = Record.Exception(() => PolicyRuleSet.Create(options));

		// Assert
		Assert.Null(failure);
	}

	/// <summary>
	/// Verifies that a rule without an effect is refused when the set is created, so that a set is never made from options that were not validated.
	/// </summary>
	[Fact]
	public void Create_WithARuleWithoutAnEffect_Throws()
	{
		// Arrange
		PolicyEngineOptions options = Options(new PolicyRule());

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => PolicyRuleSet.Create(options));

		// Assert
		Assert.StartsWith("A policy rule has no effect.", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a rule that is null is refused when the set is created, as a rule without an effect is.
	/// </summary>
	[Fact]
	public void Create_WithANullRule_Throws()
	{
		// Arrange
		PolicyEngineOptions options = new();
		options.Rules.Add(null!);

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => PolicyRuleSet.Create(options));

		// Assert
		Assert.StartsWith("A policy rule has no effect.", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an effect that is not one of the effects is refused when the set is created, so that it is never taken for an allowance.
	/// </summary>
	[Fact]
	public void Create_WithAnEffectThatIsNotDefined_Throws()
	{
		// Arrange
		PolicyEngineOptions options = Options(new PolicyRule { Effect = (PolicyEffect)99 });

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => PolicyRuleSet.Create(options));

		// Assert
		Assert.StartsWith("A policy rule has an effect that is not defined.", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a default effect that is neither an allowance nor a denial is refused when the set is created, so that it is never taken for an allowance.
	/// </summary>
	/// <param name="effect">The default effect.</param>
	[Theory]
	[InlineData(PolicyEffect.RequireApproval)]
	[InlineData((PolicyEffect)99)]
	public void Create_WithADefaultEffectThatIsNotAnAllowanceOrADenial_Throws(PolicyEffect effect)
	{
		// Arrange
		PolicyEngineOptions options = new() { DefaultEffect = effect };

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => PolicyRuleSet.Create(options));

		// Assert
		Assert.StartsWith("The default effect of the policy engine is not Allow or Deny.", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a reason code outside the grammar is refused when the set is created, with fixed text that does not repeat the code.
	/// </summary>
	[Fact]
	public void Create_WithAReasonCodeOutsideTheGrammar_ThrowsWithoutTheCode()
	{
		// Arrange
		PolicyEngineOptions options = Options(Rule(PolicyEffect.Deny, "Bad Code canary-4711"));

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => PolicyRuleSet.Create(options));

		// Assert
		Assert.StartsWith("A reason code must have 1 to 64 characters", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("canary", failure.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the arguments of the set.
	/// </summary>
	[Fact]
	public void CreateAndDecide_WithoutTheirArguments_Throw()
	{
		// Arrange
		PolicyRuleSet rules = SetOf();

		// Act and Assert
		Assert.Equal("options", Assert.Throws<ArgumentNullException>(static () => PolicyRuleSet.Create(null!)).ParamName);
		Assert.Equal("deviceType", Assert.Throws<ArgumentNullException>(() => rules.Decide(null!, Context(), [])).ParamName);
		Assert.Equal("texts", Assert.Throws<ArgumentNullException>(() => rules.Decide("linux", Context(), null!)).ParamName);
		Assert.Equal("texts", Assert.Throws<ArgumentNullException>(() => rules.Decide("linux", Context(), [null!])).ParamName);
	}
}
