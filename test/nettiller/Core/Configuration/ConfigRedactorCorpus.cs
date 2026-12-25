// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// A corpus of realistic configuration texts with the secrets that must not survive redaction.
/// </summary>
/// <remarks>
/// <para>
/// The texts are written for this repository in the shapes real devices print them; every secret and every user name is a made-up value. Each sample lists every secret string that
/// appears in it, so the property tests can prove that none is left in the output and that no other line changed.
/// </para>
/// </remarks>
internal static partial class ConfigRedactorCorpus
{
	/// <summary>One sample configuration.</summary>
	/// <param name="Name">The sample name.</param>
	/// <param name="Text">The configuration text with <c>\n</c> line endings.</param>
	/// <param name="Secrets">The secret strings contained in <paramref name="Text"/>.</param>
	internal sealed record Sample(string Name, string Text, string[] Secrets);

	/// <summary>Gets the sample names, for theory data.</summary>
	internal static IEnumerable<string> Names => All.Select(static sample => sample.Name);

	/// <summary>Gets every sample.</summary>
	internal static IReadOnlyList<Sample> All { get; } =
	[
		new("cisco_ios", Normalize(CISCO_IOS), ["$9$abcdEFGH1234$sEcReTiOsHaSh0123456789abcdefghijklmnopqrstuvwxyz", "0861A0D55422", "$1$sAlT$AbcdefghijklmnopqrstUV", "0614F4236050", "lab pass with spaces", "108160A000D4", "secretKeyString", "MyPresharedKey123", "13878755308010E160", "0760D4F582C0", "SHRDkey1", "VrrpTextKey", "155270F12011", "12401140C0A1", "s3cr3tRW", "trapCommunity99", "AuthPassw0rd", "PrivPassw0rd", "08A1F0D4E402", "MyTacacsSecret", "07F0B0A02350", "PlainRadiusKey", "053422C1F080", "MyPassphrase01", "MIIEowIBAAKCAQEAyFakeBodyLineOne", "BodyLineTwoBBBBBBBBBB", "publicRO", "KeyringLocalPsk1", "!KeyringRemoteHash6==", "KeyringClearFirst", "KeyringClearSecond", "ProfileLocalPsk1", "3F1A2B3C4D5E6F708192A3B4C5D6E7F8", "0123456789ABCDEF0123456789ABCDEF", "FEDCBA9876543210FEDCBA9876543210", "A1B2C3D4E5F60718293A4B5C6D7E8F90", "90F8E7D6C5B4A3928170695A4B3C2D1E", "0F1E2D3C4B5A69788796A5B4C3D2E1F00A1B2C3D", "NhrpKey01", "GlbpTextKey", "CorpusEigrpKey", "CorpusSapPmk", "CorpusPimKey", "CorpusMsdpKey"]),
		new("cisco_iosxr", Normalize(CISCO_IOS_XR), ["$6$abc12$Hn9zXK.kQmL0ZzZzLongSaltedSha512HashValueXYZ", "0861A0D55422", "xrSecretCommunity", "155270F12011", "06A2F5E3C190", "02908084D050", "XrNtpClearKey", "13878755308010E160", "0A0F03291D5B", "IsisLspClearKey", "098121A0A1F4C5", "1A0F1C2A3B4D5E"]),
		new("cisco_nxos", Normalize(CISCO_NXOS), ["$5$tH9bnQZk$SecretHashNx", "NxClearPw", "0x1122334455667788", "0x8877665544332211", "nxCommStr", "nxMapComm", "K7hashvalue", "HostKeyHash", "TacHostKey", "0xAA11BB22CC33DD44", "0xEE55FF6600771188", "0x99AABBCCDDEEFF00", "0x0011223344556677", "CorpusHsrpKey"]),
		new("arista_eos", Normalize(ARISTA_EOS), ["$6$eosSaltXX$EosSha512HashValueLongerThanEight", "$6$enSalt$EnableShaHashValueABCDEFG", "$6$rtSalt$RootShaHashValueABCDEFG", "publiccom", "string123", "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA", "BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB", "02E02181256170", "11A011D00140", "CorpusMacsecCak"]),
		new("juniper_junos", Normalize(JUNIPER_JUNOS), ["$6$JunSalt$RootHashHashHash", "$1$abcd$JunUserHash", "AAAAB3NzaC1yc2EAAAADAQABAAABAQC7fakekeymaterial==", "$9$syntheticJunosCipherText0123456789abcdefghijklmnopq", "CorrectHorseBattery", "hunter22", "$9$FAKEHASHDATAXXXXXXXXXXXXXXXXXXXX", "publicJunos", "$9$bgpKeyEncrypted12345", "trapGroupComm1", "CorpusBareComm"]),
		new("paloalto_panos", Normalize(PALO_ALTO_PAN_OS), ["$1$abcdefgh$PaloAltoPasswordHash", "panSnmpCommunity", "PanPskValue123", "MIIEvQIBADANBgkqhkiG9w0BAQEFAAPanPrivateKey"]),
		new("fortinet", Normalize(FORTI_OS), ["SH2abcdefghijklmnopqrstuvwxyzABCDEFGH1234567890+/==", "fortiCommunityName", "LdapEncBlobABCDEFG0123456789==", "PskEncBlobXYZ0123456789ABCDEF==", "CertPwdEncBlob0123456789==", "MIIFHDBOBgkqhkiG9w0BBQ0wQTApBgkqhkiG9w0BBQwwHAQIKeyBodyLine1Aaaa", "BbbbBodyLine2CcccDdddEeeeFfff0123456789+/BodyLine3==", "BgpEnc0123456789ABCDEF==", "ClearFortiPw"]),
		new("huawei", Normalize(HUAWEI_VRP), ["Huaw3iHashValueXYZ", "m`@d4R_wZ1Yq8LNKb)tCF%2vMs7HAE", "2nD=7!MQc4V-Rt8#bX/J}Pz5W3", "hwWriteCommunity", "AuthCipherBlob0123", "PrivCipherBlob4567", "OspfMd5Cipher123", "CorpusIsisKey", "CorpusTrapComm", "CorpusSaKey"]),
		new("vyos", Normalize(VY_OS), ["$6$rounds=656000$abcdefgh$VyosHashValueXYZ", "snmpPublic", "trapCommVy", "BgpNeighborPw", "WgPrivateKeyBase64Value=", "WgPresharedValue=", "IpsecPskValue", "PkiPrivateKeyValue", "UrlPassw0rd", "VyosAuthPlainKey", "VyosPrivPlainKey", "VyosPlainPw"]),
		new("vyos_brace", string.Join('\n', VyosCaptures.ShowConfigurationLines), [.. VyosCaptures.ShowConfigurationSecrets]),
		new("vyos_brace_docs", Normalize(VY_OS_BRACE_DOCS), ["SECRETCOMM", "SECRETTRAP2", "AuthKeyDocs", "PrivKeyDocs", "OspfMd5KeyDocs", "IpsecSecretDocs", "IpsecPreSharedDocs", "WgDocsPrivateKey", "WgDocsPsk", "DocsPlainPw", "RadiusKeyDocs"]),
		new("vyos_set_commands", string.Join('\n', VyosCaptures.ShowConfigurationCommandsLines), [.. VyosCaptures.ShowConfigurationCommandsSecrets]),
		new("nokia_srl", Normalize(NOKIA_SRL), ["$aes1$FakeTlsKeyBlobAAAAAAAAAA=$FakeTlsKeyBlobBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB", "$aes1$FakeCommunityBlobCC=$FakeCommunityBlobDDDDDD==", "$y$j9T$FakeSaltAAAAAAAAAAAAAA/$FakeYescryptHashEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEE"]),
		new("generic", Normalize(GENERIC), ["EnvPass11", "ApiKeyVal77", "JsonPass99", "TokenVal55"]),
		new("juniper_junos_set", Normalize(JUNIPER_JUNOS_SET), ["$6$SetSalt$SetRootHash", "setCommunityPub", "trapSetComm2", "$9$setBgpKeyEnc123"]),
		new("paloalto_panos_cli", Normalize(PALO_ALTO_PAN_OS_CLI), ["cliSnmpComm77", "$1$cliSalt$CliPasswordHash", "-AQ==cliPskEncBlob0123456789=", "cliRadiusSecret9", "SetFormPsk77", "setSnmpComm88"]),
		new("cisco_asa", Normalize(CISCO_ASA), ["$sha512$5000$AsaEnableHashAAAA", "Qx7zLm2pVd.Rt9Kw", "$sha512$5000$AsaUserHash==", "AsaTacacsKey123", "AsaSnmpComm", "AsaIkeV1Psk", "AsaTunnelPsk", "AsaIkeV2Remote", "AsaFailoverKey"]),
	];

