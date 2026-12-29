// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// Which lines of a text are configuration. A line that is not, such as a comment or the rest of a quoted value, must neither pass a check nor hide the lines
/// around it. Every configuration here is invented.
/// </summary>
public sealed partial class ComplianceEvaluatorTests
{
	private const string HTTP_SERVER_ABSENT = """{ "kind": "absent", "literal": "ip http server" }""";

	// Two lines that each hold one delimiter would, read as the two ends of a text, hide every line between them from the rule.
	[Theory]
	[InlineData("cisco_ios", "^C")]
	[InlineData("cisco_nxos", "\u0003")]
	[InlineData("huawei_vrp", "^C")]
	public void Evaluate_ADelimiterOutsideABannerHeader_HidesNothing(string deviceType, string delimiter)
	{
		ComplianceRuleResult result = On(
			deviceType,
			HTTP_SERVER_ABSENT,
			"interface Ethernet1",
			" description uplink " + delimiter,
			"ip http server",
			"interface Ethernet2",
			" description peer " + delimiter);

		Assert.Equal(ComplianceOutcome.Error, result.Outcome);
	}

	[Theory]
	[InlineData("cisco_ios", "! transport input ssh")]
	[InlineData("cisco_ios", "  !transport input ssh")]
	[InlineData("juniper_junos", "## transport input ssh")]
	[InlineData("juniper_junos", "/* transport input ssh */")]
	[InlineData("juniper_junos", "/* before the change\ntransport input ssh\n*/")]
	[InlineData("fortinet", "#transport input ssh")]
	public void Evaluate_ACommentLine_DoesNotPassACheck(string deviceType, string comment)
	{
		ComplianceRuleResult result = On(deviceType, """{ "kind": "present", "regex": "transport input ssh" }""", "hostname edge-1", comment);

		Assert.Equal(ComplianceOutcome.Failed, result.Outcome);
	}

	// A comment says nothing about the blocks: the lines that are indented below one are configuration.
	[Theory]
	[InlineData("cisco_ios", "!")]
	[InlineData("fortinet", "#config-version=1")]
	[InlineData("juniper_junos", "/* kept */")]
	public void Evaluate_ALineBelowAComment_IsStillRead(string deviceType, string comment)
	{
		ComplianceRuleResult result = On(deviceType, HTTP_SERVER_ABSENT, comment, " ip http server");

		Assert.Equal(ComplianceOutcome.Failed, result.Outcome);
	}

	[Theory]
	[InlineData("/* never closed\nip http server")]
	[InlineData("/* closed */ ip http server")]
	[InlineData("/* closed\n*/ ip http server")]
	public void Evaluate_ACommentWithoutACertainEnd_GivesError(string text)
	{
		ComplianceRuleResult result = On("juniper_junos", HTTP_SERVER_ABSENT, "system {", "}", text);

		Assert.Equal(ComplianceOutcome.Error, result.Outcome);
	}

	[Theory]
	[InlineData("fortinet", "config system global\n    set alias \"first\nadmin-telnet enable\"\nend")]
	[InlineData("fortinet", "set comment \"first\nadmin-telnet enable\nlast\"")]
	[InlineData("juniper_junos", "system {\n    description \"first\n    admin-telnet enable;\nlast\";\n}")]
	[InlineData("vyos", "set service ssh banner 'first\nadmin-telnet enable'")]
	[InlineData("cisco_ios", "set note \"first\nadmin-telnet enable\"")]
	public void Evaluate_TheRestOfAQuotedValue_DoesNotPassACheck(string deviceType, string text)
	{
		ComplianceRuleResult result = On(deviceType, """{ "kind": "present", "regex": "admin-telnet" }""", "hostname edge-1", text);

		Assert.Equal(ComplianceOutcome.Failed, result.Outcome);
	}

	// Where the closing quote is missing, leaving lines out could hide configuration and reading them could pass on a value.
	[Theory]
	[InlineData("fortinet", "set alias \"first\nadmin-telnet enable")]
	[InlineData("fortinet", "set alias \"first\nadmin-telnet enable\nset comment \"")]
	[InlineData("fortinet", "set alias \"first\nadmin-telnet enable\nlast\" trailing")]
	public void Evaluate_AQuotedValueWithoutACertainEnd_GivesError(string deviceType, string text)
	{
		ComplianceRuleResult result = On(deviceType, """{ "kind": "present", "regex": "admin-telnet" }""", "hostname edge-1", text);

		Assert.Equal(ComplianceOutcome.Error, result.Outcome);
	}

	// An apostrophe or an inch mark inside a word opens no value.
	[Theory]
	[InlineData("vyos", "set interfaces ethernet eth0 description '19\" rack'")]
	[InlineData("fortinet", "set comment bob's")]
	[InlineData("juniper_junos", "set interfaces ge-0/0/0 description 19\"")]
	public void Evaluate_AQuoteInsideAWord_OpensNoValue(string deviceType, string line)
	{
		ComplianceRuleResult result = On(deviceType, """{ "kind": "present", "literal": "set service ssh" }""", line, "set service ssh");

		Assert.Equal(ComplianceOutcome.Passed, result.Outcome);
	}

	// An entry that did not come through redaction is redacted before it is read, and its lines keep their numbers.
	[Theory]
	[InlineData("\n")]
	[InlineData("\r\n")]
	[InlineData("\r")]
	public void Evaluate_AnEntryThatIsNotRedacted_ShowsNoSecretAndKeepsTheLineNumbers(string lineEnd)
	{
		string text = string.Join(lineEnd, "hostname edge-1", "enable password Zq9Mark", "ip http server");
		ComplianceRulePack pack = TestRulePacks.Load(TestRulePacks.Pack(
			TestRulePacks.Rule("password", """{ "kind": "absent", "regex": "^enable password" }"""),
			TestRulePacks.Rule("http", HTTP_SERVER_ABSENT)));

		ComplianceDeviceReport report = ComplianceEvaluator.Evaluate(Entry(text), new ComplianceDeviceFacts(), pack);

		Assert.Equal(
			[(2, "enable password <redacted>"), (3, "ip http server")],
			report.Results.SelectMany(static result => result.Evidence).Select(static evidence => (evidence.LineNumber, evidence.Line)));
	}

	[Fact]
	public void Evaluate_ATextWithMoreLinesThanTheCap_GivesError()
	{
		string text = "hostname edge-1" + new string('\n', ConfigBlockParser.MAX_LINES);

		ComplianceRuleResult result = On("cisco_ios", HTTP_SERVER_ABSENT, text);

		Assert.Equal(ComplianceOutcome.Error, result.Outcome);
	}
}
