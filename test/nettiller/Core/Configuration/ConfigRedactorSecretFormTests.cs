// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests of secret forms of the supported platforms: each comes out with the secret replaced by the mask and everything else as it was. Beside them are lines that use the same words and hold no secret, which stay as
/// they are, and forms that the same rules already masked, whose result stays the same.
/// </summary>
/// <remarks>
/// The expectations come from the command syntax of each platform as its command reference writes it. The lines are synthetic, no device printed them, and every secret is invented.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigRedactorSecretFormTests
{
	// IOS XR writes the type of the community before it. EIGRP named mode, VRRP, TrustSec, MACsec, LDP, MSDP, NTP and PIM have their own commands for a secret.
	[Theory]
	[InlineData("snmp-server community encrypted 7 Invented01 SystemOwner", "snmp-server community encrypted 7 <redacted> SystemOwner")]
	[InlineData("snmp-server community encrypted Invented02 RO", "snmp-server community encrypted <redacted> RO")]
	[InlineData("snmp-server community clear Invented03 RO view V1", "snmp-server community clear <redacted> RO view V1")]
	[InlineData("snmp-server host 192.0.2.1 traps version 2c encrypted 7 Invented04 udp-port 162", "snmp-server host 192.0.2.1 traps version 2c encrypted 7 <redacted> udp-port 162")]
	[InlineData("snmp-server host 192.0.2.1 traps version 2c encrypted Invented05", "snmp-server host 192.0.2.1 traps version 2c encrypted <redacted>")]
	[InlineData("snmp-server host 192.0.2.1 informs version 2c clear Invented06", "snmp-server host 192.0.2.1 informs version 2c clear <redacted>")]
	[InlineData("  authentication mode hmac-sha-256 0 Invented07 and more", "  authentication mode hmac-sha-256 0 <redacted>")]
	[InlineData("  authentication mode hmac-sha-256 7 Invented08", "  authentication mode hmac-sha-256 7 <redacted>")]
	[InlineData("  authentication mode hmac-sha-256 Invented09", "  authentication mode hmac-sha-256 <redacted>")]
	[InlineData(" authentication key eigrp 10 Invented10 key-id 1", " authentication key eigrp 10 <redacted> key-id 1")]
	[InlineData(" sap pmk Invented11 mode-list gcm-encrypt", " sap pmk <redacted> mode-list gcm-encrypt")]
	[InlineData(" vrrp 10 authentication Invented12", " vrrp 10 authentication <redacted>")]
	[InlineData(" key 1 key-string 7 Invented69", " key 1 key-string 7 <redacted>")]
	[InlineData("   key 0a1b2c3d 7 Invented13", "   key 0a1b2c3d 7 <redacted>")]
	[InlineData("mpls ldp password option 1 for ACL1 7 Invented14", "mpls ldp password <redacted> 1 for ACL1 7 <redacted>")]
	[InlineData("mpls ldp password fallback 7 Invented15", "mpls ldp password <redacted> 7 <redacted>")]
	[InlineData("ip msdp password peer 192.0.2.1 7 Invented16", "ip msdp password <redacted> 192.0.2.1 7 <redacted>")]
	[InlineData("ntp authentication-key 1 hmac-sha2-256 Invented17 7", "ntp authentication-key 1 <redacted> <redacted> 7")]
	[InlineData(" ip pim hello-authentication ah-md5 3 Invented18", " ip pim hello-authentication ah-md5 3 <redacted>")]
	public void Redact_CiscoAndAristaForm_MasksTheSecretAlone(string line, string expected) => AssertRedacted(line, expected);

	// NX-OS and IOS XR give the plain authentication string of an HSRP group on a line that names no protocol, so only the block tells it from other commands.
	[Theory]
	[InlineData("interface Vlan10\n  hsrp version 2\n  hsrp 10\n    authentication Invented19\n    ip 192.0.2.254", "interface Vlan10\n  hsrp version 2\n  hsrp 10\n    authentication <redacted>\n    ip 192.0.2.254")]
	[InlineData("router hsrp\n interface GigabitEthernet0/0/0/0\n  address-family ipv4\n   hsrp 1\n    authentication encrypted 7 Invented20", "router hsrp\n interface GigabitEthernet0/0/0/0\n  address-family ipv4\n   hsrp 1\n    authentication encrypted 7 <redacted>")]
	public void Redact_AuthenticationOfAnHsrpBlock_MasksTheSecretAlone(string text, string expected) => AssertRedacted(text, expected);

	[Theory]
	[InlineData("snmp {\n    community Invented21;\n}", "snmp {\n    community <redacted>;\n}")]
	[InlineData("snmp {\n    community \"Invented 22\";\n}", "snmp {\n    community <redacted>;\n}")]
	[InlineData("snmp {\n    trap-group Invented23;\n}", "snmp {\n    trap-group <redacted>;\n}")]
	[InlineData("snmp {\n    inactive: community Invented24;\n}", "snmp {\n    inactive: community <redacted>;\n}")]
	[InlineData("    inactive: community Invented25 {", "    inactive: community <redacted> {")]
	[InlineData("    protect: trap-group Invented26 {", "    protect: trap-group <redacted> {")]
	[InlineData("set snmp v3 snmp-community idx community-name Invented27", "set snmp v3 snmp-community <redacted> community-name <redacted>")]
	[InlineData("set system ntp authentication-key 1 type md5 value Invented28", "set system ntp authentication-key 1 <redacted> md5 value <redacted>")]
	public void Redact_JunosForm_MasksTheSecretAlone(string text, string expected) => AssertRedacted(text, expected);

	[Theory]
	[InlineData("set deviceconfig system snmp-setting access-setting version v3 users u authpwd Invented29", "set deviceconfig system snmp-setting access-setting version v3 users u authpwd <redacted>")]
	[InlineData("set deviceconfig system snmp-setting access-setting version v3 users u privpwd Invented30", "set deviceconfig system snmp-setting access-setting version v3 users u privpwd <redacted>")]
	[InlineData("set network virtual-router default protocol ospf auth-profile a md5 1 key Invented31", "set network virtual-router default protocol ospf auth-profile a md5 1 key <redacted>")]
	[InlineData("    <bind-password>Invented32</bind-password>", "    <bind-password><redacted></bind-password>")]
	[InlineData("    <authentication-key>Invented33</authentication-key>", "    <authentication-key><redacted></authentication-key>")]
	[InlineData("    <md5-key>Invented34</md5-key>", "    <md5-key><redacted></md5-key>")]
	public void Redact_PanOsForm_MasksTheSecretAlone(string line, string expected) => AssertRedacted(line, expected);

	// With more than one virtual domain the global settings are nested, so the block does not start in the first column.
	[Fact]
	public void Redact_CommunityNameOfANestedFortiOsBlock_MasksItThereAlone() => AssertRedacted(
		"config global\n    config system snmp community\n        edit 1\n            set name \"Invented35\"\n        next\n    end\n    config system interface\n        edit \"port1\"\n            set name \"port1\"\n        next\n    end\nend",
		"config global\n    config system snmp community\n        edit 1\n            set name <redacted>\n        next\n    end\n    config system interface\n        edit \"port1\"\n            set name \"port1\"\n        next\n    end\nend");

	// VRP releases use different delimiters around cipher text, and write authentication modes with the type of the key or with none.
	[Theory]
	[InlineData("  snmp-agent target cipher %$%$Invented36%$%$", "  snmp-agent target cipher <redacted>")]
	[InlineData("  some-field %#%#Invented37%#%# here", "  some-field <redacted> here")]
	[InlineData("  some-field %@%@Invented38%@%@", "  some-field <redacted>")]
	[InlineData(" ospf authentication-mode md5 1 plain Invented39", " ospf authentication-mode md5 1 plain <redacted>")]
	[InlineData(" isis authentication-mode simple Invented40", " isis authentication-mode simple <redacted>")]
	[InlineData(" isis authentication-mode md5 plain Invented41 level-1", " isis authentication-mode md5 plain <redacted> level-1")]
	[InlineData(" ospf authentication-mode simple plain Invented42", " ospf authentication-mode simple plain <redacted>")]
	[InlineData(" vrrp vrid 1 authentication-mode md5 Invented43", " vrrp vrid 1 authentication-mode md5 <redacted>")]
	[InlineData(" isis authentication-mode hmac-sha256 key-id 1 cipher Invented67", " isis authentication-mode hmac-sha256 key-id 1 cipher <redacted>")]
	[InlineData(" isis authentication-mode hmac-sha256 key-id 1 plain Invented68", " isis authentication-mode hmac-sha256 key-id 1 plain <redacted>")]
	[InlineData(" area-authentication-mode md5 Invented44", " area-authentication-mode md5 <redacted>")]
	[InlineData(" snmp-agent usm-user v3 u g authentication-mode sha Invented45 privacy-mode aes128 Invented46", " snmp-agent usm-user v3 u g authentication-mode sha <redacted> privacy-mode aes128 <redacted>")]
	[InlineData("snmp-agent target-host trap address udp-domain 192.0.2.1 params securityname Invented47 v2c", "snmp-agent target-host trap address udp-domain 192.0.2.1 params securityname <redacted> v2c")]
	[InlineData("snmp-agent target-host trap address udp-domain 192.0.2.1 params securityname cipher Invented48 v2c", "snmp-agent target-host trap address udp-domain 192.0.2.1 params securityname cipher <redacted> v2c")]
	[InlineData("radius-server shared-key cipher Invented49", "radius-server shared-key cipher <redacted>")]
	[InlineData(" hwtacacs-server shared-key Invented50", " hwtacacs-server shared-key <redacted>")]
	[InlineData(" security wpa2 psk pass-phrase Invented51 aes", " security wpa2 psk pass-phrase <redacted> aes")]
	[InlineData(" sa string-key outbound esp cipher Invented52", " sa string-key outbound esp cipher <redacted>")]
	[InlineData(" sa authentication-hex inbound ah cipher Invented53", " sa authentication-hex inbound ah cipher <redacted>")]
	[InlineData(" sa encryption-hex inbound esp Invented54", " sa encryption-hex inbound esp <redacted>")]
	public void Redact_VrpForm_MasksTheSecretAlone(string line, string expected) => AssertRedacted(line, expected);

	[Fact]
	public void Redact_VyosOneTimePasswordKeyOfTheSetFormat_MasksTheKeyAlone() => AssertRedacted(
		"set system login user ops authentication otp key 'Invented55'", "set system login user ops authentication otp key <redacted>");

	// The words of the forms above in commands that hold no secret. A mask here would hide a change from a drift report.
	[Theory]
	[InlineData("interface GigabitEthernet0/1\n authentication open\n authentication port-control auto\n authentication periodic\n authentication host-mode multi-auth")]
	[InlineData("interface Vlan10\n  hsrp 10\n    authentication md5 key-chain KC1\n    priority 110\n  no shutdown\n    authentication open")]
	[InlineData(" authentication mode md5")]
	[InlineData(" ip authentication mode eigrp 1 md5")]
	[InlineData(" authentication key-chain eigrp 10 KC1")]
	[InlineData(" vrrp 10 authentication md5 key-chain KC1")]
	[InlineData(" vrrp 10 priority 110")]
	[InlineData(" sap mode-list gcm-encrypt")]
	[InlineData("key chain KC1\n key 1")]
	[InlineData("set high-availability vrrp group g authentication type plaintext-password")]
	[InlineData(" ip pim hello-interval 1000")]
	[InlineData("ip msdp peer 192.0.2.1 connect-source Loopback0")]
	[InlineData("snmp {\n    location \"lab\";\n    contact ops;\n}\npolicy-options {\n    policy-statement p {\n        from community customer;\n        then {\n            community add customer;\n        }\n    }\n}")]
	[InlineData("        community customer;")]
	[InlineData(" ospf authentication-mode keychain KC1")]
	[InlineData(" authentication-mode aaa")]
	[InlineData(" authentication-mode password")]
	[InlineData(" sa spi inbound esp 4096")]
	[InlineData("snmp-agent target-host trap address udp-domain 192.0.2.1 params securityname admin v3 privacy")]
	[InlineData("config system interface\n    edit \"port1\"\n        set name \"port1\"\n    next\nend")]
	public void Redact_LineWithoutASecret_IsLeftUnchanged(string text) => Assert.Equal(text, ConfigRedactor.Redact(text));

	[Theory]
	[InlineData("snmp-server community Invented56 RO", "snmp-server community <redacted> RO")]
	[InlineData("snmp-server community encrypted RO", "snmp-server community <redacted> RO")]
	[InlineData("snmp-server host 192.0.2.1 version 2c Invented57", "snmp-server host 192.0.2.1 version 2c <redacted>")]
	[InlineData("snmp-server host 192.0.2.1 version 2c encrypted", "snmp-server host 192.0.2.1 version 2c <redacted>")]
	[InlineData(" vrrp 1 authentication text Invented58", " vrrp 1 authentication text <redacted>")]
	[InlineData(" vrrp 1 authentication md5 key-string 7 Invented59", " vrrp 1 authentication md5 key-string 7 <redacted>")]
	[InlineData(" standby 1 authentication Invented60", " standby 1 authentication <redacted>")]
	[InlineData("ip ospf message-digest-key 1 md5 7 Invented61", "ip ospf message-digest-key 1 md5 7 <redacted>")]
	[InlineData("    community Invented62 {", "    community <redacted> {")]
	[InlineData("set high-availability vrrp group g authentication password 'Invented65'", "set high-availability vrrp group g authentication password <redacted>")]
	[InlineData("set protocols ospf interface x authentication md5 1 key \"$9$Invented66\"", "set protocols ospf interface x authentication md5 1 key \"<redacted>\"")]
	[InlineData(" local-user ops password cipher %^%#Invented63%^%#", " local-user ops password cipher <redacted>")]
	[InlineData("snmp-agent usm-user v3 ops authentication-mode md5 cipher Invented64", "snmp-agent usm-user v3 ops authentication-mode md5 cipher <redacted>")]
	public void Redact_FormThatWasMaskedBefore_GivesTheSameText(string line, string expected) => AssertRedacted(line, expected);

	// The secret is gone, nothing else changed, the same holds with the line ends of a device, and a second redaction changes nothing.
	private static void AssertRedacted(string text, string expected)
	{
		ArgumentNullException.ThrowIfNull(text);
		ArgumentNullException.ThrowIfNull(expected);

		string redacted = ConfigRedactor.Redact(text);

		Assert.Equal(expected, redacted);
		Assert.Equal(expected, ConfigRedactor.Redact(redacted));
		Assert.Equal(expected.Replace("\n", "\r\n", StringComparison.Ordinal), ConfigRedactor.Redact(text.Replace("\n", "\r\n", StringComparison.Ordinal)));
	}
}
