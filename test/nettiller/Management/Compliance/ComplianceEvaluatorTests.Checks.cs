// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// What the checks ask beyond their first examples, what is never a pass, and what a result shows of the configuration.
/// </summary>
public sealed partial class ComplianceEvaluatorTests
{
	// Only the covered platforms are known: elsewhere neither the masking nor the layout of the text is.
	[Theory]
	[InlineData("acme_os")]
	[InlineData("cisco_wlc")]
	[InlineData(" ")]
	public void Evaluate_UnknownPlatform_GivesErrorForEveryRuleThatApplies(string deviceType)
	{
		ComplianceRulePack pack = TestRulePacks.Load(TestRulePacks.Pack(
			TestRulePacks.Rule("absent", NO_HTTP_SERVER),
			TestRulePacks.Rule("present", """{ "kind": "present", "literal": "hostname" }"""),
			TestRulePacks.Rule("other", NO_HTTP_SERVER, """{ "roles": [ "core" ] }""")));

		ComplianceDeviceReport report = ComplianceEvaluator.Evaluate(Entry("hostname edge-1\nip http server\n", deviceType), new ComplianceDeviceFacts(), pack);

		Assert.Equal([ComplianceOutcome.Error, ComplianceOutcome.Error, ComplianceOutcome.NotApplicable], report.Results.Select(static result => result.Outcome));
		Assert.All(report.Results, static result => Assert.Empty(result.Evidence));
	}

	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("cisco_xe")]
	[InlineData("cisco_xr")]
	[InlineData("cisco_nxos")]
	[InlineData("cisco_asa")]
	[InlineData("arista_eos")]
	[InlineData("juniper")]
	[InlineData("juniper_junos")]
	[InlineData("paloalto_panos")]
	[InlineData("fortinet")]
	[InlineData("huawei")]
	[InlineData("huawei_vrp")]
	[InlineData("huawei_vrpv8")]
	[InlineData("VyOS")]
	public void Evaluate_CoveredPlatform_IsDecided(string deviceType)
	{
		ComplianceRulePack pack = TestRulePacks.Load(TestRulePacks.Pack(TestRulePacks.Rule("rule", NO_HTTP_SERVER)));

		ComplianceDeviceReport report = ComplianceEvaluator.Evaluate(Entry("hostname edge-1\n", deviceType), new ComplianceDeviceFacts(), pack);

		Assert.Equal(ComplianceOutcome.Passed, Assert.Single(report.Results).Outcome);
	}

	[Theory]
	[InlineData("\n\n")]
	[InlineData("!\n! \n#\n")]
	[InlineData("}\n")]
	public void Evaluate_TextWithoutAConfigurationLine_GivesError(string text)
	{
		ComplianceRulePack pack = TestRulePacks.Load(TestRulePacks.Pack(TestRulePacks.Rule("rule", NO_HTTP_SERVER)));

		ComplianceDeviceReport report = ComplianceEvaluator.Evaluate(Entry(text), new ComplianceDeviceFacts(), pack);

		Assert.Equal(ComplianceOutcome.Error, Assert.Single(report.Results).Outcome);
	}

	// The parser refuses a text past its caps, and one with a banner that has no certain end.
	[Theory]
	[InlineData(9000)]
	[InlineData(0)]
	public void Evaluate_TextThatTheParserRefuses_GivesError(int lineLength)
	{
		string[] lines = lineLength > 0 ? ["hostname edge-1", new string('x', lineLength)] : ["hostname edge-1", "banner motd ^C", "welcome"];

		ComplianceRuleResult result = Single(NO_HTTP_SERVER, lines);

		Assert.Equal(ComplianceOutcome.Error, result.Outcome);
	}

	[Theory]
	[InlineData("present", ComplianceOutcome.Failed)]
	[InlineData("absent", ComplianceOutcome.Passed)]
	public void Evaluate_TextOfABanner_IsNoConfiguration(string kind, ComplianceOutcome expected)
	{
		ComplianceRuleResult result = Single(
			$$"""{ "kind": "{{kind}}", "literal": "service password-encryption" }""",
			"banner motd ^C",
			"service password-encryption",
			"<redacted>",
			"^C",
			"hostname edge-1");

		Assert.Equal(expected, result.Outcome);
	}

	[Fact]
	public void Evaluate_SectionChecks_ReachEveryDepthOfTheBlock_AndNest()
	{
		const string CHECK = """
			{ "kind": "section", "literal": "system", "requireSection": true, "checks": [
				{ "kind": "section", "literal": "services", "checks": [ { "kind": "absent", "literal": "telnet" } ] },
				{ "kind": "present", "literal": "ssh" } ] }
			""";

		ComplianceRuleResult passed = Single(CHECK, "system {", "    services {", "        ssh;", "    }", "}", "telnet;");
		ComplianceRuleResult failed = Single(CHECK, "system {", "    services {", "        ssh;", "        telnet;", "    }", "}");

		Assert.Equal(ComplianceOutcome.Passed, passed.Outcome);
		Assert.Equal(ComplianceOutcome.Failed, failed.Outcome);
		Assert.Equal([(1, "system {"), (2, "    services {"), (4, "        telnet;")], Shown(failed));
	}

	[Theory]
	[InlineData(false, ComplianceOutcome.Passed)]
	[InlineData(true, ComplianceOutcome.Failed)]
	public void Evaluate_SectionOfAParentAlone_HoldsNoLine(bool present, ComplianceOutcome expected)
	{
		string check = $$"""{ "kind": "section", "literal": "interface ", "checks": [ { "kind": "{{(present ? "present" : "absent")}}", "literal": "shutdown" } ] }""";

		ComplianceRuleResult result = Single(check, "interface Loopback0", "shutdown");

		Assert.Equal(expected, result.Outcome);
	}

	// A line of a later step that stands before the earlier ones is what an ordered list forbids, such as a deny before the permit.
	[Theory]
	[InlineData("deny,permit,deny", ComplianceOutcome.Failed)]
	[InlineData("permit,deny,permit", ComplianceOutcome.Passed)]
	[InlineData("permit", ComplianceOutcome.Failed)]
	[InlineData("<redacted>,permit,deny", ComplianceOutcome.Error)]
	[InlineData("permit,<redacted>,deny", ComplianceOutcome.Passed)]
	public void Evaluate_OrderedCheck_TakesNoLaterLineBeforeAnEarlierOne(string lines, ComplianceOutcome expected)
	{
		ArgumentNullException.ThrowIfNull(lines);
		const string CHECK = """{ "kind": "ordered", "lines": [ { "literal": "permit" }, { "literal": "deny" } ] }""";

		ComplianceRuleResult result = Single(CHECK, lines.Split(','));

		Assert.Equal(expected, result.Outcome);
	}

	[Fact]
	public void Evaluate_OrderedCheck_TakesALineThatIsAskedForTwice()
	{
		const string CHECK = """{ "kind": "ordered", "lines": [ { "literal": "remark" }, { "literal": "permit" }, { "literal": "remark" } ] }""";

		ComplianceRuleResult result = Single(CHECK, "remark a", "permit x", "remark b");

		Assert.Equal(ComplianceOutcome.Passed, result.Outcome);
		Assert.Equal([(1, "remark a"), (2, "permit x"), (3, "remark b")], Shown(result));
	}

	[Fact]
	public void Evaluate_Evidence_IsCappedInLinesAndInLength()
	{
		string[] lines = [.. Enumerable.Range(1, 30).Select(static index => "ip http server " + index.ToString(CultureInfo.InvariantCulture) + " " + new string('x', 700))];

		ComplianceRuleResult result = Single(NO_HTTP_SERVER, lines);

		Assert.Equal(20, result.Evidence.Count);
		Assert.Equal(Enumerable.Range(1, 20), result.Evidence.Select(static evidence => evidence.LineNumber));
		Assert.All(result.Evidence, static evidence => Assert.Equal(512, evidence.Line.Length));
	}

	// An error points at what could not be read.
	[Fact]
	public void Evaluate_Error_NamesTheMaskedLines()
	{
		ComplianceRuleResult result = Single(NO_HTTP_SERVER, "hostname edge-1", " <redacted>");

		Assert.Equal([(2, " <redacted>")], Shown(result));
	}

	[Fact]
	public void Evaluate_SameInputs_GiveTheSameResults()
	{
		ComplianceRuleResult first = Single(NO_HTTP_SERVER, "ip http server", "ip http server");
		ComplianceRuleResult second = Single(NO_HTTP_SERVER, "ip http server", "ip http server");

		Assert.Equal(first.Outcome, second.Outcome);
		Assert.Equal(first.Evidence, second.Evidence);
	}

	[Theory]
	[InlineData(true, false, false)]
	[InlineData(false, true, false)]
	[InlineData(false, false, true)]
	public void Evaluate_NullArgument_Throws(bool entry, bool facts, bool pack)
	{
		ComplianceRulePack rules = TestRulePacks.Load(TestRulePacks.Pack(TestRulePacks.Rule("rule", NO_HTTP_SERVER)));

		_ = Assert.Throws<ArgumentNullException>(() => ComplianceEvaluator.Evaluate(entry ? null! : Entry("hostname edge-1\n"), facts ? null! : new ComplianceDeviceFacts(), pack ? null! : rules));
	}

	private static List<(int LineNumber, string Line)> Shown(ComplianceRuleResult result) => [.. result.Evidence.Select(static evidence => (evidence.LineNumber, evidence.Line))];
}
