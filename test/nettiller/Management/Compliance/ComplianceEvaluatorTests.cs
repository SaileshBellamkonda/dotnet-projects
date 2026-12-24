// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

using GoldBull.NetTiller.Management.Archive;

namespace GoldBull.NetTiller.Management.Compliance;

// The configurations are invented. A test about one kind of check takes one rule and one text, and reads the one result.
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class ComplianceEvaluatorTests
{
	private const string INTERFACE_HAS_NO_PROXY_ARP =
		"""{ "kind": "section", "regex": "^interface ", "checks": [ { "kind": "present", "literal": "no ip proxy-arp" } ] }""";

	private const string ORDER = """{ "kind": "ordered", "lines": [ { "literal": "permit tcp any any eq 22" }, { "literal": "deny ip any any" } ] }""";

	private const string NO_HTTP_SERVER = """{ "kind": "absent", "literal": "ip http server" }""";

	[Theory]
	[InlineData("service password-encryption", ComplianceOutcome.Passed)]
	[InlineData("no service password-encryption", ComplianceOutcome.Failed)]
	public void Evaluate_PresentCheck_PassesWhenALineStartsWithTheLiteral(string line, ComplianceOutcome expected)
	{
		ComplianceRuleResult result = Single("""{ "kind": "present", "literal": "service password-encryption" }""", "hostname edge-1", line);

		Assert.Equal(("rule", ComplianceSeverity.High, expected), (result.RuleId, result.Severity, result.Outcome));
	}

	[Fact]
	public void Evaluate_AbsentCheck_FailsAndNamesTheLine()
	{
		ComplianceRuleResult result = Single(NO_HTTP_SERVER, "hostname edge-1", "ip http server");

		Assert.Equal(ComplianceOutcome.Failed, result.Outcome);
		Assert.Equal((2, "ip http server"), Assert.Single(result.Evidence.Select(static evidence => (evidence.LineNumber, evidence.Line))));
	}

	[Fact]
	public void Evaluate_AbsentCheck_PassesWhenNoLineMatches()
	{
		ComplianceRuleResult result = Single(NO_HTTP_SERVER, "hostname edge-1", "no ip http server");

		Assert.Equal(ComplianceOutcome.Passed, result.Outcome);
	}

	[Theory]
	[InlineData(" no ip proxy-arp", ComplianceOutcome.Passed)]
	[InlineData(" ip proxy-arp", ComplianceOutcome.Failed)]
	public void Evaluate_SectionCheck_AsksEveryBlock(string lineOfTheSecondBlock, ComplianceOutcome expected)
	{
		ComplianceRuleResult result = Single(
			INTERFACE_HAS_NO_PROXY_ARP,
			"interface GigabitEthernet0/1",
			" no ip proxy-arp",
			"!",
			"interface GigabitEthernet0/2",
			lineOfTheSecondBlock,
			"!");

		Assert.Equal(expected, result.Outcome);
	}

	[Theory]
	[InlineData(true, ComplianceOutcome.Failed)]
	[InlineData(false, ComplianceOutcome.Passed)]
	public void Evaluate_SectionThatIsNotThere_IsDecidedByRequireSection(bool requireSection, ComplianceOutcome expected)
	{
		string check = $$"""{ "kind": "section", "regex": "^router bgp ", "requireSection": {{(requireSection ? "true" : "false")}}, "checks": [ { "kind": "present", "literal": "bgp log-neighbor-changes" } ] }""";

		ComplianceRuleResult result = Single(check, "hostname edge-1");

		Assert.Equal(expected, result.Outcome);
	}

	[Theory]
	[InlineData("permit tcp any any eq 22", "deny ip any any", ComplianceOutcome.Passed)]
	[InlineData("deny ip any any", "permit tcp any any eq 22", ComplianceOutcome.Failed)]
	public void Evaluate_OrderedCheck_AsksForTheOrderOfTheRule(string first, string second, ComplianceOutcome expected)
	{
		ComplianceRuleResult result = Single(ORDER, first, second);

		Assert.Equal(expected, result.Outcome);
	}

	[Fact]
	public void Evaluate_EmptyText_NeverPasses()
	{
		ComplianceRulePack pack = TestRulePacks.Load(TestRulePacks.Pack(TestRulePacks.Rule("rule", NO_HTTP_SERVER)));

		ComplianceRuleResult result = Assert.Single(ComplianceEvaluator.Evaluate(Entry(string.Empty), new ComplianceDeviceFacts(), pack).Results);

		Assert.NotEqual(ComplianceOutcome.Passed, result.Outcome);
	}

	[Fact]
	public void Evaluate_DeviceWithoutAType_NeverPasses()
	{
		ComplianceRulePack pack = TestRulePacks.Load(TestRulePacks.Pack(TestRulePacks.Rule("rule", NO_HTTP_SERVER)));

		ComplianceRuleResult result = Assert.Single(
			ComplianceEvaluator.Evaluate(Entry("hostname edge-1\n", deviceType: string.Empty), new ComplianceDeviceFacts(), pack).Results);

		Assert.NotEqual(ComplianceOutcome.Passed, result.Outcome);
	}

	[Fact]
	public void Evaluate_SeveralRules_GivesOneResultEachInTheOrderOfThePack()
	{
		ComplianceRulePack pack = TestRulePacks.Load(TestRulePacks.Pack(
			TestRulePacks.Rule("z-first", NO_HTTP_SERVER),
			TestRulePacks.Rule("a-second", NO_HTTP_SERVER, """{ "deviceTypes": [ "arista_eos" ] }""")));

		ComplianceDeviceReport report = ComplianceEvaluator.Evaluate(Entry("hostname edge-1\n"), new ComplianceDeviceFacts(), pack);

		Assert.Equal("cmdb-100", report.DeviceKey);
		Assert.Equal(
			[("z-first", ComplianceOutcome.Passed), ("a-second", ComplianceOutcome.NotApplicable)],
			report.Results.Select(static result => (result.RuleId, result.Outcome)));
	}

	[Theory]
	[InlineData("""{ "deviceTypes": [ "cisco_ios" ] }""", ComplianceOutcome.Passed)]
	[InlineData("""{ "roles": [ "EDGE" ] }""", ComplianceOutcome.Passed)]
	[InlineData("""{ "roles": [ "core" ] }""", ComplianceOutcome.NotApplicable)]
	[InlineData("""{ "sites": [ "lab" ] }""", ComplianceOutcome.Passed)]
	[InlineData("""{ "sites": [ "head-office" ] }""", ComplianceOutcome.NotApplicable)]
	[InlineData("""{ "tags": [ "Backup" ] }""", ComplianceOutcome.Passed)]
	[InlineData("""{ "tags": [ "wan,backup" ] }""", ComplianceOutcome.NotApplicable)]
	[InlineData("""{ "excludedDevices": [ "cmdb-100" ] }""", ComplianceOutcome.NotApplicable)]
	[InlineData("""{ "excludedDevices": [ "cmdb-200" ] }""", ComplianceOutcome.Passed)]
	public void Evaluate_AppliesTo_SelectsTheDevices(string appliesTo, ComplianceOutcome expected)
	{
		ComplianceRulePack pack = TestRulePacks.Load(TestRulePacks.Pack(TestRulePacks.Rule("rule", NO_HTTP_SERVER, appliesTo)));
		ComplianceDeviceFacts facts = new()
		{
			Attributes = new Dictionary<string, string>(StringComparer.Ordinal) { ["role"] = "edge", ["site"] = "Lab", ["tags"] = "wan, backup" },
		};

		ComplianceRuleResult result = Assert.Single(ComplianceEvaluator.Evaluate(Entry("hostname edge-1\n"), facts, pack).Results);

		Assert.Equal(expected, result.Outcome);
	}

	// A line that is only the mask may have held what the rule forbids.
	[Fact]
	public void Evaluate_AbsentCheckOverAFullyMaskedLine_GivesError()
	{
		ComplianceRuleResult result = Single(NO_HTTP_SERVER, "hostname edge-1", ConfigRedactor.MASK);

		Assert.Equal(ComplianceOutcome.Error, result.Outcome);
	}

	[Theory]
	[InlineData("snmp-server community <redacted> RO", ComplianceOutcome.Passed)]
	[InlineData("snmp-server community <redacted> RW", ComplianceOutcome.Failed)]
	public void Evaluate_AbsentLiteralWithTheMask_ReadsTheWordsAroundIt(string line, ComplianceOutcome expected)
	{
		ComplianceRuleResult result = Single("""{ "kind": "absent", "literal": "snmp-server community <redacted> RW" }""", line);

		Assert.Equal(expected, result.Outcome);
	}

	// An expression cannot say which words of a masked line it needs, so nothing is concluded from its silence.
	[Fact]
	public void Evaluate_UnanchoredExpressionOverAMaskedLine_GivesError()
	{
		ComplianceRuleResult result = Single("""{ "kind": "absent", "regex": "version 1" }""", "snmp-server community <redacted> RO");

		Assert.Equal(ComplianceOutcome.Error, result.Outcome);
	}

	private static ConfigArchiveEntry Entry(string text, string deviceType = "cisco_ios") => new()
	{
		DeviceKey = "cmdb-100",
		Name = "edge-1",
		Source = ConfigSource.Running,
		DeviceType = deviceType,
		Text = text,
		Sha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text))),
		CapturedAt = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
	};

	// The result of one rule, with this check, over a configuration of these lines.
	private static ComplianceRuleResult Single(string check, params string[] lines)
	{
		ComplianceRulePack pack = TestRulePacks.Load(TestRulePacks.Pack(TestRulePacks.Rule("rule", check)));
		ComplianceDeviceReport report = ComplianceEvaluator.Evaluate(Entry(string.Join('\n', lines) + "\n"), new ComplianceDeviceFacts(), pack);
		return Assert.Single(report.Results);
	}
}
