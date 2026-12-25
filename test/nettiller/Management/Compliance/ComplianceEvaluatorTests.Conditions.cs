// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// An absent check that names several patterns, and a section check that asks only the blocks that hold a line. Every value here is invented.
/// </summary>
public sealed partial class ComplianceEvaluatorTests
{
	private const string NONE_OF = """{ "kind": "absent", "lines": [ { "literal": "ip http server" }, { "literal": "snmp-server host <any> version 2c" }, { "regex": "^service pad$" } ] }""";

	// Fails where the block is switched on and has the line, and is not asked where it is off.
	private const string WHERE_ON = """
		{ "kind": "section", "literal": "management api", "requireSection": true, "when": { "literal": "no shutdown" }, "checks": [ { "kind": "absent", "literal": "protocol http" } ] }
		""";

	[Theory]
	[InlineData("hostname edge-2", ComplianceOutcome.Passed)]
	[InlineData("ip http server", ComplianceOutcome.Failed)]
	[InlineData("snmp-server host 192.0.2.1 version 2c <redacted>", ComplianceOutcome.Failed)]
	[InlineData("snmp-server host 192.0.2.1 version 3 priv <redacted>", ComplianceOutcome.Passed)]
	[InlineData("service pad", ComplianceOutcome.Failed)]
	[InlineData("snmp-server host 192.0.2.1 <redacted>", ComplianceOutcome.Error)]
	public void Evaluate_AbsentCheckWithLines_FailsOnAnyOfThem(string line, ComplianceOutcome expected)
	{
		ComplianceRuleResult result = Single(NONE_OF, "hostname edge-1", line);

		Assert.Equal(expected, result.Outcome);
	}

	// A line that was read is a failure, whatever a mask beside it hides, and every line that is found is shown.
	[Fact]
	public void Evaluate_AbsentCheckWithLines_ShowsTheLinesItFound()
	{
		ComplianceRuleResult result = Single(NONE_OF, "service pad", "snmp-server host 192.0.2.1 <redacted>", "ip http server");

		Assert.Equal(ComplianceOutcome.Failed, result.Outcome);
		Assert.Equal(["service pad", "ip http server"], result.Evidence.Select(static evidence => evidence.Line));
	}

	[Theory]
	[InlineData(" protocol http\n no shutdown", ComplianceOutcome.Failed)]
	[InlineData(" protocol http\n shutdown", ComplianceOutcome.Passed)]
	[InlineData(" protocol http", ComplianceOutcome.Passed)]
	[InlineData(" protocol https\n no shutdown", ComplianceOutcome.Passed)]
	public void Evaluate_SectionWithACondition_AsksOnlyTheBlocksThatHoldTheLine(string body, ComplianceOutcome expected)
	{
		ComplianceRuleResult result = Single(WHERE_ON, "hostname edge-1", "management api", body);

		Assert.Equal(expected, result.Outcome);
	}

	[Fact]
	public void Evaluate_SectionWithACondition_ShowsTheLineThatPutTheBlockInQuestion()
	{
		ComplianceRuleResult result = Single(WHERE_ON, "management api", " protocol http", " no shutdown");

		Assert.Equal(["management api", " protocol http", " no shutdown"], result.Evidence.Select(static evidence => evidence.Line));
	}

	// The condition narrows what is asked, not which blocks there are: a block that is required is there without the line too.
	[Fact]
	public void Evaluate_RequiredSectionWithACondition_StillFailsWithoutTheBlock()
	{
		ComplianceRuleResult result = Single(WHERE_ON, "hostname edge-1");

		Assert.Equal(ComplianceOutcome.Failed, result.Outcome);
	}

	// Whether the block is in question cannot be told where a mask may hide the line: what would fail is then undecided, and what passes stays passed.
	[Theory]
	[InlineData(" ip http server", ComplianceOutcome.Error)]
	[InlineData(" no ip http server", ComplianceOutcome.Passed)]
	public void Evaluate_SectionWhoseConditionAMaskMayHide_DoesNotFail(string line, ComplianceOutcome expected)
	{
		const string CHECK = """
			{ "kind": "section", "literal": "group", "when": { "literal": "host <any> version 3" }, "checks": [ { "kind": "absent", "literal": "ip http server" } ] }
			""";

		ComplianceRuleResult result = Single(CHECK, "group a", " host 192.0.2.1 <redacted>", line);

		Assert.Equal(expected, result.Outcome);
	}
}
