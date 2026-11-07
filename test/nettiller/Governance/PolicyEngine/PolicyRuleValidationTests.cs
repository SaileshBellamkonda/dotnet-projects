// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using static GoldBull.NetTiller.Governance.PolicyEngine.PolicyRules;

namespace GoldBull.NetTiller.Governance.PolicyEngine;

/// <summary>
/// Tests of the validation of the rules of the engine: what it refuses, the message of each refusal (fixed text that names a rule and a pattern by position and never quotes them), that every failure is reported together, and that the rules
/// are read from the configuration section and fail the start of the host when they are not valid.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PolicyRuleValidationTests
{
	private const string SECTION = "NetTiller:Governance:PolicyEngine";

	private const string CANARY = "canary-4711";

	private const string NOT_RUNNABLE = "uses a construct that the linear-time regular expression engine cannot run (a lookaround, a back reference, an atomic group or a conditional).";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static string[] Failures(PolicyEngineOptions options)
	{
		ValidateOptionsResult result = new PolicyEngineOptionsValidator().Validate(name: null, options);
		return result.Failed ? [.. result.Failures] : [];
	}

	/// <summary>
	/// Verifies that a rule with every condition, a code and a valid pattern in each list is valid, and that so are the options with no rule.
	/// </summary>
	[Fact]
	public void Validate_OfValidRules_Succeeds()
	{
		// Arrange
		PolicyEngineOptions options = Options(
			Rule(PolicyEffect.Deny, "policy.no-reload", roles: ["operator"], deviceTypes: ["cisco_ios"], sites: [@"\.lon1\."], operations: [DeviceOperationKind.SendConfig], commands: ["^reload", "^write erase"]),
			Rule(PolicyEffect.RequireApproval),
			Rule(PolicyEffect.Allow, commands: [new string('x', 256)]));

		// Act
		string[] failures = Failures(options);

		// Assert
		Assert.Empty(failures);
		Assert.Empty(Failures(new PolicyEngineOptions()));
	}

	/// <summary>
	/// Verifies each way a value of a rule can be refused, with the exact message, and that the message quotes neither the pattern nor the code.
	/// </summary>
	/// <param name="list">The list of the rule that holds the value, or the name of a single member.</param>
	/// <param name="value">The value, with a canary in it when it is a pattern or a code.</param>
	/// <param name="expected">The one message that the refusal carries.</param>
	[Theory]
	[InlineData("Roles", "", "Rules[0].Roles[0] is blank.")]
	[InlineData("Roles", "   ", "Rules[0].Roles[0] is blank.")]
	[InlineData("DeviceTypes", "", "Rules[0].DeviceTypes[0] is blank.")]
	[InlineData("DeviceTypes", " \t", "Rules[0].DeviceTypes[0] is blank.")]
	[InlineData("Sites", "", "Rules[0].Sites[0] is null, empty or white space.")]
	[InlineData("Sites", "(canary-4711", "Rules[0].Sites[0] is not a valid regular expression.")]
	[InlineData("Sites", "(?=canary-4711)x", "Rules[0].Sites[0] " + NOT_RUNNABLE)]
	[InlineData("Commands", " ", "Rules[0].Commands[0] is null, empty or white space.")]
	[InlineData("Commands", "[canary-4711", "Rules[0].Commands[0] is not a valid regular expression.")]
	[InlineData("Commands", @"(?<n>a)\k<n>canary-4711", "Rules[0].Commands[0] " + NOT_RUNNABLE)]
	[InlineData("Commands", "(?>canary-4711)", "Rules[0].Commands[0] " + NOT_RUNNABLE)]
	[InlineData("Commands", "(?(a)canary-4711|b)", "Rules[0].Commands[0] " + NOT_RUNNABLE)]
	[InlineData("ReasonCode", "Not A Code canary-4711", "Rules[0].ReasonCode is not a reason code: it needs one to 64 characters of lowercase letters and digits, starting with a letter, with a single '.', '-' or '_' between runs.")]
	[InlineData("ReasonCode", "", "Rules[0].ReasonCode is not a reason code: it needs one to 64 characters of lowercase letters and digits, starting with a letter, with a single '.', '-' or '_' between runs.")]
	public void Validate_OfAValueThatIsNotValid_FailsWithFixedTextThatQuotesNothing(string list, string value, string expected)
	{
		// Arrange
		PolicyRule rule = Rule(PolicyEffect.Deny);
		switch (list)
		{
			case "Roles":
				rule.Roles.Add(value);
				break;
			case "DeviceTypes":
				rule.DeviceTypes.Add(value);
				break;
			case "Sites":
				rule.Sites.Add(value);
				break;
			case "Commands":
				rule.Commands.Add(value);
				break;
			default:
				rule.ReasonCode = value;
				break;
		}

		// Act
		string failure = Assert.Single(Failures(Options(rule)));

		// Assert
		Assert.Equal(expected, failure);
		Assert.DoesNotContain("canary", failure, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a pattern longer than <see cref="PolicyEngineOptions.MaxPatternLength"/> is refused with a message that names the limit of the options, whether the limit is the default or a configured one, and that a pattern of exactly the limit is not.
	/// </summary>
	/// <param name="limit">The limit.</param>
	/// <param name="length">The length of the pattern.</param>
	/// <param name="refused">Whether the pattern is refused.</param>
	[Theory]
	[InlineData(256, 257, true)]
	[InlineData(256, 256, false)]
	[InlineData(20, 21, true)]
	[InlineData(20, 20, false)]
	[InlineData(1024, 1025, true)]
	public void Validate_OfAPatternLongerThanTheLimit_FailsWithTheLimitAndNotThePattern(int limit, int length, bool refused)
	{
		// Arrange
		PolicyEngineOptions options = Options(Rule(PolicyEffect.Deny, sites: [CANARY + new string('x', length - CANARY.Length)]));
		options.MaxPatternLength = limit;

		// Act
		string[] failures = Failures(options);

		// Assert
		Assert.Equal(refused ? [$"Rules[0].Sites[0] has more than {limit} characters."] : [], failures);
	}

	/// <summary>
	/// Verifies that a rule without an effect, a rule with an effect that is not defined, an operation that is not defined and a rule that is null are refused, with the exact messages.
	/// </summary>
	[Fact]
	public void Validate_OfARuleWithoutAValidEffectOrOperation_Fails()
	{
		// Arrange
		PolicyEngineOptions options = new();
		options.Rules.Add(new PolicyRule());
		options.Rules.Add(new PolicyRule { Effect = (PolicyEffect)99 });
		options.Rules.Add(null!);
		PolicyRule badOperation = Rule(PolicyEffect.Deny);
		badOperation.Operations.Add((DeviceOperationKind)99);
		options.Rules.Add(badOperation);

		// Act
		string[] failures = Failures(options);

		// Assert
		Assert.Equal(
			[
				"Rules[0].Effect is required.",
				"Rules[1].Effect is not a defined effect.",
				"Rules[2] is null.",
				"Rules[3].Operations[0] is not a defined operation.",
			],
			failures);
	}

	/// <summary>
	/// Verifies that a null item in a list is refused like a blank one.
	/// </summary>
	[Fact]
	public void Validate_OfANullItemInAList_FailsAsBlank()
	{
		// Arrange
		PolicyRule rule = Rule(PolicyEffect.Deny);
		rule.Roles.Add(null!);
		rule.Commands.Add(null!);

		// Act
		string[] failures = Failures(Options(rule));

		// Assert
		Assert.Equal(["Rules[0].Roles[0] is blank.", "Rules[0].Commands[0] is null, empty or white space."], failures);
	}

	/// <summary>
	/// Verifies that every failure is reported together, in the order of the rules and of their members, with the position of the rule and of the pattern in each message, and with the failures of the limits first.
	/// </summary>
	[Fact]
	public void Validate_WithSeveralFaults_ReportsThemAllTogetherByPosition()
	{
		// Arrange
		PolicyEngineOptions options = Options(
			Rule(PolicyEffect.Allow, commands: ["^show"]),
			Rule(PolicyEffect.Deny, "BAD", roles: [""], sites: ["fine", "(canary-4711"]),
			Rule(PolicyEffect.Deny, commands: ["a", "b", "(?=canary-4711)"]));
		options.MaxPatternLength = 0;
		options.MatchTimeout = TimeSpan.Zero;

		// Act
		string[] failures = Failures(options);

		// Assert
		Assert.Equal(
			[
				"MaxPatternLength must be from 1 to 1024.",
				"MatchTimeout must be greater than zero and at most five seconds.",
				"Rules[1].ReasonCode is not a reason code: it needs one to 64 characters of lowercase letters and digits, starting with a letter, with a single '.', '-' or '_' between runs.",
				"Rules[1].Roles[0] is blank.",
				"Rules[1].Sites[1] is not a valid regular expression.",
				"Rules[2].Commands[2] " + NOT_RUNNABLE,
			],
			failures);
		Assert.DoesNotContain("canary", string.Concat(failures), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the rules are bound from the configuration section, with the effect and the operations by name, and that the host starts with them.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddPolicyEngine_BindsTheRulesOfTheSection()
	{
		// Arrange
		Dictionary<string, string?> settings = new()
		{
			[$"{SECTION}:IgnoreCase"] = "false",
			[$"{SECTION}:Rules:0:Effect"] = "RequireApproval",
			[$"{SECTION}:Rules:0:ReasonCode"] = "policy.change-window",
			[$"{SECTION}:Rules:0:Roles:0"] = "operator",
			[$"{SECTION}:Rules:0:Roles:1"] = "contractor",
			[$"{SECTION}:Rules:0:DeviceTypes:0"] = "cisco_ios",
			[$"{SECTION}:Rules:0:Sites:0"] = @"\.lon1\.",
			[$"{SECTION}:Rules:0:Operations:0"] = "SendConfig",
			[$"{SECTION}:Rules:0:Operations:1"] = "TransferFile",
			[$"{SECTION}:Rules:0:Commands:0"] = "^write ",
			[$"{SECTION}:Rules:1:Effect"] = "deny",
		};
		using IHost host = HostWith(settings);

		// Act
		await host.StartAsync(Ct);
		PolicyEngineOptions options = host.Services.GetRequiredService<IOptions<PolicyEngineOptions>>().Value;
		await host.StopAsync(Ct);

		// Assert
		Assert.False(options.IgnoreCase);
		Assert.Equal(2, options.Rules.Count);
		PolicyRule first = options.Rules[0];
		Assert.Equal(PolicyEffect.RequireApproval, first.Effect);
		Assert.Equal("policy.change-window", first.ReasonCode);
		Assert.Equal(["operator", "contractor"], first.Roles);
		Assert.Equal(["cisco_ios"], first.DeviceTypes);
		Assert.Equal([@"\.lon1\."], first.Sites);
		Assert.Equal([DeviceOperationKind.SendConfig, DeviceOperationKind.TransferFile], first.Operations);
		Assert.Equal(["^write "], first.Commands);
		Assert.Equal(PolicyEffect.Deny, options.Rules[1].Effect);
		Assert.Empty(options.Rules[1].Commands);
	}

	/// <summary>
	/// Verifies that the default effect is bound from the section by name.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddPolicyEngine_BindsTheDefaultEffectOfTheSection()
	{
		// Arrange
		using IHost host = HostWith(new Dictionary<string, string?> { [$"{SECTION}:DefaultEffect"] = "Deny" });

		// Act
		await host.StartAsync(Ct);
		PolicyEngineOptions options = host.Services.GetRequiredService<IOptions<PolicyEngineOptions>>().Value;
		await host.StopAsync(Ct);

		// Assert
		Assert.Equal(PolicyEffect.Deny, options.DefaultEffect);
	}

	/// <summary>
	/// Verifies that a default effect of a request for approval in the configuration fails the start of the host with the fixed message of the option.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddPolicyEngine_WithADefaultEffectThatIsNotAnAllowanceOrADenial_FailsTheStartOfTheHost()
	{
		// Arrange
		using IHost host = HostWith(new Dictionary<string, string?> { [$"{SECTION}:DefaultEffect"] = "RequireApproval" });

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(async () => await host.StartAsync(Ct));

		// Assert
		Assert.Equal("DefaultEffect must be Allow or Deny.", Assert.Single(failure.Failures));
	}

	/// <summary>
	/// Verifies what the failure to bind an effect that is not one of the effects holds: the binder of the configuration fails the start of the host with the path of the key and, in the inner exception, the value of the effect, which is operator text and not a secret,
	/// and neither the pattern nor the reason code that sit beside it in the same configuration, which must never appear.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddPolicyEngine_WithAValueThatIsNotAnEffect_FailsTheStartOfTheHost_WithoutQuotingThePatternOrTheReasonCode()
	{
		// Arrange
		using IHost host = HostWith(new Dictionary<string, string?>
		{
			[$"{SECTION}:Rules:0:Effect"] = "effect-canary-4711",
			[$"{SECTION}:Rules:0:ReasonCode"] = "reason-canary-7777",
			[$"{SECTION}:Rules:0:Commands:0"] = "pattern-canary-9999(",
		});

		// Act
		Exception failure = await Assert.ThrowsAnyAsync<Exception>(async () => await host.StartAsync(Ct));
		string text = failure.ToString();

		// Assert
		Assert.DoesNotContain("pattern-canary-9999", text, StringComparison.Ordinal);
		Assert.DoesNotContain("reason-canary-7777", text, StringComparison.Ordinal);
		Assert.Contains("Rules:0:Effect", text, StringComparison.Ordinal);
		Assert.Contains("effect-canary-4711", text, StringComparison.Ordinal);
		Assert.IsType<InvalidOperationException>(failure);
		Assert.NotNull(failure.InnerException);
	}

	/// <summary>
	/// Verifies that a pattern that is not valid in the configuration fails the start of the host with the fixed message and not the pattern.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddPolicyEngine_WithAPatternThatIsNotValid_FailsTheStartOfTheHostWithoutQuotingIt()
	{
		// Arrange
		using IHost host = HostWith(new Dictionary<string, string?>
		{
			[$"{SECTION}:Rules:0:Effect"] = "Deny",
			[$"{SECTION}:Rules:0:Commands:0"] = "^fine",
			[$"{SECTION}:Rules:0:Commands:1"] = "(?=canary-4711)x",
		});

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(async () => await host.StartAsync(Ct));

		// Assert
		Assert.Equal("Rules[0].Commands[1] " + NOT_RUNNABLE, Assert.Single(failure.Failures));
		Assert.DoesNotContain("canary", failure.ToString(), StringComparison.Ordinal);
	}

	private static IHost HostWith(Dictionary<string, string?> settings) =>
		Host.CreateDefaultBuilder()
			.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(settings))
			.ConfigureServices(static (_, services) => services.AddNetTiller().ConfigureGovernance(static governance => governance.AddPolicyEngine()))
			.Build();
}
