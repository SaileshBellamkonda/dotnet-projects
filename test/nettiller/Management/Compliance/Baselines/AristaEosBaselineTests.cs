// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Baselines;

/// <summary>
/// The rules of Arista EOS.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AristaEosBaselineTests() : PlatformBaselineTests("arista-eos", "arista_eos")
{
	[Theory]
	[InlineData("arista-eos-telnet-off", "management telnet\n   shutdown", "management telnet\n   no shutdown")]
	[InlineData("arista-eos-eapi-no-http", "   no protocol http\n", "   protocol http\n")]
	[InlineData("arista-eos-ssh-idle-timeout", "   idle-timeout 10\n   no shutdown", "   idle-timeout 0\n   no shutdown")]
	[InlineData("arista-eos-console-idle-timeout", "management console\n   idle-timeout 10", "management console\n   idle-timeout 0")]
	[InlineData("arista-eos-no-snmp-community", "", "snmp-server community example ro")]
	[InlineData("arista-eos-logging-host", "logging host 192.0.2.10\n", "")]
	[InlineData("arista-eos-logging-host", "logging host 192.0.2.10\n", "logging vrf MGMT protocol tcp\n")]
	[InlineData("arista-eos-ntp-server", "ntp server 192.0.2.20\n", "")]
	[InlineData("arista-eos-aaa-login-authentication", "aaa authentication login default group tacacs+ local", "aaa authentication login default none")]
	[InlineData("arista-eos-aaa-exec-authorization", "aaa authorization exec default group tacacs+ local\n", "")]
	[InlineData("arista-eos-aaa-exec-authorization", "aaa authorization exec default group tacacs+ local", "aaa authorization exec default group tacacs+ none")]
	[InlineData("arista-eos-aaa-exec-accounting", "aaa accounting exec default start-stop group tacacs+", "aaa accounting exec default none")]
	[InlineData("arista-eos-root-login-off", "no aaa root", "aaa root secret sha512 $6$invented$InventedHashValue")]
	[InlineData("arista-eos-login-banner", "banner login\nAuthorized use only. Activity is recorded.\nEOF\n", "")]
	[InlineData("arista-eos-no-remote-login-without-password", "", "aaa authentication policy local allow-nopassword-remote-login")]
	[InlineData("arista-eos-login-lockout", "aaa authentication policy lockout failure 3 window 60 duration 120\n", "")]
	[InlineData("arista-eos-password-length", "   password minimum length 12\n", "")]
	[InlineData("arista-eos-login-banner", "Authorized use only. Activity is recorded.\n", "")]
	[InlineData("arista-eos-user-nopassword", "", "username guest nopassword")]
	[InlineData("arista-eos-no-snmp-community", "", "snmp-server host 192.0.2.12 traps vrf MGMT version 2c InventedCommunity")]
	[InlineData("arista-eos-no-snmp-community", "", "snmp-server host 192.0.2.12 informs vrf MGMT version 1 InventedCommunity")]
	[InlineData("arista-eos-no-snmp-community", "", "snmp-server host 192.0.2.12 udp-port 162 version 2c InventedCommunity")]
	[InlineData("arista-eos-no-snmp-community", "", "snmp-server host 192.0.2.12 vrf MGMT udp-port 162 traps version 2c InventedCommunity")]
	[InlineData("arista-eos-no-snmp-community", "", "snmp-server host 192.0.2.12 udp-port 162 informs vrf MGMT version 1 InventedCommunity")]
	[InlineData("arista-eos-aaa-login-authentication", "aaa authentication login default group tacacs+ local", "aaa authentication login default NONE")]
	[InlineData("arista-eos-aaa-exec-accounting", "aaa accounting exec default start-stop group tacacs+", "aaa accounting exec default None")]
	[InlineData("arista-eos-password-length", "password minimum length 12", "password policy weak\n      minimum length 6")]
	[InlineData("arista-eos-user-nopassword", "", "username guest privilege 15 nopassword")]
	[InlineData("arista-eos-user-nopassword", "", "username guest role network-operator nopassword")]
	[InlineData("arista-eos-user-nopassword", "", "username guest privilege 15 role network-admin nopassword")]
	[InlineData("arista-eos-no-snmp-community", "", "snmp-server host 192.0.2.12 version 1 InventedCommunity")]
	[InlineData("arista-eos-no-snmp-community", "", "snmp-server host 192.0.2.12 version 2c InventedCommunity")]
	[InlineData("arista-eos-no-snmp-community", "", "snmp-server host 192.0.2.12 traps version 2c InventedCommunity")]
	[InlineData("arista-eos-no-snmp-community", "", "snmp-server host 192.0.2.12 informs version 2c InventedCommunity")]
	[InlineData("arista-eos-no-snmp-community", "", "snmp-server host 192.0.2.12 vrf MGMT version 1 InventedCommunity")]
	[InlineData("arista-eos-no-snmp-community", "", "snmp-server host 192.0.2.12 vrf MGMT traps version 2c InventedCommunity")]
	[InlineData("arista-eos-no-snmp-community", "", "snmp-server host 192.0.2.12 vrf MGMT informs version 2c InventedCommunity udp-port 162")]
	[InlineData("arista-eos-password-length", "password minimum length 12", "password minimum length 0")]
	[InlineData("arista-eos-password-length", "password minimum length 12", "password minimum length 1")]
	[InlineData("arista-eos-password-length", "password minimum length 12", "password minimum length 7")]
	public void Evaluate_OneWeakness_IsFound(string ruleId, string line, string replacement) => AssertFound(ruleId, line, replacement);

	// A receiver with no version written sends with version 1, but its line is the masked community and nothing that a rule can ask for.
	[Fact]
	public void Evaluate_ReceiverWithoutAVersion_IsUndecided() => AssertUndecided("arista-eos-no-snmp-community", "", "snmp-server host 192.0.2.12 InventedCommunity");

	[Theory]
	[InlineData("logging host 192.0.2.10\n", "logging vrf MGMT host 192.0.2.10\n")]
	[InlineData("password minimum length 12", "password minimum length 8")]
	[InlineData("   no protocol http\n   no shutdown", "   protocol http\n   shutdown")]
	[InlineData("   no protocol http\n   no shutdown", "   protocol http")]
	[InlineData("   password minimum length 12\n", "   password policy strong\n      minimum length 12\n")]
	public void Evaluate_AnotherWayToWriteIt_Passes(string line, string replacement) => AssertPasses(line, replacement);
}