	/// <summary>Gets a sample by name.</summary>
	/// <param name="name">The sample name.</param>
	/// <returns>The sample.</returns>
	internal static Sample Get(string name) => All.Single(sample => sample.Name == name);

	/// <summary>Converts a sample to the text a device prints: raw-string samples mark each leading space of a line with a middle dot, because this repository forbids spaces after tabs in source files.</summary>
	private static string Normalize(string text)
	{
		string[] lines = text.Replace("\r\n", "\n", StringComparison.Ordinal).TrimStart('\n').Split('\n');
		for (int i = 0; i < lines.Length; i++)
		{
			string line = lines[i];
			int dots = 0;
			while (dots < line.Length && line[dots] == INDENT_MARK)
			{
				dots++;
			}

			if (dots > 0)
			{
				lines[i] = new string(' ', dots) + line[dots..];
			}
		}

		return string.Join('\n', lines);
	}

	private const char INDENT_MARK = '\u00b7';

	private const string ARISTA_EOS = """
		! device: eos-test-01 (DCS-7050SX3-48YC8, EOS-4.29.2F)
		!
		username admin privilege 15 role network-admin secret sha512 $6$eosSaltXX$EosSha512HashValueLongerThanEight
		enable secret sha512 $6$enSalt$EnableShaHashValueABCDEFG
		aaa root secret sha512 $6$rtSalt$RootShaHashValueABCDEFG
		mac security
		···profile P1
		······key 0a1b2c3d 7 CorpusMacsecCak
		snmp-server community publiccom ro
		snmp-server host 10.1.2.3 version 1 string123
		snmp-server user u1 g1 v3 localized 0102030405060708 auth sha AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA priv aes BBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB
		radius-server host 10.7.7.7 key 7 02E02181256170
		tacacs-server key 7 11A011D00140
		management ssh
		···authentication mode keyboard-interactive
		ip radius source-interface Management1
		end
		""";

