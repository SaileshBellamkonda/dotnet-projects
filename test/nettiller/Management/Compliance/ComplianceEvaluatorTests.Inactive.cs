// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// Lines that a device holds but does not run, which are no configuration, and literals, which match whole words. Every configuration is invented.
/// </summary>
public sealed partial class ComplianceEvaluatorTests
{
	[Theory]
	[InlineData("ip ssh version 2", "ip ssh version 2", ComplianceOutcome.Failed)]
	[InlineData("ip ssh version 2", "ip ssh version 2 extra", ComplianceOutcome.Failed)]
	[InlineData("ip ssh version 2", "ip ssh version 2;", ComplianceOutcome.Failed)]
	[InlineData("ip ssh version 2", "ip ssh version 20", ComplianceOutcome.Passed)]
	[InlineData("ip ssh version 2", "ip ssh version 2.0", ComplianceOutcome.Passed)]
	[InlineData("ip http", "ip http-server", ComplianceOutcome.Passed)]
	[InlineData("interface Ethernet1", "interface Ethernet1/1", ComplianceOutcome.Passed)]
	[InlineData("vlan 10", "vlan 10,20", ComplianceOutcome.Passed)]
	[InlineData("ssh", "ssh{", ComplianceOutcome.Failed)]
	// A literal that ends between words says nothing about what follows.
	[InlineData("interface ", "interface Ethernet1", ComplianceOutcome.Failed)]
	[InlineData("<enabled>", "<enabled>yes</enabled>", ComplianceOutcome.Failed)]
	[InlineData("<enabled>yes", "<enabled>yes</enabled>", ComplianceOutcome.Failed)]
	// A quote ends a value, and a literal may end where one starts.
	[InlineData("set comment \\\"", "set comment \"lab\"", ComplianceOutcome.Failed)]
	[InlineData("set comment \\\"lab", "set comment \"lab\"", ComplianceOutcome.Failed)]
	[InlineData("set comment \\\"lab", "set comment \"label\"", ComplianceOutcome.Passed)]
	// A mask is a whole value, whatever touches it.
	[InlineData("copy ftp://ops:<redacted>", "copy ftp://ops:<redacted>@192.0.2.1/a", ComplianceOutcome.Failed)]
	[InlineData("copy ftp://ops:<any>", "copy ftp://ops:<redacted>@192.0.2.1/a", ComplianceOutcome.Failed)]
	// A mask where the last word would go on may hide the rest of it.
	[InlineData("snmp-server location lab", "snmp-server location lab<redacted>", ComplianceOutcome.Error)]
	public void Evaluate_Literal_MatchesWholeWords(string literal, string line, ComplianceOutcome expected)
	{
		ComplianceRuleResult result = Single($$"""{ "kind": "absent", "literal": "{{literal}}" }""", "hostname edge-1", line);

		Assert.Equal(expected, result.Outcome);
	}

	[Theory]
	[InlineData("juniper", "inactive: services {")]
	[InlineData("juniper_junos", "protect: inactive: services {")]
	[InlineData("juniper_junos", "inactive: protect: services {")]
	public void Evaluate_InactiveBlockOfJunos_IsNoConfiguration(string deviceType, string header)
	{
		string[] lines = ["system {", "    " + header, "        ssh;", "        telnet;", "    }", "    host-name edge-1;", "}"];

		Assert.Equal(ComplianceOutcome.Failed, On(deviceType, """{ "kind": "present", "literal": "ssh" }""", lines).Outcome);
		Assert.Equal(ComplianceOutcome.Passed, On(deviceType, """{ "kind": "absent", "literal": "telnet" }""", lines).Outcome);
		Assert.Equal(ComplianceOutcome.Passed, On(deviceType, """{ "kind": "present", "literal": "host-name" }""", lines).Outcome);
	}

	[Fact]
	public void Evaluate_InactiveStatementOfJunos_IsNoConfiguration()
	{
		Assert.Equal(ComplianceOutcome.Passed, On("juniper_junos", """{ "kind": "absent", "regex": "telnet" }""", "host-name edge-1;", "inactive: telnet;").Outcome);
		Assert.Equal(ComplianceOutcome.Error, On("juniper_junos", """{ "kind": "absent", "regex": "telnet" }""", "inactive: telnet;").Outcome);
	}

