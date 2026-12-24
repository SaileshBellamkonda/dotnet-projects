// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Baselines;

/// <summary>
/// The rules of Cisco IOS and IOS XE.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoIosBaselineTests() : PlatformBaselineTests("cisco-ios", "cisco_ios", "cisco_xe")
{
	[Theory]
	[InlineData("service password-encryption", "no service password-encryption")]
	[InlineData("aaa new-model", "no aaa new-model")]
	[InlineData("ip ssh version 2", "ip ssh version 1")]
	[InlineData(" transport input ssh", " transport input telnet ssh")]
	[InlineData(" transport input ssh", " transport input ssh telnet")]
	[InlineData(" exec-timeout 10 0", " no exec-timeout")]
	[InlineData(" exec-timeout 10 0", " exec-timeout 0 0")]
	[InlineData("", "snmp-server community example RO")]
	[InlineData("logging host 192.0.2.10\n", "")]
	[InlineData("ntp server 192.0.2.20\n", "")]
	[InlineData("banner login ^C\nAuthorized use only. Activity is recorded.\n^C\n", "")]
	[InlineData("no ip http server", "ip http server")]
	[InlineData("no ip source-route", "ip source-route")]
	public void Evaluate_OneWeakness_IsFound(string line, string replacement) => AssertFound(line, replacement);
}
