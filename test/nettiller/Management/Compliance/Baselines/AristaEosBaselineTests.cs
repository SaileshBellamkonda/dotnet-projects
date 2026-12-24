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
	[InlineData("management telnet\n   shutdown", "management telnet\n   no shutdown")]
	[InlineData("   no protocol http\n", "   protocol http\n")]
	[InlineData("   idle-timeout 10\n   no shutdown", "   idle-timeout 0\n   no shutdown")]
	[InlineData("", "snmp-server community example ro")]
	[InlineData("logging host 192.0.2.10\n", "")]
	[InlineData("ntp server 192.0.2.20\n", "")]
	[InlineData("aaa authorization exec default group tacacs+ local\n", "")]
	[InlineData("no aaa root", "aaa root secret sha512 $6$invented$InventedHashValue")]
	[InlineData("banner login\nAuthorized use only. Activity is recorded.\nEOF\n", "")]
	[InlineData("", "aaa authentication policy local allow-nopassword-remote-login")]
	[InlineData("logging host 192.0.2.10\n", "logging vrf MGMT protocol tcp\n")]
	[InlineData("aaa authentication policy lockout failure 3 window 60 duration 120\n", "")]
	[InlineData("   password minimum length 12\n", "")]
	public void Evaluate_OneWeakness_IsFound(string line, string replacement) => AssertFound(line, replacement);

	[Theory]
	[InlineData("logging host 192.0.2.10\n", "logging vrf MGMT host 192.0.2.10\n")]
	[InlineData("   password minimum length 12\n", "   password policy strong\n      minimum length 12\n")]
	public void Evaluate_AnotherWayToWriteIt_Passes(string line, string replacement) => AssertPasses(line, replacement);
}
