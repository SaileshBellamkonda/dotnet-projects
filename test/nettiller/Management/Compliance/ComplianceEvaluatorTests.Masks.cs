// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// A masked value is unknown. A check that would pass over one, because nothing matched or because the match reads the mask itself, cannot be decided. Every
/// value here is invented.
/// </summary>
public sealed partial class ComplianceEvaluatorTests
{
	// The line types of a rule about a secret, decided by the words around the mask.
	[Theory]
	[InlineData("username <any> password 0", "username ops secret 9 <redacted>", ComplianceOutcome.Passed)]
	[InlineData("username <any> password 0", "username ops password 0 <redacted>", ComplianceOutcome.Failed)]
	[InlineData("username <any> password 0", "username ops password <redacted>", ComplianceOutcome.Error)]
	[InlineData("username <any> password 0", "username <redacted>", ComplianceOutcome.Error)]
	[InlineData("username <any> password 0", "<redacted>", ComplianceOutcome.Error)]
	[InlineData("snmp-server community <redacted> RW", "snmp-server community <redacted>", ComplianceOutcome.Error)]
	[InlineData("snmp-server community <redacted> RW", "snmp-server community <redacted> RW 10", ComplianceOutcome.Failed)]
	[InlineData("snmp-server community <redacted> RW", "snmp-server community **************** RW", ComplianceOutcome.Failed)]
	[InlineData("snmp-server community <redacted> RW", "snmp-server community \"<redacted>\" RW", ComplianceOutcome.Failed)]
	[InlineData("snmp-server community <redacted> RW", "snmp-server community visible RW", ComplianceOutcome.Failed)]
	[InlineData("set password plain", "set password ****************", ComplianceOutcome.Error)]
	[InlineData("set password plain", "set password \"<redacted>\"", ComplianceOutcome.Error)]
	[InlineData("description plain", "description ***", ComplianceOutcome.Passed)]
	[InlineData("community <redacted> authorization read-write", "community <redacted>;", ComplianceOutcome.Error)]
	[InlineData("ip http server", "ip <redacted>", ComplianceOutcome.Error)]
	[InlineData("ip http server", "no <redacted>", ComplianceOutcome.Passed)]
	// Redaction leaves two quotes as they are, so a mask never stands for an empty value.
	[InlineData("encrypted-password \\\"\\\"", "encrypted-password <redacted>", ComplianceOutcome.Passed)]
	[InlineData("encrypted-password ''", "encrypted-password <redacted>", ComplianceOutcome.Passed)]
	[InlineData("encrypted-password \\\"\\\"", "encrypted-password \"\"", ComplianceOutcome.Failed)]
	[InlineData("encrypted-password \\\"\\\"", "<redacted>", ComplianceOutcome.Error)]
	public void Evaluate_AbsentLiteral_ReadsAMaskAsAnUnknownValue(string literal, string line, ComplianceOutcome expected)
	{
		ComplianceRuleResult result = Single($$"""{ "kind": "absent", "literal": "{{literal}}" }""", "hostname edge-1", line);

		Assert.Equal(expected, result.Outcome);
	}

	// An expression is decided by a masked line only when its match reads no mask, or it starts with words that differ from the line before the mask.
	[Theory]
	[InlineData("absent", "^ip http", ComplianceOutcome.Passed)]
	[InlineData("absent", "^snmp-server community \\\\S+ RW", ComplianceOutcome.Error)]
	[InlineData("absent", "^snmp-server community \\\\S+ RO", ComplianceOutcome.Failed)]
	[InlineData("absent", "^snmp-server comm", ComplianceOutcome.Failed)]
	[InlineData("absent", "^snmp-server contact", ComplianceOutcome.Passed)]
	[InlineData("absent", "^snmp-server host|public", ComplianceOutcome.Error)]
	// A parenthesis inside a class or a comment opens no group, so the alternative after it is outside every group.
	[InlineData("absent", "^x[](]|public", ComplianceOutcome.Error)]
	[InlineData("absent", "^x[^](]|public", ComplianceOutcome.Error)]
	[InlineData("absent", "^x(?#()|public", ComplianceOutcome.Error)]
	[InlineData("absent", "^x(?x) #(\\n|public", ComplianceOutcome.Error)]
	[InlineData("absent", "^(snmp|ntp) x", ComplianceOutcome.Error)]
	[InlineData("absent", "^snmp-serverx? y", ComplianceOutcome.Error)]
	[InlineData("absent", "^(?i)ip http", ComplianceOutcome.Error)]
	[InlineData("present", "^snmp-server community", ComplianceOutcome.Passed)]
	// The mask is ten characters long: an expression that asks for a long value must not be satisfied by it.
	[InlineData("present", "^snmp-server community \\\\S{8,} RO", ComplianceOutcome.Error)]
	[InlineData("present", "RO$", ComplianceOutcome.Passed)]
	[InlineData("present", "^ntp server", ComplianceOutcome.Failed)]
	public void Evaluate_Expression_IsNotDecidedByTheTextOfAMask(string kind, string regex, ComplianceOutcome expected)
	{
		ComplianceRuleResult result = Single($$"""{ "kind": "{{kind}}", "regex": "{{regex}}" }""", "hostname edge-1", "snmp-server community <redacted> RO");

		Assert.Equal(expected, result.Outcome);
	}