	private const string JUNIPER_JUNOS = """
		version 22.4R3-S2.11;
		system {
		····host-name srx1;
		····root-authentication {
		········encrypted-password "$6$JunSalt$RootHashHashHash"; ## SECRET-DATA
		····}
		····login {
		········user backupsvc {
		············uid 2002;
		············class super-user;
		············authentication {
		················encrypted-password "$1$abcd$JunUserHash"; ## SECRET-DATA
		················ssh-rsa "ssh-rsa AAAAB3NzaC1yc2EAAAADAQABAAABAQC7fakekeymaterial== backupsvc@host"; ## SECRET-DATA
		············}
		········}
		····}
		····authentication-order [ password radius ];
		····radius-server {
		········10.0.0.1 {
		············secret "$9$syntheticJunosCipherText0123456789abcdefghijklmnopq"; ## SECRET-DATA
		········}
		····}
		····archival {
		········configuration {
		············archive-sites {
		················"ftp://demouser:CorrectHorseBattery@203.0.113.10/backup/";
		················"scp://ops:hunter22@203.0.113.11/backup/" password "$9$FAKEHASHDATAXXXXXXXXXXXXXXXXXXXX"; ## SECRET-DATA
		············}
		········}
		····}
		}
		snmp {
		····community CorpusBareComm;
		····community publicJunos {
		········authorization read-only;
		····}
		····trap-group trapGroupComm1 {
		········targets {
		············10.4.4.4;
		········}
		····}
		}
		protocols {
		····bgp {
		········group ext {
		············authentication-key "$9$bgpKeyEncrypted12345";
		········}
		····}
		}
		""";

	private const string HUAWEI_VRP = """
		#
		sysname HUAWEI
		#
		aaa
		·local-user admin password irreversible-cipher $1a$Zf7K,Rm%4)$Huaw3iHashValueXYZ$
		·local-user ops password cipher %^%#m`@d4R_wZ1Yq8LNKb)tCF%2vMs7HAE%^%#
		·local-user ops service-type ssh
		#
		snmp-agent community read cipher %^%#2nD=7!MQc4V-Rt8#bX/J}Pz5W3%^%#
		snmp-agent community write simple hwWriteCommunity
		snmp-agent usm-user v3 nms group1 authentication-mode sha cipher AuthCipherBlob0123 privacy-mode aes128 cipher PrivCipherBlob4567
		#
		ospf 1
		·area 0.0.0.0
		··authentication-mode md5 1 cipher OspfMd5Cipher123
		·isis authentication-mode md5 plain CorpusIsisKey
		snmp-agent target-host trap address udp-domain 10.1.1.1 params securityname CorpusTrapComm v2c
		sa string-key outbound esp cipher CorpusSaKey
		#
		return
		""";

