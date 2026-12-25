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
	[InlineData("cisco-ios-password-encryption", "service password-encryption", "no service password-encryption")]
	[InlineData("cisco-ios-aaa-new-model", "aaa new-model", "no aaa new-model")]
	[InlineData("cisco-ios-aaa-login-authentication", "aaa authentication login default group tacacs+ local", "aaa authentication login default none")]
	[InlineData("cisco-ios-aaa-login-authentication", "aaa authentication login default group tacacs+ local", "aaa authentication login default group tacacs+ none")]
	[InlineData("cisco-ios-aaa-exec-accounting", "aaa accounting exec default start-stop group tacacs+", "aaa accounting exec default none")]
	[InlineData("cisco-ios-no-enable-password", "", "enable password 0 InventedPasswordFour")]
	[InlineData("cisco-ios-no-enable-password", "", "enable password level 5 7 00000000000000")]
	[InlineData("cisco-ios-ssh-version-2", "ip ssh version 2", "ip ssh version 1")]
	[InlineData("cisco-ios-vty-ssh-only", " transport input ssh", " transport input telnet ssh")]
	[InlineData("cisco-ios-vty-ssh-only", " transport input ssh", " transport input ssh telnet")]
	[InlineData("cisco-ios-line-idle-timeout", " exec-timeout 10 0", " no exec-timeout")]
	[InlineData("cisco-ios-line-idle-timeout", " exec-timeout 10 0", " exec-timeout 0 0")]
	[InlineData("cisco-ios-line-idle-timeout", " exec-timeout 10 0", " exec-timeout 0")]
	[InlineData("cisco-ios-no-snmp-community", "", "snmp-server community example RO")]
	[InlineData("cisco-ios-logging-host", "logging host 192.0.2.10\n", "")]
	[InlineData("cisco-ios-ntp-server", "ntp server 192.0.2.20\n", "")]
	[InlineData("cisco-ios-login-banner", "banner login ^C\nAuthorized use only. Activity is recorded.\n^C\n", "")]
	[InlineData("cisco-ios-login-banner", "Authorized use only. Activity is recorded.\n", "")]
	[InlineData("cisco-ios-login-banner", "banner login ^C\nAuthorized use only. Activity is recorded.\n^C\n", "banner login ^C^C\n")]
	[InlineData("cisco-ios-user-nopassword", "", "username guest nopassword")]
	[InlineData("cisco-ios-no-snmp-community", "", "snmp-server host 192.0.2.12 traps vrf MGMT version 2c InventedCommunity")]
	[InlineData("cisco-ios-no-snmp-community", "", "snmp-server host 192.0.2.12 informs vrf MGMT version 1 InventedCommunity")]
	[InlineData("cisco-ios-no-snmp-community", "", "snmp-server host 192.0.2.12 udp-port 162 version 2c InventedCommunity")]
	[InlineData("cisco-ios-no-snmp-community", "", "snmp-server host 192.0.2.12 vrf MGMT udp-port 162 traps version 2c InventedCommunity")]
	[InlineData("cisco-ios-no-snmp-community", "", "snmp-server host 192.0.2.12 udp-port 162 informs vrf MGMT version 1 InventedCommunity")]
	[InlineData("cisco-ios-aaa-login-authentication", "aaa authentication login default group tacacs+ local", "aaa authentication login default NONE")]
	[InlineData("cisco-ios-aaa-exec-accounting", "aaa accounting exec default start-stop group tacacs+", "aaa accounting exec default None")]
	[InlineData("cisco-ios-user-nopassword", "", "username guest privilege 15 nopassword")]
	[InlineData("cisco-ios-user-nopassword", "", "username guest view operators nopassword")]
	[InlineData("cisco-ios-user-nopassword", "", "username guest privilege 7 view operators nopassword")]
	[InlineData("cisco-ios-no-snmp-community", "", "snmp-server host 192.0.2.12 version 1 InventedCommunity")]
	[InlineData("cisco-ios-no-snmp-community", "", "snmp-server host 192.0.2.12 version 2c InventedCommunity")]
	[InlineData("cisco-ios-no-snmp-community", "", "snmp-server host 192.0.2.12 traps version 2c InventedCommunity")]
	[InlineData("cisco-ios-no-snmp-community", "", "snmp-server host 192.0.2.12 informs version 2c InventedCommunity")]
	[InlineData("cisco-ios-no-snmp-community", "", "snmp-server host 192.0.2.12 vrf MGMT version 1 InventedCommunity")]
	[InlineData("cisco-ios-no-snmp-community", "", "snmp-server host 192.0.2.12 vrf MGMT traps version 2c InventedCommunity")]
	[InlineData("cisco-ios-no-snmp-community", "", "snmp-server host 192.0.2.12 vrf MGMT informs version 2c InventedCommunity udp-port 162")]
	[InlineData("cisco-ios-http-server-off", "no ip http server", "ip http server")]
	[InlineData("cisco-ios-http-server-off", "no ip http server\n", "")]
	[InlineData("cisco-ios-source-route-off", "no ip source-route", "ip source-route")]
	public void Evaluate_OneWeakness_IsFound(string ruleId, string line, string replacement) => AssertFound(ruleId, line, replacement);

	// A receiver with no version written sends with version 1, but its line is the masked community and nothing that a rule can ask for.
	[Fact]
	public void Evaluate_ReceiverWithoutAVersion_IsUndecided() => AssertUndecided("cisco-ios-no-snmp-community", "", "snmp-server host 192.0.2.12 InventedCommunity");

	[Theory]
	[InlineData(" exec-timeout 10 0", " exec-timeout 0 30")]
	[InlineData("aaa authentication login default group tacacs+ local", "aaa authentication login default local")]
	public void Evaluate_AnotherWayToWriteIt_Passes(string line, string replacement) => AssertPasses(line, replacement);
}
