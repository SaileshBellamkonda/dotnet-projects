// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Baselines;

/// <summary>
/// The rules of VyOS.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class VyosBaselineTests() : PlatformBaselineTests("vyos", "vyos")
{
	[Theory]
	[InlineData("", "set service telnet port '23'")]
	[InlineData("set service ssh disable-password-authentication\n", "")]
	[InlineData("", "set service snmp community example authorization 'rw'")]
	[InlineData("set system syslog host 192.0.2.10 facility all level 'info'\n", "")]
	[InlineData("set service ntp server 192.0.2.20\n", "")]
	[InlineData("set system login banner pre-login 'Authorized use only. Activity is recorded.'\n", "")]
	[InlineData("set system login timeout '600'\n", "")]
	[InlineData("set firewall global-options ip-src-route 'disable'", "set firewall global-options ip-src-route 'enable'")]
	[InlineData("set firewall global-options receive-redirects 'disable'", "set firewall global-options receive-redirects 'enable'")]
	[InlineData("", "set system login user vyos authentication encrypted-password '$6$invented$InventedHashValueTwo'")]
	[InlineData("set service ssh listen-address '192.0.2.9'\n", "")]
	[InlineData("set firewall global-options send-redirects 'disable'", "set firewall global-options send-redirects 'enable'")]
	[InlineData("set firewall global-options source-validation 'strict'", "set firewall global-options source-validation 'disable'")]
	[InlineData("", "set firewall global-options syn-cookies 'disable'")]
	[InlineData("", "set firewall global-options broadcast-ping 'enable'")]
	public void Evaluate_OneWeakness_IsFound(string line, string replacement) => AssertFound(line, replacement);

	[Theory]
	[InlineData("set system syslog host 192.0.2.10", "set system syslog remote 192.0.2.10")]
	[InlineData("set firewall global-options source-validation 'strict'", "set firewall global-options source-validation 'loose'")]
	public void Evaluate_AnotherWayToWriteIt_Passes(string line, string replacement) => AssertPasses(line, replacement);
}