	private const string VY_OS = """
		set system host-name 'vyos1'
		set system login user vyos authentication encrypted-password '$6$rounds=656000$abcdefgh$VyosHashValueXYZ'
		set system login user ops authentication plaintext-password 'VyosPlainPw'
		set service snmp community snmpPublic authorization 'ro'
		set service snmp trap-target 10.10.10.10 community 'trapCommVy'
		set service snmp v3 user vyosu auth plaintext-key 'VyosAuthPlainKey'
		set service snmp v3 user vyosu privacy plaintext-key 'VyosPrivPlainKey'
		set protocols bgp neighbor 10.10.10.1 password 'BgpNeighborPw'
		set interfaces wireguard wg0 private-key 'WgPrivateKeyBase64Value='
		set interfaces wireguard wg0 peer testpeer preshared-key 'WgPresharedValue='
		set vpn ipsec authentication psk peer_1_2_3_4 secret 'IpsecPskValue'
		set pki certificate openvpn_vtun3 private key 'PkiPrivateKeyValue'
		# see http://user:UrlPassw0rd@domain.tld/
		set system ntp server 0.pool.ntp.org
		""";

	// VyOS brace format ("show configuration") in the shapes the VyOS documentation gives for its secret-bearing nodes, with made-up values. Unlike "vyos_brace" these shapes were NOT captured from a device:
	// the live VyOS 2026.03 masks password, key and encrypted-password itself, and these show what the rules must catch if a release (or a node) prints them in clear. The look-alikes that are not secrets
	// (a community list, a route-map "set community", a trap target without a community) must stay as they are.
	private const string VY_OS_BRACE_DOCS = """
		service {
		····snmp {
		········community SECRETCOMM {
		············authorization ro
		············client 192.0.2.10
		········}
		········trap-target 192.0.2.5 {
		············community SECRETTRAP2
		············port 162
		········}
		········trap-target 192.0.2.6 {
		············port 162
		········}
		········v3 {
		············user vyosu {
		················auth {
		····················plaintext-key AuthKeyDocs
		····················type sha
		················}
		················privacy {
		····················plaintext-key PrivKeyDocs
		····················type aes
		················}
		············}
		········}
		····}
		}
		policy {
		····community-list BLUE {
		········rule 10 {
		············action permit
		············regex 65000:100
		········}
		····}
		····route-map RM {
		········rule 10 {
		············action permit
		············set {
		················community "add 65000:100"
		············}
		········}
		····}
		}
		protocols {
		····ospf {
		········area 0 {
		············authentication {
		················md5 {
		····················key-id 1 {
		························md5-key OspfMd5KeyDocs
		····················}
		················}
		············}
		········}
		····}
		}
		vpn {
		····ipsec {
		········authentication {
		············psk PSK1 {
		················secret IpsecSecretDocs
		············}
		········}
		········site-to-site {
		············peer 203.0.113.1 {
		················authentication {
		····················pre-shared-secret IpsecPreSharedDocs
		················}
		············}
		········}
		····}
		}
		interfaces {
		····wireguard wg0 {
		········private-key WgDocsPrivateKey
		········peer testpeer {
		············preshared-key WgDocsPsk
		········}
		····}
		}
		system {
		····login {
		········user ops {
		············authentication {
		················plaintext-password DocsPlainPw
		············}
		········}
		········radius {
		············server 192.0.2.20 {
		················key RadiusKeyDocs
		················port 1812
		············}
		········}
		····}
		}
		""";

	private const string NOKIA_SRL = """
		····!!! ACL rules allowing incoming tcp/57411 for the eda-discovery grpc server
		····system {
		········name {
		············host-name n1
		········}
		········tls {
		············server-profile clab-profile {
		················key $aes1$FakeTlsKeyBlobAAAAAAAAAA=$FakeTlsKeyBlobBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBBB
		············}
		········}
		········snmp {
		············access-group SNMPv2-RO-Community {
		················security-level no-auth-no-priv
		················community-entry RO-Community {
		····················community $aes1$FakeCommunityBlobCC=$FakeCommunityBlobDDDDDD==
		················}
		············}
		········}
		········aaa {
		············authentication {
		················idle-timeout 7200
		················linuxadmin-user {
		····················password $y$j9T$FakeSaltAAAAAAAAAAAAAA/$FakeYescryptHashEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEEE
		················}
		············}
		········}
		····}
		""";

