// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests set the experimental conditions of a rule

using Microsoft.Extensions.Configuration;

using static GoldBull.NetTiller.Governance.PolicyEngine.PolicyRules;

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// The conditions of a rule on what a typed operation is: its access, its protocol and its name. A call that says nothing about its access counts as a write.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PolicyRuleAccessTests
{
	private const string DEVICE_TYPE = "cisco_ios";

	private const string SECTION = "NetTiller:Governance:PolicyEngine";

	private static bool Refused(PolicyRuleSet rules, PolicyContext? context) => rules.Decide(DEVICE_TYPE, context, ["echo run /a"]).Effect == PolicyEffect.Deny;

	private static PolicyContext Typed(DeviceOperationAccess access, string protocol = "echo", string operationName = "echo.set") =>
		Context(DeviceOperationKind.Management, access: access, protocol: protocol, operationName: operationName);

	private static string[] Failures(PolicyRule rule)
	{
		ValidateOptionsResult result = new PolicyEngineOptionsValidator().Validate(name: null, Options(rule));
		return result.Failed ? [.. result.Failures] : [];
	}

	[Theory]
	[InlineData(DeviceOperationAccess.Write, true)]
	[InlineData(DeviceOperationAccess.Unspecified, true)]
	[InlineData(DeviceOperationAccess.Read, false)]
	[InlineData(DeviceOperationAccess.Control, false)]
	[InlineData(DeviceOperationAccess.Subscribe, false)]
	public void Decide_ARuleOnWrites_MatchesAWriteAndACallThatSaysNothing(DeviceOperationAccess access, bool refused)
	{
		// Arrange
		PolicyRuleSet rules = SetOf(Rule(PolicyEffect.Deny, access: [DeviceOperationAccess.Write]));

		// Act
		bool actual = Refused(rules, Typed(access));

		// Assert
		Assert.Equal(refused, actual);
	}

	// The kinds of the command line carry no access. A kind that is not known to read counts as a write, so a new kind does too.
	[Theory]
	[InlineData(DeviceOperationKind.SendCommand, true)]
	[InlineData(DeviceOperationKind.SendCommands, true)]
	[InlineData(DeviceOperationKind.SendConfig, true)]
	[InlineData(DeviceOperationKind.TransferFile, true)]
	[InlineData(DeviceOperationKind.Execute, true)]
	[InlineData(DeviceOperationKind.Management, true)]
	[InlineData(DeviceOperationKind.Open, true)]
	[InlineData((DeviceOperationKind)99, true)]
	[InlineData(DeviceOperationKind.GetConfig, false)]
	[InlineData(DeviceOperationKind.TestConnection, false)]
	[InlineData(DeviceOperationKind.DetectDeviceType, false)]
	public void Decide_ARuleOnWrites_MatchesEveryKindThatIsNotAKnownRead(DeviceOperationKind kind, bool refused)
	{
		// Arrange
		PolicyRuleSet rules = SetOf(Rule(PolicyEffect.Deny, access: [DeviceOperationAccess.Write]));

		// Act
		bool actual = Refused(rules, Context(kind));

		// Assert
		Assert.Equal(refused, actual);
	}

	// Only the rule on writes takes a call that says nothing: a list of what is allowed to read does not let such a call through.
	[Theory]
	[InlineData(DeviceOperationAccess.Read)]
	[InlineData(DeviceOperationAccess.Control)]
	[InlineData(DeviceOperationAccess.Subscribe)]
	public void Decide_ARuleOnAnotherAccess_MatchesThatAccessOnly(DeviceOperationAccess listed)
	{
		// Arrange
		PolicyRuleSet rules = SetOf(Rule(PolicyEffect.Deny, access: [listed]));
		DeviceOperationAccess[] every = Enum.GetValues<DeviceOperationAccess>();

		// Act
		DeviceOperationAccess[] refused = [.. every.Where(access => Refused(rules, Typed(access)))];

		// Assert
		Assert.Equal([listed], refused);
		Assert.False(Refused(rules, Context(DeviceOperationKind.GetConfig)));
	}

	[Fact]
	public void Decide_AnAllowanceOfReads_UnderADenyingDefault_RefusesACallThatSaysNothing()
	{
		// Arrange
		PolicyRuleSet rules = AllowListOf(Rule(PolicyEffect.Allow, access: [DeviceOperationAccess.Read]));

		// Act
		bool read = Refused(rules, Typed(DeviceOperationAccess.Read));
		bool unspecified = Refused(rules, Context(DeviceOperationKind.SendCommand));

		// Assert
		Assert.False(read);
		Assert.True(unspecified);
	}

	[Fact]
	public void Decide_ARuleOnAProtocol_MatchesThatProtocolOnlyWhateverItsCase()
	{
		// Arrange
		PolicyRuleSet rules = SetOf(Rule(PolicyEffect.Deny, protocols: ["Echo"]));

		// Act
		bool echo = Refused(rules, Typed(DeviceOperationAccess.Write));
		bool other = Refused(rules, Typed(DeviceOperationAccess.Write, protocol: "other"));
		bool commandLine = Refused(rules, Context());

		// Assert
		Assert.True(echo);
		Assert.False(other);
		Assert.False(commandLine);
	}

	// The glob of the deny list of operations.
	[Theory]
	[InlineData("echo.set.*", "echo.set.name", true)]
	[InlineData("echo.set.*", "echo.set.name.first", true)]
	[InlineData("echo.set.*", "echo.set", false)]
	[InlineData("echo.set", "echo.set", true)]
	[InlineData("echo.set", "echo.settle", false)]
	[InlineData("echo.se*", "echo.set", true)]
	[InlineData("echo.se*", "echo.set.name", false)]
	[InlineData("*.set", "echo.set", true)]
	[InlineData("*.set", "echo.name.set", false)]
	public void Decide_ARuleOnOperationNames_MatchesTheNameByGlob(string pattern, string operationName, bool refused)
	{
		// Arrange
		PolicyRuleSet rules = SetOf(Rule(PolicyEffect.Deny, operationNames: [pattern]));

		// Act
		bool actual = Refused(rules, Typed(DeviceOperationAccess.Write, operationName: operationName));

		// Assert
		Assert.Equal(refused, actual);
		Assert.False(Refused(rules, Context()));
	}

	// Without a context nothing is known of the call, so a rule with such a condition that refuses applies, and one that allows does not.
	[Fact]
	public void Decide_WithoutAContext_AppliesARuleThatDeniesAndNotOneThatAllows()
	{
		// Arrange
		PolicyRuleSet denying = SetOf(Rule(PolicyEffect.Deny, access: [DeviceOperationAccess.Write]), Rule(PolicyEffect.Deny, protocols: ["echo"]), Rule(PolicyEffect.Deny, operationNames: ["echo.*"]));
		PolicyRuleSet allowing = AllowListOf(Rule(PolicyEffect.Allow, access: [DeviceOperationAccess.Write]), Rule(PolicyEffect.Allow, protocols: ["echo"]), Rule(PolicyEffect.Allow, operationNames: ["echo.*"]));

		// Act and assert
		Assert.True(Refused(denying, context: null));
		Assert.True(Refused(allowing, context: null));
	}

	[Theory]
	[InlineData("access")]
	[InlineData("protocols")]
	[InlineData("operationNames")]
	public void Decide_AmongRulesOfOneEffect_TheOneWithMoreConditionsGivesTheCode(string condition)
	{
		// Arrange
		PolicyRule specific = Rule(
			PolicyEffect.Deny,
			"policy.z-specific",
			deviceTypes: [DEVICE_TYPE],
			access: condition == "access" ? [DeviceOperationAccess.Write] : null,
			protocols: condition == "protocols" ? ["echo"] : null,
			operationNames: condition == "operationNames" ? ["echo.set"] : null);
		PolicyRuleSet rules = SetOf(Rule(PolicyEffect.Deny, "policy.a-broad", deviceTypes: [DEVICE_TYPE]), specific);

		// Act
		PolicyVerdict verdict = rules.Decide(DEVICE_TYPE, Typed(DeviceOperationAccess.Write), ["echo run /a"]);

		// Assert
		Assert.Equal("policy.z-specific", verdict.ReasonCode);
	}

	[Theory]
	[InlineData(DeviceOperationAccess.Unspecified)]
	[InlineData((DeviceOperationAccess)99)]
	public void Validate_OfAnAccessThatIsNotOne_Fails(DeviceOperationAccess access)
	{
		// Act
		string[] failures = Failures(Rule(PolicyEffect.Deny, access: [DeviceOperationAccess.Read, access]));

		// Assert
		Assert.Equal(["Rules[0].Access[1] is not Read, Write, Control or Subscribe."], failures);
	}

	[Theory]
	[InlineData("", "Rules[0].Protocols[0] is blank.")]
	[InlineData("  ", "Rules[0].Protocols[0] is blank.")]
	[InlineData("canary_4711", "Rules[0].Protocols[0] is not a protocol key: 1 to 32 ASCII letters, digits or hyphens that start with a letter.")]
	[InlineData("4711", "Rules[0].Protocols[0] is not a protocol key: 1 to 32 ASCII letters, digits or hyphens that start with a letter.")]
	[InlineData("abcdefghijklmnopqrstuvwxyzabcdefg", "Rules[0].Protocols[0] is not a protocol key: 1 to 32 ASCII letters, digits or hyphens that start with a letter.")]
	public void Validate_OfAProtocolThatIsNotAKey_FailsWithFixedText(string protocol, string expected)
	{
		// Act
		string[] failures = Failures(Rule(PolicyEffect.Deny, protocols: [protocol]));

		// Assert
		Assert.Equal([expected], failures);
	}

	// A pattern with a character that no operation name has would never match, and a rule that denies would be silently off.
	[Theory]
	[InlineData("", "Rules[0].OperationNames[0] is blank.")]
	[InlineData(" ", "Rules[0].OperationNames[0] is blank.")]
	[InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "Rules[0].OperationNames[0] has more than 64 characters.")]
	[InlineData("Echo.set", "Rules[0].OperationNames[0] can match no operation name: a name has lower-case ASCII letters, digits, dots and hyphens, and a pattern may add stars.")]
	[InlineData("echo.^canary", "Rules[0].OperationNames[0] can match no operation name: a name has lower-case ASCII letters, digits, dots and hyphens, and a pattern may add stars.")]
	public void Validate_OfAnOperationNamePatternThatIsNotValid_FailsWithFixedText(string pattern, string expected)
	{
		// Act
		string[] failures = Failures(Rule(PolicyEffect.Deny, operationNames: [pattern]));

		// Assert
		Assert.Equal([expected], failures);
	}

	[Fact]
	public void Validate_OfValidConditions_Succeeds()
	{
		// Act
		string[] failures = Failures(Rule(
			PolicyEffect.Deny,
			access: [DeviceOperationAccess.Read, DeviceOperationAccess.Write, DeviceOperationAccess.Control, DeviceOperationAccess.Subscribe],
			protocols: ["echo", "ECHO-2"],
			operationNames: ["echo.set.*", "*", new string('a', 64)]));

		// Assert
		Assert.Empty(failures);
	}

	// A host that binds the options itself, with the generated binder, must not meet the experimental diagnostic: generated code takes no pragma, so that this project builds without suppressing it is the check.
	[Fact]
	public void TheOptions_CanBeBoundByAHostThatSuppressesNothing()
	{
		// Arrange
		IConfiguration configuration = new ConfigurationBuilder()
			.AddInMemoryCollection(new Dictionary<string, string?> { ["Policy:Rules:0:Effect"] = "Deny", ["Policy:Rules:0:Access:0"] = "Write" })
			.Build();
		PolicyEngineOptions options = new();

		// Act
		configuration.GetSection("Policy").Bind(options);

		// Assert
		Assert.Equal([DeviceOperationAccess.Write], Assert.Single(options.Rules).Access);
	}

	[Fact]
	public async Task AddPolicyEngine_BindsTheConditionsOfTheSection()
	{
		// Arrange
		Dictionary<string, string?> settings = new()
		{
			[$"{SECTION}:Rules:0:Effect"] = "Deny",
			[$"{SECTION}:Rules:0:Access:0"] = "Write",
			[$"{SECTION}:Rules:0:Access:1"] = "Control",
			[$"{SECTION}:TypedRules:0:Effect"] = "RequireApproval",
			[$"{SECTION}:TypedRules:0:Access:0"] = "Control",
			[$"{SECTION}:TypedRules:0:Protocols:0"] = "echo",
			[$"{SECTION}:TypedRules:0:OperationNames:0"] = "echo.set.*",
		};
		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
		_ = services.AddNetTiller().ConfigureGovernance(static governance => governance.AddPolicyEngine());
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		List<PolicyRule> rules = provider.GetRequiredService<IOptions<PolicyEngineOptions>>().Value.Rules;

		// Assert: the typed rules come after the others, in one list.
		Assert.Equal(2, rules.Count);
		Assert.Equal([DeviceOperationAccess.Write, DeviceOperationAccess.Control], rules[0].Access);
		TypedOperationRule typed = Assert.IsType<TypedOperationRule>(rules[1]);
		Assert.Equal(PolicyEffect.RequireApproval, typed.Effect);
		Assert.Equal([DeviceOperationAccess.Control], typed.Access);
		Assert.Equal(["echo"], typed.Protocols);
		Assert.Equal(["echo.set.*"], typed.OperationNames);
	}

	[Fact]
	public void AddPolicyEngine_ValidatesTheTypedRulesOfTheSection()
	{
		// Arrange
		Dictionary<string, string?> settings = new()
		{
			[$"{SECTION}:TypedRules:0:Effect"] = "Deny",
			[$"{SECTION}:TypedRules:0:Protocols:0"] = "canary_4711",
		};
		ServiceCollection services = new();
		_ = services.AddSingleton<IConfiguration>(new ConfigurationBuilder().AddInMemoryCollection(settings).Build());
		_ = services.AddNetTiller().ConfigureGovernance(static governance => governance.AddPolicyEngine());
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<PolicyEngineOptions>>().Value);

		// Assert
		Assert.Equal(["Rules[0].Protocols[0] is not a protocol key: 1 to 32 ASCII letters, digits or hyphens that start with a letter."], failure.Failures);
	}
}
