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
public sealed partial class PolicyRuleSetTests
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
}
