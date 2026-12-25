// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

public sealed partial class ConfigRedactorTests
{
	#region VyOS brace format

	/// <summary>
	/// Verifies the leak found on a real VyOS 2026.03: in the brace-format <c>show configuration</c> the device masks <c>password</c>, <c>key</c> and <c>encrypted-password</c> itself but prints
	/// the <c>community</c> of a <c>trap-target</c> in clear, on a line with no <c>snmp</c> and no brace, which no rule written for the set format or the block form matched.
	/// </summary>
	[Fact]
	public void Redact_VyosTrapTargetCommunity_IsMaskedWhereTheDevicePrintsItInClear()
	{
		// Arrange
		string text = string.Join('\n', VyosCaptures.ShowConfigurationLines);

		// Act
		string redacted = ConfigRedactor.Redact(text);

		// Assert
		Assert.DoesNotContain("SECRETTRAP", redacted, StringComparison.Ordinal);
		Assert.Contains("        trap-target 192.0.2.5 {\n            community <redacted>\n        }", redacted, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the masks VyOS printed itself (sixteen asterisks) are left exactly as the device printed them: no rule rewrites them to <c>&lt;redacted&gt;</c> or masks them twice.
	/// </summary>
	[Theory]
	[InlineData("            password ****************")]
	[InlineData("                    key ****************")]
	[InlineData("                encrypted-password ****************")]
	[InlineData("            key ****************")]
	public void Redact_ValueAlreadyMaskedByTheDevice_IsLeftAsTheDevicePrintedIt(string line)
	{
		// Act
		string redacted = ConfigRedactor.Redact(line);

		// Assert
		Assert.Same(line, redacted);
	}

	/// <summary>
	/// Verifies the limit of that exemption: only a run of eight or more asterisks is taken for a device mask, so a short password made of asterisks is still masked.
	/// </summary>
	[Theory]
	[InlineData("password ***", "password <redacted>")]
	[InlineData("            key *******", "            key <redacted>")]
	public void Redact_ShortRunOfAsterisks_IsStillMasked(string line, string expected)
	{
		// Act & Assert
		Assert.Equal(expected, ConfigRedactor.Redact(line));
	}

	/// <summary>
	/// Verifies that a bare <c>community</c> line is masked only directly inside a <c>trap-target</c> block (where it is the trap community) and not where it is a BGP community
	/// (<c>set community</c> of a route map), after the block has closed, or in a sibling of the trap target.
	/// </summary>
	[Fact]
	public void Redact_BareCommunityLine_IsMaskedOnlyDirectlyInsideATrapTarget()
	{
		// Arrange
		string[] lines =
		[
			"service {",
			"    snmp {",
			"        trap-target 192.0.2.5 {",
			"            community TrapSecret1",
			"            port 162",
			"        }",
			"        community PublicName {",
			"            authorization ro",
			"        }",
			"        trap-target 192.0.2.6 {",
			"            port 162",
			"        }",
			"        community StrayLeaf",
			"    }",
			"}",
			"policy {",
			"    route-map RM {",
			"        rule 10 {",
			"            set {",
			"                community \"add 65000:100\"",
			"            }",
			"        }",
			"    }",
			"}",
		];

		// Act
		string[] after = ConfigRedactor.Redact(string.Join('\n', lines)).Split('\n');

		// Assert
		Assert.Equal("            community <redacted>", after[3]);
		Assert.Equal("            port 162", after[4]);

		// The block form names the community in its header; that is the secret there (already covered by the Junos block rule).
		Assert.Equal("        community <redacted> {", after[6]);
		Assert.Equal("        community StrayLeaf", after[12]);
		Assert.Equal("                community \"add 65000:100\"", after[19]);
	}

	/// <summary>
	/// Verifies the set-format leak found in <c>show configuration commands</c> of a real VyOS 2026.03, which masks nothing: the REST API key follows <c>keys id &lt;id&gt; key</c>, a bare
	/// <c>key</c> that no keyword rule knew (the brace format masks it). The driver does not retrieve this format.
	/// </summary>
	[Fact]
	public void Redact_VyosSetFormatApiKey_IsMasked()
	{
		// Act & Assert
		Assert.Equal("set service https api keys id admin key <redacted>", ConfigRedactor.Redact("set service https api keys id admin key 'VyosApiKeyValue'"));
	}

	/// <summary>
	/// Verifies that a trap target whose community is quoted (a name with a space) is masked whole, and that tab-indented output is handled like space-indented output.
	/// </summary>
	[Theory]
	[InlineData("trap-target 192.0.2.5 {\n    community \"my secret\"\n}", "trap-target 192.0.2.5 {\n    community <redacted>\n}")]
	[InlineData("trap-target 192.0.2.5 {\n\tcommunity TabSecret\n}", "trap-target 192.0.2.5 {\n\tcommunity <redacted>\n}")]
	public void Redact_TrapTargetCommunityVariants_AreMasked(string text, string expected)
	{
		// Act & Assert
		Assert.Equal(expected, ConfigRedactor.Redact(text));
	}

	#endregion

	#region Non-secret lines

	/// <summary>
	/// Verifies that look-alike lines without a secret pass through unchanged (service password-encryption, key chain, key identifiers, community lists, ...).
	/// </summary>
	[Fact]
	public void Redact_NonSecretLookAlikes_LeavesEveryLineUnchanged()
	{
		// Arrange
		string text = string.Join('\n', ConfigRedactorCorpus.NonSecretLines);

		// Act
		string redacted = ConfigRedactor.Redact(text);

		// Assert
		Assert.Equal(text, redacted);
		Assert.Same(text, redacted);
	}

	/// <summary>
	/// Verifies that <c>password minimum length</c> is masked wherever it stands. On an IOS terminal line the words after <c>password</c> are the password itself, and
	/// nothing in the text says for certain that a line is the EOS setting for the shortest password.
	/// </summary>
	[Theory]
	[InlineData("line vty 0 4\r\n password minimum length 12", "line vty 0 4\r\n password <redacted> length 12")]
	[InlineData("management security\r\n   password minimum length 1", "management security\r\n   password <redacted> length 1")]
	[InlineData("password minimum length 12", "password <redacted> length 12")]
	public void Redact_PasswordThatReadsAsAMinimumLength_IsMasked(string input, string expected) => Assert.Equal(expected, ConfigRedactor.Redact(input));

	/// <summary>
	/// Verifies that an over-long line that a pattern of the host takes a value from is masked whole when that value is two quotes: the rest of the line is not
	/// scanned, and could hold what the pattern was written to hide.
	/// </summary>
	[Theory]
	[InlineData("\"\"")]
	[InlineData("''")]
	public void Redact_OverLongLineWhereAHostPatternTakesAnEmptyValue_IsMaskedWhole(string value)
	{
		// Arrange
		string input = "api-blob " + value + " " + new string('x', 9000) + " InventedTail99";

		// Act
		string redacted = ConfigRedactor.Redact(input, [@"api-blob (?<secret>\S+)"]);

		// Assert
		Assert.Equal(ConfigRedactor.MASK, redacted);
	}

	/// <summary>
	/// Verifies that lines on which masking one token exposes another (the masked token was the anchor of a second match) are
	/// redacted until stable, so that redacting the result again changes nothing.
	/// </summary>
	[Theory]
	[InlineData("snmp-community-string community auth community aes []")]
	[InlineData("  des56 snmp-community-string community sha community :// authentication-key authentication-key inbound esp")]
	[InlineData("clear aes tacacs-server authentication-key key KEY----- version key priv")]
	[InlineData("snmp-community-string community v0 community v1 community v2")]
	public void Redact_LineWhoseSecondPassFindsMoreSecrets_IsStable(string input)
	{
		// Arrange & Act
		string once = ConfigRedactor.Redact(input);
		string twice = ConfigRedactor.Redact(once);

		// Assert
		Assert.NotEqual(input, once);
		Assert.Equal(once, twice);
	}

	/// <summary>
	/// Verifies that key identifiers inside a key chain are kept but an indented key outside one is masked, even when numeric.
	/// </summary>
	[Fact]
	public void Redact_IndentedKey_IsMaskedOutsideAKeyChainOnly()
	{
		// Arrange
		const string TEXT = "key chain KC1\n key 1\n  key-string 7 108160A000D4\nradius server RS1\n key 12345\ntacacs server T1\n key SecretWord";

		// Act
		string redacted = ConfigRedactor.Redact(TEXT);

		// Assert
		Assert.Equal("key chain KC1\n key 1\n  key-string 7 <redacted>\nradius server RS1\n key <redacted>\ntacacs server T1\n key <redacted>", redacted);
	}

	/// <summary>
	/// Verifies that the FortiOS SNMP community name is masked only inside <c>config system snmp community</c>.
	/// </summary>
	[Fact]
	public void Redact_FortiOsSnmpCommunityName_IsMaskedOnlyInsideTheCommunityBlock()
	{
		// Arrange
		const string TEXT = "config system snmp community\n    edit 1\n        set name \"comm1\"\n    next\nend\nconfig system interface\n    edit \"port1\"\n        set name \"port1\"\n    next\nend";

		// Act
		string redacted = ConfigRedactor.Redact(TEXT);

		// Assert
		Assert.Contains("set name <redacted>", redacted, StringComparison.Ordinal);
		Assert.Contains("set name \"port1\"", redacted, StringComparison.Ordinal);
		Assert.DoesNotContain("comm1", redacted, StringComparison.Ordinal);
	}

	#endregion

	#region Output shape

	/// <summary>
	/// Verifies that the command prefix is kept and only the secret is replaced, for the forms named in the requirements.
	/// </summary>
	[Theory]
	[InlineData("enable secret 9 $9$abc$hash", "enable secret 9 <redacted>")]
	[InlineData("enable password 7 0861A0D55422", "enable password 7 <redacted>")]
	[InlineData("username admin privilege 15 secret 5 $1$x$y", "username admin privilege 15 secret 5 <redacted>")]
	[InlineData("username ops password 7 0614F4236050 role x", "username ops password 7 <redacted> role x")]
	[InlineData("username lab password 0 lab pass with spaces", "username lab password 0 <redacted>")]
	[InlineData("snmp-server community public RO", "snmp-server community <redacted> RO")]
	[InlineData("snmp-server host 10.9.9.9 version 2c comm99", "snmp-server host 10.9.9.9 version 2c <redacted>")]
	[InlineData("tacacs-server host 10.5.5.5 key 7 08A1F0D4E402", "tacacs-server host 10.5.5.5 key 7 <redacted>")]
	[InlineData("radius-server key 0 PlainRadiusKey", "radius-server key 0 <redacted>")]
	[InlineData(" neighbor 10.0.0.2 password 7 12401140C0A1", " neighbor 10.0.0.2 password 7 <redacted>")]
	[InlineData("crypto isakmp key MyKey address 10.1.1.2", "crypto isakmp key <redacted> address 10.1.1.2")]
	[InlineData("                encrypted-password \"$1$abcd$hash\"; ## SECRET-DATA", "                encrypted-password <redacted>; ## SECRET-DATA")]
	[InlineData("    community publicJunos {", "    community <redacted> {")]
	[InlineData("        set password ENC AAAABBBB==", "        set password ENC <redacted>")]
	[InlineData("        <phash>$1$abc$hash</phash>", "        <phash><redacted></phash>")]
	[InlineData("set service snmp community snmpPublic authorization 'ro'", "set service snmp community <redacted> authorization 'ro'")]
	[InlineData("set interfaces wireguard wg0 private-key 'abc='", "set interfaces wireguard wg0 private-key <redacted>")]
	[InlineData(" local-user ops password cipher %^%#abc%^%#", " local-user ops password cipher <redacted>")]
	[InlineData("# see http://user:UrlPassw0rd@domain.tld/", "# see http://user:<redacted>@domain.tld/")]
	public void Redact_SecretLine_KeepsThePrefixAndMasksTheValue(string input, string expected)
	{
		// Arrange & Act
		string redacted = ConfigRedactor.Redact(input);

		// Assert
		Assert.Equal(expected, redacted);
	}

	/// <summary>
	/// Verifies the in-scope forms in which the type token stays and only the key is masked, and that redacting the result again changes nothing.
	/// </summary>
	[Theory]
	// IOS/IOS-XE IKEv2 keyring: pre-shared-key local|remote [type] key.
	[InlineData("  pre-shared-key local KeyringLocal1", "  pre-shared-key local <redacted>")]
	[InlineData("  pre-shared-key remote KeyringRemote1", "  pre-shared-key remote <redacted>")]
	[InlineData("  pre-shared-key remote 6 !KeyringRemoteHash6==", "  pre-shared-key remote 6 <redacted>")]
	[InlineData("  pre-shared-key local 0 first second", "  pre-shared-key local 0 <redacted>")]
	[InlineData("  pre-shared-key remote hex 1234ABCD", "  pre-shared-key remote hex <redacted>")]
	[InlineData("  pre-shared-key 0 ClearPsk1", "  pre-shared-key 0 <redacted>")]
	// IKEv2 profile: authentication local|remote pre-share key [type] key.
	[InlineData(" authentication local pre-share key ProfileLocal1", " authentication local pre-share key <redacted>")]
	[InlineData(" authentication remote pre-share key 6 !ProfileHash6==", " authentication remote pre-share key 6 <redacted>")]
	[InlineData(" authentication remote pre-share key 0 ProfileClear1", " authentication remote pre-share key 0 <redacted>")]
	// PAN-OS set format.
	[InlineData("set network ike gateway gw1 authentication pre-shared-key key SetFormPsk1", "set network ike gateway gw1 authentication pre-shared-key key <redacted>")]
	// NX-OS/IOS snmp-server user: the privacy algorithm is optional.
	[InlineData("snmp-server user u g auth md5 0x1122 priv 0x3344 localizedkey", "snmp-server user u g auth md5 <redacted> priv <redacted> localizedkey")]
	[InlineData("snmp-server user u g v3 auth sha AuthPw1 priv PrivPw1", "snmp-server user u g v3 auth sha <redacted> priv <redacted>")]
	[InlineData("snmp-server user u g v3 auth sha AuthPw1 priv des56 PrivPw1", "snmp-server user u g v3 auth sha <redacted> priv des56 <redacted>")]
	[InlineData("snmp-server user u g v3 auth md5 encrypted AuthHash1 priv aes 128 clear PrivPw1", "snmp-server user u g v3 auth md5 encrypted <redacted> priv aes 128 clear <redacted>")]
	// IOS XR digest keys: the encrypted|clear marker is a type, not the value.
	[InlineData("ntp authentication-key 1 md5 encrypted 11A011D00140", "ntp authentication-key 1 md5 encrypted <redacted>")]
	[InlineData(" authentication-key 2 md5 clear XrNtpKey1", " authentication-key 2 md5 clear <redacted>")]
	[InlineData("  message-digest-key 1 md5 encrypted 11A011D00140", "  message-digest-key 1 md5 encrypted <redacted>")]
	[InlineData("  message-digest-key 1 md5 clear OspfKey1", "  message-digest-key 1 md5 clear <redacted>")]
	[InlineData("ntp authentication-key 1 md5 11A011D00140 7", "ntp authentication-key 1 md5 <redacted> 7")]
	[InlineData("ip ospf message-digest-key 1 md5 7 11A011D00140", "ip ospf message-digest-key 1 md5 7 <redacted>")]
	// IOS XR IS-IS: the authentication type is not the value.
	[InlineData("  hello-password hmac-md5 encrypted 11A011D00140", "  hello-password hmac-md5 encrypted <redacted>")]
	[InlineData(" lsp-password hmac-md5 clear IsisKey1 level 2", " lsp-password hmac-md5 clear <redacted> level 2")]
	[InlineData("  hello-password text encrypted 11A011D00140", "  hello-password text encrypted <redacted>")]
	[InlineData("isis password IsisPw1 level-1", "isis password <redacted> level-1")]
	// DMVPN.
	[InlineData(" ip nhrp authentication NhrpKey1", " ip nhrp authentication <redacted>")]
	[InlineData(" ipv6 nhrp authentication NhrpKey1", " ipv6 nhrp authentication <redacted>")]
	// Manual IPsec keys and OSPFv3 IPsec.
	[InlineData(" set session-key inbound ah 256 3F1A2B3C", " set session-key inbound ah 256 <redacted>")]
	[InlineData(" set session-key outbound esp 257 cipher AAAA1111 authenticator BBBB2222", " set session-key outbound esp 257 cipher <redacted> authenticator <redacted>")]
	[InlineData(" set session-key inbound esp 257 authenticator BBBB2222", " set session-key inbound esp 257 authenticator <redacted>")]
	[InlineData(" ipv6 ospf authentication ipsec spi 500 md5 A1B2C3D4", " ipv6 ospf authentication ipsec spi 500 md5 <redacted>")]
	[InlineData(" ospfv3 authentication ipsec spi 256 sha1 7 053422C1F080", " ospfv3 authentication ipsec spi 256 sha1 7 <redacted>")]
	[InlineData(" ipv6 ospf encryption ipsec spi 501 esp aes-cbc 128 90F8E7D6 sha1 0F1E2D3C", " ipv6 ospf encryption ipsec spi 501 esp aes-cbc 128 <redacted> sha1 <redacted>")]
	[InlineData(" ipv6 ospf encryption ipsec spi 501 esp null md5 0F1E2D3C", " ipv6 ospf encryption ipsec spi 501 esp null md5 <redacted>")]
	// PAN-OS brace format and VyOS SNMPv3.
	[InlineData("          snmp-community-string cliSnmp77;", "          snmp-community-string <redacted>;")]
	[InlineData("set service snmp v3 user u auth plaintext-key 'AuthKey1'", "set service snmp v3 user u auth plaintext-key <redacted>")]
	[InlineData("set service snmp v3 user u privacy encrypted-key 0xDEADBEEF", "set service snmp v3 user u privacy encrypted-key <redacted>")]
	// Junos trap group: its name is the community string of the traps.
	[InlineData("    trap-group trapComm1 {", "    trap-group <redacted> {")]
	[InlineData("    trap-group \"trap comm\" {", "    trap-group <redacted> {")]
	[InlineData("set snmp trap-group trapComm1 targets 10.4.4.4", "set snmp trap-group <redacted> targets 10.4.4.4")]
	[InlineData("    community \"my comm\" {", "    community <redacted> {")]
	public void Redact_InScopeFormThatUsedToLeak_MasksOnlyTheKeyAndIsIdempotent(string input, string expected)
	{
		// Arrange & Act
		string redacted = ConfigRedactor.Redact(input);
		string again = ConfigRedactor.Redact(redacted);

		// Assert
		Assert.Equal(expected, redacted);
		Assert.Equal(redacted, again);
	}

	/// <summary>
	/// Verifies that the close look-alikes of the forms above (the same keywords with no key, or naming a key chain, a key
	/// identifier or an authentication method) are not masked, so the rules do not over-redact.
	/// </summary>
	[Theory]
	[InlineData(" authentication local pre-share")]
	[InlineData(" authentication remote rsa-sig")]
	[InlineData("pre-shared-key")]
	[InlineData("pre-shared-key local")]
	[InlineData("pre-shared-key key")]
	[InlineData("snmp-server user u g v3")]
	[InlineData("snmp-server user u g v3 priv")]
	[InlineData("ntp authentication-key")]
	[InlineData("ntp trusted-key 1")]
	[InlineData("ntp server 10.1.1.1 key 1")]
	[InlineData("message-digest-key 1 md5")]
	[InlineData("ip nhrp authentication")]
	[InlineData("no ip nhrp authentication")]
	[InlineData("ip nhrp network-id 100")]
	[InlineData("ip nhrp holdtime 300")]
	[InlineData("ipv6 ospf authentication null")]
	[InlineData("ipv6 ospf encryption null")]
	[InlineData("crypto map CM1 10 ipsec-manual")]
	[InlineData("set session-key outbound")]
	[InlineData("set snmp trap-group")]
	[InlineData("    trap-group")]
	[InlineData("        targets {")]
	[InlineData("snmp-community-string")]
	[InlineData("tunnel key 1234")]
	[InlineData("isis authentication key-chain KC")]
	[InlineData("  hello-password keychain KC")]
	[InlineData("standby 1 authentication md5 key-chain KC")]
	public void Redact_LookAlikeOfAnInScopeForm_LeavesTheLineUnchanged(string input)
	{
		// Arrange & Act
		string redacted = ConfigRedactor.Redact(input);

		// Assert
		Assert.Same(input, redacted);
	}

	/// <summary>
	/// Verifies argument handling and that unchanged input is returned as the same instance.
	/// </summary>
	[Fact]
	public void Redact_WithNullEmptyOrCleanText_BehavesPredictably()
	{
		// Arrange
		const string CLEAN = "hostname r1\ninterface Gi0/1\n shutdown";

		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => ConfigRedactor.Redact(null!));
		Assert.Equal(string.Empty, ConfigRedactor.Redact(string.Empty));
		Assert.Same(CLEAN, ConfigRedactor.Redact(CLEAN));
	}

	#endregion
}