	private const string GENERIC = """
		export DB_PASSWORD=EnvPass11
		api_key: ApiKeyVal77
		{"host": "db1", "password": "JsonPass99"}
		auth-token TokenVal55
		retries: 3
		""";

	private const string JUNIPER_JUNOS_SET = """
		set version 22.4R3-S2.11
		set system host-name srx2
		set system root-authentication encrypted-password "$6$SetSalt$SetRootHash"
		set system login user backupsvc class super-user
		set snmp community setCommunityPub authorization read-only
		set snmp trap-group trapSetComm2 targets 10.4.4.5
		set snmp trap-group trapSetComm2 version v2
		set protocols bgp group ext authentication-key "$9$setBgpKeyEnc123"
		set protocols ospf area 0.0.0.0 interface ge-0/0/0.0 authentication md5 1
		set interfaces ge-0/0/0 unit 0 family inet address 10.0.0.1/24
		""";

	/// <summary>Gets lines that look secret-bearing but carry no secret and must pass through unchanged.</summary>
	internal static IReadOnlyList<string> NonSecretLines { get; } =
	[
		"service password-encryption",
		"password encryption aes",
		"security passwords min-length 8",
		"no service password-recovery",
		"key chain KC1",
		" key 1",
		"  key 10",
		"crypto key generate rsa modulus 2048",
		"crypto key zeroize rsa",
		"username x privilege 15",
		"username guest nopassword",
		"neighbor 10.0.0.2 send-community both",
		"neighbor 10.0.0.2 send-community extended",
		"ip community-list standard CL1 permit 65000:100",
		"route-map RM permit 10",
		" set community 65000:100 additive",
		"tunnel key 1234",
		"authentication-order [ password radius ];",
		"authentication-order [ password tacplus ];",
		"aaa authentication login default group tacacs+ local",
		"radius server RAD1",
		"tacacs server T1",
		"ip ssh version 2",
		"snmp-server enable traps bgp",
		"snmp-server location Datacenter 1",
		"password-policy",
		"transport input ssh",
		"description reset the shared secret policy document",
		"interface Tunnel0",
		"login local",
		"ntp server 10.0.0.1 key 5",
		"hostname secret-router",
		"set service https api keys id admin",
		"set service https api rest",
		"        community-list BLUE {",
		"                community \"add 65000:100\"",
		"            key ****************",
		"            password ****************",
		"                encrypted-password ****************",
		"-----BEGIN CERTIFICATE-----",
		"MIIDdzCCAl+gAwIBAgIEAgAAuTANBgkqhkiG9w0BAQUFADBaMQswCQYDVQQGEwJJ",
		"-----END CERTIFICATE-----",
		"set system ntp server 0.pool.ntp.org",
		"<hostname>fw1</hostname>",
		"<password-complexity>",
		"set admintimeout 30",
		"authentication local pre-share",
		"authentication remote pre-share",
		"authentication remote rsa-sig",
		"authentication remote eap query-identity",
		"crypto ikev2 keyring KR1",
		"crypto ikev2 profile PROF1",
		"crypto map CM1 10 ipsec-isakmp",
		"ip nhrp network-id 1",
		"ip nhrp holdtime 300",
		"ip nhrp map 10.0.0.1 192.0.2.1",
		"ip nhrp nhs 10.0.0.1",
		"snmp-server user u g v3",
		"vrrp 1 authentication md5 key-chain KC",
		"standby 1 authentication md5 key-chain KC",
		"ntp trusted-key 1",
		"ntp server 10.1.1.1 key 1",
		"ntp authenticate",
		"ipv6 ospf authentication null",
		"ipv6 ospf encryption null",
		"ip ospf authentication message-digest",
		"isis authentication key-chain KC",
		"set snmp trap-group",
		"    targets {",
		"set system host-name r1",
		"set deviceconfig system hostname fw1",
		"snmp-community-string",
		"pre-shared-key",
		"hello-password keychain KC",
	];
}
