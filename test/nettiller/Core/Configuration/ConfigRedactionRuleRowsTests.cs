// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests that give every built-in redaction rule a row of its own: a line with a secret that comes out with only the secret replaced by the mask, and a look-alike line, with the same keywords and no secret, that
/// comes out untouched.
/// </summary>
/// <remarks>
/// The lines are synthetic. A rule that needs the lines around it (the FortiOS community name, an indented key, the trap target of VyOS) has a block of lines in its row. The expression of every other rule is also run
/// on the line of its row to show that it captures the secret itself, so a row cannot be satisfied by another rule alone.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigRedactionRuleRowsTests
{
	private static readonly (string RuleId, string Text, string Expected, string Kept, string? RuleLine)[] _rows =
	[
		("junos.secret-data-marker", "                ssh-rsa \"ssh-rsa AAAAB3NzaC1yc2EAAAADAQABAAABAQC7fakekeymaterial== backupsvc@host\"; ## SECRET-DATA", "                ssh-rsa <redacted>; ## SECRET-DATA", "## SECRET-DATA", "                ssh-rsa \"ssh-rsa AAAAB3NzaC1yc2EAAAADAQABAAABAQC7fakekeymaterial== backupsvc@host\"; ## SECRET-DATA"),
		("url.credentials", "# see http://user:UrlPassw0rd@domain.tld/", "# see http://user:<redacted>@domain.tld/", "# see http://user@domain.tld/", "# see http://user:UrlPassw0rd@domain.tld/"),
		("vrp.cipher-marker", " local-user ops password cipher %^%#abc%^%#", " local-user ops password cipher <redacted>", " local-user ops service-type ssh", " local-user ops password cipher %^%#abc%^%#"),
		("fortios.enc", "        set password ENC AAAABBBB==", "        set password ENC <redacted>", "        set status enable", "        set password ENC AAAABBBB=="),
		("fortios.field", "        set password ClearFortiPw", "        set password <redacted>", "        set vdom \"root\"", "        set password ClearFortiPw"),
		("panos.xml-element", "        <phash>$1$abc$hash</phash>", "        <phash><redacted></phash>", "        <name>phash</name>", "        <phash>$1$abc$hash</phash>"),
		("snmp.community", "snmp-server community public RO", "snmp-server community <redacted> RO", "snmp-server location lab", "snmp-server community public RO"),
		("junos.snmp-community-block", "    community publicJunos {", "    community <redacted> {", "    authorization read-only;", "    community publicJunos {"),
		("junos.snmp-trap-group", "    trap-group trapComm1 {", "    trap-group <redacted> {", "    trap-group", "    trap-group trapComm1 {"),
		("snmp.host", "snmp-server host 10.9.9.9 version 2c comm99", "snmp-server host 10.9.9.9 version 2c <redacted>", "snmp-server host 10.9.9.9", "snmp-server host 10.9.9.9 version 2c comm99"),
		("snmp.community-map", "snmp-server mib community-map commMap1 context ctx1", "snmp-server mib community-map <redacted> context ctx1", "snmp-server mib community-map", "snmp-server mib community-map commMap1 context ctx1"),
		("snmp.user-auth", "snmp-server user u g v3 auth sha AuthPw1", "snmp-server user u g v3 auth sha <redacted>", "snmp-server user u g v3", "snmp-server user u g v3 auth sha AuthPw1"),
		("snmp.user-priv", "snmp-server user u g v3 priv des56 PrivPw1", "snmp-server user u g v3 priv des56 <redacted>", "snmp-server user u g v3 priv", "snmp-server user u g v3 priv des56 PrivPw1"),
		("vrp.mode-cipher", "snmp-agent usm-user v3 ops authentication-mode md5 cipher AuthCipher1", "snmp-agent usm-user v3 ops authentication-mode md5 cipher <redacted>", "snmp-agent usm-user v3 ops authentication-mode md5", "snmp-agent usm-user v3 ops authentication-mode md5 cipher AuthCipher1"),
		("aaa.server-key", "tacacs-server host 10.5.5.5 key 7 08A1F0D4E402", "tacacs-server host 10.5.5.5 key 7 <redacted>", "tacacs-server host 10.5.5.5", "tacacs-server host 10.5.5.5 key 7 08A1F0D4E402"),
		("vyos.api-key", "set service https api keys id admin key 'VyosApiKeyValue'", "set service https api keys id admin key <redacted>", "set service https api keys id admin", "set service https api keys id admin key 'VyosApiKeyValue'"),
		("crypto.isakmp-key", "crypto isakmp key MyKey address 10.1.1.2", "crypto isakmp key <redacted> address 10.1.1.2", "crypto ipsec security-association lifetime seconds 3600", "crypto isakmp key MyKey address 10.1.1.2"),
		("crypto.ikev2-psk", "  pre-shared-key local KeyringLocal1", "  pre-shared-key local <redacted>", "  pre-shared-key local", "  pre-shared-key local KeyringLocal1"),
		("panos.ike-psk", "set network ike gateway gw1 authentication pre-shared-key key SetFormPsk1", "set network ike gateway gw1 authentication pre-shared-key key <redacted>", "set network ike gateway gw1 authentication pre-shared-key", "set network ike gateway gw1 authentication pre-shared-key key SetFormPsk1"),
		("crypto.session-key", " set session-key inbound ah 256 3F1A2B3C", " set session-key inbound ah 256 <redacted>", " set session-key outbound", " set session-key inbound ah 256 3F1A2B3C"),
		("crypto.ipsec-spi-key", " ipv6 ospf authentication ipsec spi 500 md5 A1B2C3D4", " ipv6 ospf authentication ipsec spi 500 md5 <redacted>", " ipv6 ospf authentication null", " ipv6 ospf authentication ipsec spi 500 md5 A1B2C3D4"),
		("routing.digest-key", "ip ospf message-digest-key 1 md5 7 11A011D00140", "ip ospf message-digest-key 1 md5 7 <redacted>", "message-digest-key 1 md5", "ip ospf message-digest-key 1 md5 7 11A011D00140"),
		("nhrp.authentication", " ip nhrp authentication NhrpKey1", " ip nhrp authentication <redacted>", " ip nhrp network-id 100", " ip nhrp authentication NhrpKey1"),
		("hsrp.authentication", " standby 1 authentication text HsrpText1", " standby 1 authentication text <redacted>", " standby 1 authentication md5 key-chain KC", " standby 1 authentication text HsrpText1"),
		("vrrp.authentication-text", " vrrp 1 authentication text VrrpTextKey", " vrrp 1 authentication text <redacted>", " vrrp 1 ip 10.0.0.1", " vrrp 1 authentication text VrrpTextKey"),
		("failover.key", "failover key FailoverKey1", "failover key <redacted>", "failover lan unit primary", "failover key FailoverKey1"),
		("crypto.import-export-passphrase", "crypto key import rsa KEY1 pem terminal MyPassphrase01", "crypto key import rsa KEY1 pem terminal <redacted>", "crypto key generate rsa", "crypto key import rsa KEY1 pem terminal MyPassphrase01"),
		("clear-text.rest-of-line", "username lab password 0 lab pass with spaces", "username lab password 0 <redacted>", "interface Loopback0", "username lab password 0 lab pass with spaces"),
		("key.typed", "key 7 0760D4F582C0", "key 7 <redacted>", "key chain KC", "key 7 0760D4F582C0"),
		("keyword.value", "set service snmp v3 user u auth plaintext-key 'AuthKey1'", "set service snmp v3 user u auth plaintext-key <redacted>", "ntp trusted-key 1", "set service snmp v3 user u auth plaintext-key 'AuthKey1'"),
		("keyword.password", "username ops password 7 0614F4236050 role x", "username ops password 7 <redacted> role x", "service password-encryption", "username ops password 7 0614F4236050 role x"),
		("keyword.secret", "enable secret 9 $9$abc$hash", "enable secret 9 <redacted>", "secret", "enable secret 9 $9$abc$hash"),
		("assignment.form", "api_key: ApiKeyVal77", "api_key: <redacted>", "api_version: 2", "api_key: ApiKeyVal77"),
		("hash.literal", "x $6$salt$HashValue123 y", "x <redacted> y", "price $5$ each", "x $6$salt$HashValue123 y"),
		("fortios.snmp-community-name", "config system snmp community\n    edit 1\n        set name \"comm1\"\n    next\nend", "config system snmp community\n    edit 1\n        set name <redacted>\n    next\nend", "config system interface\n    edit \"port1\"\n        set name \"port1\"\n    next\nend", null),
		("key.indented", "radius server rtr-one\n key 12345", "radius server rtr-one\n key <redacted>", "key chain KC1\n key 1", null),
		("vyos.trap-target-community", "trap-target 192.0.2.5 {\n    community TrapSecret1\n}", "trap-target 192.0.2.5 {\n    community <redacted>\n}", "        community StrayLeaf", null),
		("vrp.mode-plain", " ospf authentication-mode md5 1 plain RowPlain1", " ospf authentication-mode md5 1 plain <redacted>", " ospf authentication-mode keychain KC1", " ospf authentication-mode md5 1 plain RowPlain1"),
		("vrp.trap-securityname", "snmp-agent target-host trap params securityname rowComm1 v2c", "snmp-agent target-host trap params securityname <redacted> v2c", "snmp-agent target-host trap params securityname admin v3 privacy", "snmp-agent target-host trap params securityname rowComm1 v2c"),
		("vrp.ipsec-sa-key", " sa string-key outbound esp cipher RowSaKey1", " sa string-key outbound esp cipher <redacted>", " sa spi inbound esp 4096", " sa string-key outbound esp cipher RowSaKey1"),
		("eigrp.authentication", "  authentication mode hmac-sha-256 7 RowEigrp1", "  authentication mode hmac-sha-256 7 <redacted>", " ip authentication mode eigrp 1 md5", "  authentication mode hmac-sha-256 7 RowEigrp1"),
		("cts.sap-pmk", " sap pmk RowPmk1 mode-list gcm-encrypt", " sap pmk <redacted> mode-list gcm-encrypt", " sap mode-list gcm-encrypt", " sap pmk RowPmk1 mode-list gcm-encrypt"),
		("routing.pim-hello", " ip pim hello-authentication ah-md5 3 RowPim1", " ip pim hello-authentication ah-md5 3 <redacted>", " ip pim hello-interval 1000", " ip pim hello-authentication ah-md5 3 RowPim1"),
		("crypto.macsec-cak", "   key 0a1b2c3d 7 RowCak1", "   key 0a1b2c3d 7 <redacted>", "key chain KC1", "   key 0a1b2c3d 7 RowCak1"),
		("routing.peer-password", "mpls ldp password option 1 for ACL1 7 RowLdp1", "mpls ldp password <redacted> 1 for ACL1 7 <redacted>", "ip msdp peer 192.0.2.1", "mpls ldp password option 1 for ACL1 7 RowLdp1"),
		("hsrp.group-authentication", "hsrp 10\n    authentication RowHsrp1", "hsrp 10\n    authentication <redacted>", "interface Vlan10\n    authentication open", null),
		("junos.snmp-bare-name", "snmp {\n    community rowComm2;\n}", "snmp {\n    community <redacted>;\n}", "policy-options {\n    community customer;\n}", null),
	];

	/// <summary>Gets one row per rule: its identifier, the text with a secret, the text after redaction, the look-alike without a secret, and the line the expression of the rule is run on, or <see langword="null"/>.</summary>
	/// <returns>The rows.</returns>
	public static TheoryData<string, string, string, string, string?> RuleRows()
	{
		TheoryData<string, string, string, string, string?> rows = [];
		foreach ((string ruleId, string text, string expected, string kept, string? ruleLine) in _rows)
		{
			rows.Add(ruleId, text, expected, kept, ruleLine);
		}

		return rows;
	}

	private static RedactionRule[] AllRules() =>
		[.. BuiltInRedactionRules.All, BuiltInRedactionRules.FortiOsSnmpCommunityName, BuiltInRedactionRules.IndentedKey, BuiltInRedactionRules.VyosTrapTargetCommunity, BuiltInRedactionRules.HsrpGroupAuthentication, BuiltInRedactionRules.JunosSnmpBareName];

	/// <summary>
	/// Verifies that the table has a row for every built-in rule and for no other identifier, so a rule cannot be added or renamed without a row of its own.
	/// </summary>
	[Fact]
	public void RuleRows_CoverEveryBuiltInRuleExactlyOnce()
	{
		// Arrange
		string[] rowIds = [.. _rows.Select(static row => row.RuleId)];
		string[] ruleIds = [.. AllRules().Select(static rule => rule.Id)];

		// Act
		string[] missing = [.. ruleIds.Except(rowIds, StringComparer.Ordinal)];
		string[] unknown = [.. rowIds.Except(ruleIds, StringComparer.Ordinal)];

		// Assert
		Assert.Empty(missing);
		Assert.Empty(unknown);
		Assert.Equal(rowIds.Length, rowIds.Distinct(StringComparer.Ordinal).Count());
	}

	/// <summary>
	/// Verifies, for each rule, that the text of its row comes out as the row says, with the secret replaced by the mask and the rest of the text as it was, and that redacting the result again changes nothing.
	/// </summary>
	/// <param name="ruleId">The identifier of the rule.</param>
	/// <param name="text">The text with a secret.</param>
	/// <param name="expected">The text after redaction.</param>
	/// <param name="kept">The look-alike text.</param>
	/// <param name="ruleLine">The line the expression of the rule is run on, or <see langword="null"/>.</param>
	[Theory]
	[MemberData(nameof(RuleRows))]
	public void Redact_RuleRow_MasksOnlyTheSecret(string ruleId, string text, string expected, string kept, string? ruleLine)
	{
		// Arrange
		Assert.False(string.IsNullOrEmpty(ruleId));
		Assert.False(string.IsNullOrEmpty(kept));
		_ = ruleLine;

		// Act
		string redacted = ConfigRedactor.Redact(text);
		string again = ConfigRedactor.Redact(redacted);

		// Assert
		Assert.Equal(expected, redacted);
		Assert.Equal(redacted, again);
	}

	/// <summary>
	/// Verifies, for each rule, that the look-alike text of its row, which has the keywords of the rule and no secret, is returned as it is.
	/// </summary>
	/// <param name="ruleId">The identifier of the rule.</param>
	/// <param name="text">The text with a secret.</param>
	/// <param name="expected">The text after redaction.</param>
	/// <param name="kept">The look-alike text.</param>
	/// <param name="ruleLine">The line the expression of the rule is run on, or <see langword="null"/>.</param>
	[Theory]
	[MemberData(nameof(RuleRows))]
	public void Redact_RuleRowLookAlike_IsLeftUnchanged(string ruleId, string text, string expected, string kept, string? ruleLine)
	{
		// Arrange
		Assert.False(string.IsNullOrEmpty(ruleId));
		Assert.False(string.IsNullOrEmpty(text));
		Assert.False(string.IsNullOrEmpty(expected));
		_ = ruleLine;

		// Act
		string redacted = ConfigRedactor.Redact(kept);

		// Assert
		Assert.Equal(kept, redacted);
	}

	/// <summary>
	/// Verifies, for each rule that does not depend on the lines around it, that its own expression captures the secret on the line of its row: the group named <c>secret</c> is present and not empty.
	/// </summary>
	/// <param name="ruleId">The identifier of the rule.</param>
	/// <param name="text">The text with a secret.</param>
	/// <param name="expected">The text after redaction.</param>
	/// <param name="kept">The look-alike text.</param>
	/// <param name="ruleLine">The line the expression of the rule is run on, or <see langword="null"/>.</param>
	[Theory]
	[MemberData(nameof(RuleRows))]
	public void RuleRow_ExpressionOfTheRule_CapturesTheSecretOnItsLine(string ruleId, string text, string expected, string kept, string? ruleLine)
	{
		// Arrange
		Assert.False(string.IsNullOrEmpty(text));
		Assert.False(string.IsNullOrEmpty(expected));
		Assert.False(string.IsNullOrEmpty(kept));
		if (ruleLine is null)
		{
			return;
		}

		RedactionRule rule = AllRules().Single(candidate => candidate.Id == ruleId);

		// Act
		Match match = rule.Regex.Match(ruleLine);

		// Assert
		Assert.True(match.Success);
		Assert.True(match.Groups["secret"].Length > 0);
	}
}