	[Theory]
	[InlineData("deactivate system services telnet", ComplianceOutcome.Passed)]
	[InlineData("deactivate system services", ComplianceOutcome.Passed)]
	[InlineData("deactivate system", ComplianceOutcome.Passed)]
	[InlineData("deactivate system services tel", ComplianceOutcome.Failed)]
	[InlineData("deactivate system services telnet port", ComplianceOutcome.Failed)]
	[InlineData("deactivate protocols", ComplianceOutcome.Failed)]
	public void Evaluate_DeactivatedPathOfJunos_TakesTheStatementsBelowItOut(string statement, ComplianceOutcome expected)
	{
		ComplianceRuleResult result = On(
			"juniper_junos",
			"""{ "kind": "absent", "regex": "telnet" }""",
			"set snmp location lab",
			"set system services telnet",
			statement);

		// The statement that deactivates is none of the configuration either, so only the statement it names can be found.
		Assert.Equal(expected, result.Outcome);
		Assert.All(result.Evidence, static evidence => Assert.StartsWith("set ", evidence.Line, StringComparison.Ordinal));
	}

	// Which community a masked path names cannot be told: the statement may be in force, so it can fail a rule and cannot pass one.
	[Theory]
	[InlineData("set snmp community <redacted> authorization read-write", "deactivate snmp community <redacted>")]
	[InlineData("set snmp community <redacted> authorization read-write", "deactivate snmp community lab")]
	[InlineData("set snmp community lab authorization read-write", "deactivate snmp community <redacted>")]
	public void Evaluate_DeactivatedPathWithAMask_LeavesTheStatementInDoubt(string statement, string deactivation)
	{
		string[] lines = ["set system host-name edge-1", statement, deactivation];

		Assert.Equal(ComplianceOutcome.Failed, On("juniper", """{ "kind": "absent", "regex": "authorization read-write" }""", lines).Outcome);
		Assert.Equal(ComplianceOutcome.Error, On("juniper", """{ "kind": "present", "regex": "authorization read-write" }""", lines).Outcome);
	}

	[Theory]
	[InlineData("cisco_ios")]
	[InlineData("cisco_xe")]
	public void Evaluate_BodyOfAnIosMacro_IsNoConfiguration(string deviceType)
	{
		string[] lines = ["macro name guest", "switchport mode access", "no cdp enable", "@", "macro global description guest", "hostname edge-1"];

		Assert.Equal(ComplianceOutcome.Failed, On(deviceType, """{ "kind": "present", "literal": "switchport mode access" }""", lines).Outcome);
		Assert.Equal(ComplianceOutcome.Passed, On(deviceType, """{ "kind": "absent", "literal": "no cdp enable" }""", lines).Outcome);
		Assert.Equal(ComplianceOutcome.Passed, On(deviceType, """{ "kind": "present", "literal": "macro name guest" }""", lines).Outcome);
		Assert.Equal(ComplianceOutcome.Passed, On(deviceType, """{ "kind": "present", "literal": "macro global description" }""", lines).Outcome);
	}

	[Fact]
	public void Evaluate_BodyOfATriggeredIosMacro_IsNoConfiguration()
	{
		string[] lines = ["macro auto execute CUSTOM_EVENT {", "  if [[ $LINKUP -eq YES ]]; then", "  switchport mode access", "  fi", "}", "hostname edge-1"];

		Assert.Equal(ComplianceOutcome.Failed, On("cisco_ios", """{ "kind": "present", "literal": "switchport mode access" }""", lines).Outcome);
		Assert.Equal(ComplianceOutcome.Passed, On("cisco_ios", """{ "kind": "present", "literal": "hostname" }""", lines).Outcome);
	}

	[Theory]
	[InlineData("macro name guest")]
	[InlineData("macro auto execute CUSTOM_EVENT {")]
	public void Evaluate_IosMacroWithoutAnEnd_GivesError(string opening)
	{
		ComplianceRuleResult result = On("cisco_ios", """{ "kind": "present", "literal": "hostname" }""", "hostname edge-1", opening, "switchport mode access");

		Assert.Equal(ComplianceOutcome.Error, result.Outcome);
	}

	// The result of one rule over a configuration of a device type.
	private static ComplianceRuleResult On(string deviceType, string check, params string[] lines)
	{
		ComplianceRulePack pack = TestRulePacks.Load(TestRulePacks.Pack(TestRulePacks.Rule("rule", check)));
		ComplianceDeviceReport report = ComplianceEvaluator.Evaluate(Entry(string.Join('\n', lines) + "\n", deviceType), new ComplianceDeviceFacts(), pack);
		return Assert.Single(report.Results);
	}
}
