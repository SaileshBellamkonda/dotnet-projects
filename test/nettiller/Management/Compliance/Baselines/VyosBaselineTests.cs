// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.Baselines;

/// <summary>
/// The rules of VyOS, which read the brace format of <c>show configuration</c>, the text that the archive stores.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class VyosBaselineTests() : PlatformBaselineTests("vyos", "vyos")
{
	[Theory]
	[InlineData("vyos-telnet-off", "service {\n", "service {\n    telnet {\n        port 23\n    }\n")]
	[InlineData("vyos-ssh-keys-only", "        disable-password-authentication\n", "")]
	[InlineData("vyos-ssh-listen-address", "        listen-address 192.0.2.9\n", "")]
	[InlineData("vyos-ssh-listen-address", "listen-address 192.0.2.9", "listen-address 0.0.0.0")]
	[InlineData("vyos-ssh-listen-address", "listen-address 192.0.2.9", "listen-address ::")]
	[InlineData("vyos-ssh-listen-address", "        listen-address 192.0.2.9\n", "        listen-address 192.0.2.9\n        listen-address ::\n")]
	[InlineData("vyos-user-credentials", "                encrypted-password $6$invented$InventedHashValueOne\n                plaintext-password \"\"\n                public-keys admin@example.net {\n                    type ssh-ed25519\n                }\n", "                plaintext-password \"\"\n")]
	[InlineData("vyos-user-credentials", "encrypted-password $6$invented$InventedHashValueOne", "encrypted-password \"\"")]
	[InlineData("vyos-user-credentials", "    login {\n", "    login {\n        user guest {\n            full-name Guest\n        }\n")]
	[InlineData("vyos-no-snmp-community", "    snmp {\n", "    snmp {\n        community example {\n            authorization ro\n        }\n")]
	[InlineData("vyos-no-snmp-community", "    snmp {\n", "    snmp {\n        trap-target 192.0.2.5 {\n            community example\n        }\n")]
	[InlineData("vyos-remote-syslog", "        host 192.0.2.10 {", "        console {")]
	[InlineData("vyos-ntp-server", "        server 192.0.2.20 {", "        allow-client {")]
	[InlineData("vyos-login-banner", "            pre-login \"Authorized use only. Activity is recorded.\"\n", "")]
	[InlineData("vyos-login-banner", "\"Authorized use only. Activity is recorded.\"", "\"\"")]
	[InlineData("vyos-no-plaintext-password", "plaintext-password \"\"", "plaintext-password InventedPassword")]
	[InlineData("vyos-no-plaintext-password", "plaintext-password \"\"", "plaintext-password \"invented words\"")]
	[InlineData("vyos-no-plaintext-password", "                    encrypted-password 0x00000000000000000000000000000000\n", "                    plaintext-password InventedPassword\n")]
	[InlineData("vyos-login-timeout", "        timeout 600\n", "")]
	[InlineData("vyos-login-timeout", "        timeout 600\n", "        timeout 0\n")]
	[InlineData("vyos-default-user-removed", "    login {\n", "    login {\n        user vyos {\n            authentication {\n                encrypted-password $6$invented$InventedHashValueTwo\n            }\n        }\n")]
	[InlineData("vyos-source-route-off", "ip-src-route disable", "ip-src-route enable")]
	[InlineData("vyos-receive-redirects-off", "receive-redirects disable", "receive-redirects enable")]
	[InlineData("vyos-send-redirects-off", "send-redirects disable", "send-redirects enable")]
	[InlineData("vyos-send-redirects-off", "        send-redirects disable\n", "")]
	[InlineData("vyos-source-validation", "source-validation strict", "source-validation disable")]
	[InlineData("vyos-syn-cookies", "    global-options {\n", "    global-options {\n        syn-cookies disable\n")]
	[InlineData("vyos-broadcast-ping-off", "    global-options {\n", "    global-options {\n        broadcast-ping enable\n")]
	public void Evaluate_OneWeakness_IsFound(string ruleId, string line, string replacement) => AssertFound(ruleId, line, replacement);

	[Theory]
	[InlineData("        host 192.0.2.10 {", "        remote 192.0.2.10 {")]
	[InlineData("source-validation strict", "source-validation loose")]
	[InlineData("listen-address 192.0.2.9", "listen-address ::1")]
	[InlineData("                encrypted-password $6$invented$InventedHashValueOne\n                plaintext-password \"\"\n", "")]
	[InlineData("pre-login \"Authorized use only. Activity is recorded.\"", "pre-login Authorized")]
	public void Evaluate_AnotherWayToWriteIt_Passes(string line, string replacement) => AssertPasses(line, replacement);
}
