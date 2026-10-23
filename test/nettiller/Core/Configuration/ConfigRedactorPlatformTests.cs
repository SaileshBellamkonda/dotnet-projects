// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Tests of the redaction of the platforms of the lab: the two syntaxes of VyOS, the hashes and encrypted blobs of Nokia SR Linux, and the secrets of FRR, through the snapshot the client returns.
/// </summary>
/// <remarks>
/// The VyOS and SR Linux shapes are the ones the devices printed when the retrieval was run against a lab node; every value is made up. The FRR lines are the shapes of its documentation, not a capture.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfigRedactorPlatformTests
{
	// The shapes of the secrets of FRR as its documentation prints them in "show running-config"; the lab configuration of the image holds none, so these lines are not captured from a device.
	private static readonly string[] _frrLines =
	[
		"Building configuration...",
		"",
		"Current configuration:",
		"!",
		"frr version 10.7.1_git",
		"frr defaults traditional",
		"hostname n1",
		"domainname localdomain",
		"service password-encryption",
		"enable password 8 frrEnableCipher01",
		"password 8 frrVtyCipher02",
		"!",
		"key chain KC1",
		" key 1",
		"  key-string FrrKeyString01",
		" exit",
		"exit",
		"!",
		"router bgp 65000",
		" neighbor 192.0.2.2 remote-as 65001",
		" neighbor 192.0.2.2 password FrrBgpPeerPw01",
		" neighbor PEERS password 8 FrrBgpGroupCipher02",
		"exit",
		"!",
		"router ospf",
		" area 0.0.0.0 authentication message-digest",
		"exit",
		"!",
		"interface eth1",
		" ip ospf authentication-key FrrOspfSimple01",
		" ip ospf message-digest-key 1 md5 FrrOspfMd5Key01",
		" isis password clear FrrIsisClear01",
		"exit",
		"!",
		"router isis CORE",
		" net 49.0001.1921.6800.1001.00",
		" area-password md5 FrrIsisAreaPw01",
		" domain-password clear FrrIsisDomainPw01",
		"exit",
		"!",
		"line vty",
		"exit",
		"!",
		"end",
	];

	private static readonly string[] _frrSecrets = ["frrEnableCipher01", "frrVtyCipher02", "FrrKeyString01", "FrrBgpPeerPw01", "FrrBgpGroupCipher02", "FrrOspfSimple01", "FrrOspfMd5Key01", "FrrIsisClear01", "FrrIsisAreaPw01", "FrrIsisDomainPw01"];

	private static string Redacted(string text, string deviceType) =>
		ConfigSnapshotBuilder.Create(text, ConfigSource.Running, deviceType, redact: true, secretLinePatterns: null, retrieval: null, HostNormalizer.Instance).Text;

	#region VyOS

	/// <summary>
	/// Verifies, for the brace syntax of VyOS: the trap community, which the device prints in clear inside a <c>trap-target</c> block, is masked, the values the device masked itself are left as they are, and a
	/// <c>community</c> leaf of a route map (a BGP community, not a secret) is kept, so a change to it still shows in a diff.
	/// </summary>
	[Fact]
	public void VyosBraceAndSet_InTheBraceSyntax_MasksTheTrapCommunityAndKeepsTheRouteMapCommunity()
	{
		// Arrange
		string text = string.Join('\n', "service {", "    snmp {", "        trap-target 192.0.2.5 {", "            community SECRETTRAP", "        }", "    }", "}", "pki {", "    certificate self {", "        private {", "            key ****************", "        }", "    }", "}", "policy {", "    route-map RM {", "        rule 10 {", "            set {", "                community {", "                    add 65000:100", "                }", "            }", "        }", "    }", "}");

		// Act
		string redacted = Redacted(text, "vyos");

		// Assert
		Assert.DoesNotContain("SECRETTRAP", redacted, StringComparison.Ordinal);
		Assert.Contains("            community <redacted>", redacted, StringComparison.Ordinal);
		Assert.Contains("            key ****************", redacted, StringComparison.Ordinal);
		Assert.Contains("                community {\n                    add 65000:100", redacted, StringComparison.Ordinal);
		Assert.Equal(text.Split('\n').Length, redacted.Split('\n').Length);
	}

	/// <summary>
	/// Verifies, for the set syntax of VyOS, which prints every secret in clear: the SNMP community, the trap community, the REST API key, the password hashes and the PKI private key are masked, and the route-map
	/// community is kept. The same secrets as in the brace syntax lead to the same result.
	/// </summary>
	[Fact]
	public void VyosBraceAndSet_InTheSetSyntax_MasksEverySecretAndKeepsTheRouteMapCommunity()
	{
		// Arrange
		string[] secrets = ["SnmpCommunity01", "SECRETTRAP", "VyosApiKeyValue", "$6$rounds=656000$VyosSaltAdmin01$VyosAdminHashValueAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", "FakePrivateKeyBodyAAAAAAAAAAAAAAAAAAAA", "BGPSECRET"];
		string text = string.Join(
			'\n',
			"set service snmp community 'SnmpCommunity01' authorization 'ro'",
			"set service snmp trap-target 192.0.2.5 community 'SECRETTRAP'",
			"set service https api keys id admin key 'VyosApiKeyValue'",
			"set system login user admin authentication encrypted-password '$6$rounds=656000$VyosSaltAdmin01$VyosAdminHashValueAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA'",
			"set pki certificate self private key 'FakePrivateKeyBodyAAAAAAAAAAAAAAAAAAAA'",
			"set protocols bgp neighbor 192.0.2.2 password 'BGPSECRET'",
			"set policy route-map RM rule 10 set community 'add 65000:100'");

		// Act
		string redacted = Redacted(text, "vyos");

		// Assert
		Assert.All(secrets, secret => Assert.DoesNotContain(secret, redacted, StringComparison.Ordinal));
		Assert.Contains("set policy route-map RM rule 10 set community 'add 65000:100'", redacted, StringComparison.Ordinal);
		Assert.Equal(text.Split('\n').Length, redacted.Split('\n').Length);
	}

	#endregion

	#region SR Linux

	/// <summary>
	/// Verifies, for SR Linux: the encrypted TLS key (a blob of about two thousand characters), the encrypted SNMP community and the yescrypt password hash of the account are masked, each on its own line, and
	/// the lines around them are not touched.
	/// </summary>
	[Fact]
	public void SrlHashes_MasksTheEncryptedBlobsAndTheYescryptHash()
	{
		// Arrange
		string tlsBlob = "$aes1$FakeKeyHead01=$" + new string('A', 2200);
		string[] secrets = [tlsBlob, "$aes1$FakeCommunity01=$FakeCommunityBodyA==", "$y$j9T$FakeSaltAAAAAAAAAAAAAA/$FakeYescryptHashEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEE"];
		string text = string.Join(
			'\n',
			"        tls {",
			"            profile clab-profile {",
			"                key " + tlsBlob,
			"                certificate \"-----BEGIN CERTIFICATE-----",
			"MIIFakeCertificateBodyIsPublicAAAA",
			"-----END CERTIFICATE-----\"",
			"            }",
			"        }",
			"                community-entry RO-Community {",
			"                    community " + secrets[1],
			"                }",
			"                linuxadmin-user {",
			"                    password " + secrets[2],
			"                }");

		// Act
		string redacted = Redacted(text, "nokia_srl");

		// Assert
		Assert.All(secrets, secret => Assert.DoesNotContain(secret, redacted, StringComparison.Ordinal));
		Assert.Contains("                key <redacted>\n", redacted, StringComparison.Ordinal);
		Assert.Contains("                    community <redacted>\n", redacted, StringComparison.Ordinal);
		Assert.Contains("                    password <redacted>", redacted, StringComparison.Ordinal);
		Assert.Contains("MIIFakeCertificateBodyIsPublicAAAA", redacted, StringComparison.Ordinal);
		Assert.Equal(text.Split('\n').Length, redacted.Split('\n').Length);
	}

	/// <summary>
	/// Verifies, for an encrypted blob that makes its line longer than the scan limit: the whole line is masked, and masking the result again changes nothing.
	/// </summary>
	[Fact]
	public void SrlHashes_WhenTheBlobMakesTheLineLongerThanTheScanLimit_MasksTheWholeLineAndIsStable()
	{
		// Arrange
		string blob = "$aes1$FakeKeyHead01=$" + new string('B', 4500);
		string text = "                key " + blob + "\n            }";

		// Act
		string once = Redacted(text, "nokia_srl");
		string twice = Redacted(once, "nokia_srl");

		// Assert
		Assert.DoesNotContain("BBBBBBBB", once, StringComparison.Ordinal);
		Assert.Equal("                <redacted>\n            }", once);
		Assert.Equal(once, twice);
	}

	#endregion

	#region FRR

	/// <summary>
	/// Verifies, for FRR: the enable and VTY passwords, the key chain key, the BGP peer and group passwords, the OSPF keys and the IS-IS passwords are masked and the lines of routing that carry no secret are kept.
	/// </summary>
	[Fact]
	public void Frr_MasksThePasswordsAndKeysAndKeepsTheRoutingLines()
	{
		// Arrange
		string text = string.Join('\n', _frrLines);

		// Act
		string redacted = Redacted(text, "frr");

		// Assert
		Assert.All(_frrSecrets, secret => Assert.DoesNotContain(secret, redacted, StringComparison.Ordinal));
		Assert.Equal(_frrLines.Length, redacted.Split('\n').Length);
		Assert.Contains(" neighbor 192.0.2.2 remote-as 65001", redacted, StringComparison.Ordinal);
		Assert.Contains(" area 0.0.0.0 authentication message-digest", redacted, StringComparison.Ordinal);
		Assert.Contains(" net 49.0001.1921.6800.1001.00", redacted, StringComparison.Ordinal);
		Assert.Contains("  key-string <redacted>", redacted, StringComparison.Ordinal);
	}

	#endregion
}