	// A line that is not found may be the masked one, so a check that asks for it cannot say that it is missing.
	[Theory]
	[InlineData("""{ "kind": "present", "literal": "transport input ssh" }""", "line vty 0 4", "<redacted>")]
	[InlineData("""{ "kind": "present", "literal": "ip http server" }""", "hostname edge-1", "ip <redacted>")]
	[InlineData("""{ "kind": "present", "regex": "transport input ssh" }""", "hostname edge-1", "<redacted>")]
	[InlineData(ORDER, "permit tcp any any eq 22", "<redacted>")]
	[InlineData(ORDER, "<redacted>", "deny ip any any")]
	public void Evaluate_ALineThatAMaskMayHide_IsNotReportedAsMissing(string check, string first, string second)
	{
		ComplianceRuleResult result = Single(check, first, second);

		Assert.Equal(ComplianceOutcome.Error, result.Outcome);
		Assert.Contains(result.Evidence, static evidence => evidence.Line.Contains(ConfigRedactor.MASK, StringComparison.Ordinal));
	}

	// The masked line could be the first step, which would put the second one after it.
	[Fact]
	public void Evaluate_OrderedCheckWithAMaskBeforeTheFirstStepFound_GivesError()
	{
		ComplianceRuleResult result = Single(ORDER, "<redacted>", "deny ip any any", "permit tcp any any eq 22");

		Assert.Equal(ComplianceOutcome.Error, result.Outcome);
	}

	// A redaction that fails as a whole leaves nothing to read.
	[Theory]
	[InlineData("present")]
	[InlineData("absent")]
	public void Evaluate_WholeTextMasked_GivesError(string kind)
	{
		ComplianceRuleResult result = Single($$"""{ "kind": "{{kind}}", "literal": "ip http server" }""", "<redacted>");

		Assert.Equal(ComplianceOutcome.Error, result.Outcome);
	}

	// The loader reads a number at the end of a literal as the way a value is stored, so such a rule loads; the mask keeps it from passing.
	[Fact]
	public void Evaluate_LiteralThatNamesAShortSecret_DoesNotPass()
	{
		ComplianceRuleResult result = Single("""{ "kind": "absent", "literal": "tacacs-server key 42" }""", "tacacs-server key <redacted>");

		Assert.Equal(ComplianceOutcome.Error, result.Outcome);
	}

	[Theory]
	[InlineData("absent", false, ComplianceOutcome.Error)]
	[InlineData("absent", true, ComplianceOutcome.Error)]
	[InlineData("present", false, ComplianceOutcome.Error)]
	public void Evaluate_SectionWhoseParentIsMasked_GivesError(string kind, bool requireSection, ComplianceOutcome expected)
	{
		string check = $$"""{ "kind": "section", "literal": "interface ", "requireSection": {{(requireSection ? "true" : "false")}}, "checks": [ { "kind": "{{kind}}", "literal": "shutdown" } ] }""";

		ComplianceRuleResult result = Single(check, "hostname edge-1", "<redacted>", " no shutdown");

		Assert.Equal(expected, result.Outcome);
	}

	// A block that is found and passes does not speak for one that a mask may hide; a block that fails is a failure either way.
	[Theory]
	[InlineData(" no ip proxy-arp", ComplianceOutcome.Error)]
	[InlineData(" ip proxy-arp", ComplianceOutcome.Failed)]
	public void Evaluate_SectionBesideAMaskedLine_PassesNever(string line, ComplianceOutcome expected)
	{
		ComplianceRuleResult result = Single(INTERFACE_HAS_NO_PROXY_ARP, "interface Ethernet1", line, "<redacted>");

		Assert.Equal(expected, result.Outcome);
	}

	// A masked line outside the block that is searched says nothing about the block.
	[Fact]
	public void Evaluate_MaskedLineOutsideTheBlock_DoesNotDisturbIt()
	{
		const string CHECK = """{ "kind": "section", "literal": "line vty", "checks": [ { "kind": "absent", "literal": "transport input telnet" } ] }""";

		ComplianceRuleResult result = Single(CHECK, "snmp-server community <redacted> RO", "line vty 0 4", " transport input ssh");

		Assert.Equal(ComplianceOutcome.Passed, result.Outcome);
	}

	// The body of a complete private key block is not a configuration line.
	[Theory]
	[InlineData("-----END PRIVATE KEY-----", ComplianceOutcome.Passed)]
	[InlineData("<redacted>", ComplianceOutcome.Error)]
	public void Evaluate_PrivateKeyBlock_DoesNotCountWhenItIsComplete(string lastLine, ComplianceOutcome expected)
	{
		ComplianceRuleResult result = Single(NO_HTTP_SERVER, "hostname edge-1", "-----BEGIN PRIVATE KEY-----", "<redacted>", "<redacted>", lastLine);

		Assert.Equal(expected, result.Outcome);
	}

	// A key marker inside a banner must not turn the masked lines after it into a key body.
	[Fact]
	public void Evaluate_KeyMarkerInsideABanner_DoesNotHideAMaskedLine()
	{
		ComplianceRuleResult result = Single(
			NO_HTTP_SERVER,
			"banner motd ^C",
			"-----BEGIN PRIVATE KEY-----",
			"^C",
			"<redacted>",
			"banner login ^C",
			"-----END PRIVATE KEY-----",
			"^C",
			"hostname edge-1");

		Assert.Equal(ComplianceOutcome.Error, result.Outcome);
	}

	// Lines between two markers that are not all masked are not the body of a key.
	[Fact]
	public void Evaluate_KeyMarkersAroundConfiguration_DoNotExcuseItsMaskedLines()
	{
		ComplianceRuleResult result = Single(NO_HTTP_SERVER, "-----BEGIN PRIVATE KEY-----", "hostname edge-1", "<redacted>", "-----END PRIVATE KEY-----");

		Assert.Equal(ComplianceOutcome.Error, result.Outcome);
	}
}
