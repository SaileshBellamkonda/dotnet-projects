// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

internal static partial class ConfigRedactorCorpus
{
	private const string PALO_ALTO_PAN_OS = """
		<config version="10.1.0" urldb="paloaltonetworks" detail-version="10.1.6">
		··<mgt-config>
		····<users>
		······<entry name="admin">
		········<phash>$1$abcdefgh$PaloAltoPasswordHash</phash>
		········<permissions>
		··········<role-based>
		············<superuser>yes</superuser>
		··········</role-based>
		········</permissions>
		······</entry>
		····</users>
		··</mgt-config>
		··<devices>
		····<entry name="localhost.localdomain">
		······<deviceconfig>
		········<system>
		··········<hostname>fw1</hostname>
		··········<snmp-setting>
		············<access-setting>
		··············<version>
		················<v2c>
		··················<snmp-community-string>panSnmpCommunity</snmp-community-string>
		················</v2c>
		··············</version>
		············</access-setting>
		··········</snmp-setting>
		··········<password-complexity>
		············<enabled>yes</enabled>
		··········</password-complexity>
		········</system>
		······</deviceconfig>
		······<network>
		········<ike>
		··········<gateway>
		············<entry name="gw1">
		··············<authentication>
		················<pre-shared-key>
		··················<key>PanPskValue123</key>
		················</pre-shared-key>
		··············</authentication>
		············</entry>
		··········</gateway>
		········</ike>
		······</network>
		····</entry>
		··</devices>
		··<shared>
		····<certificate>
		······<entry name="c1">
		········<private-key>MIIEvQIBADANBgkqhkiG9w0BAQEFAAPanPrivateKey</private-key>
		······</entry>
		····</certificate>
		··</shared>
		</config>
		""";

	private const string FORTI_OS = """
		config system global
		····set admintimeout 30
		····set hostname "fgt1"
		end
		config system admin
		····edit "admin"
		········set accprofile "super_admin"
		········set password ENC SH2abcdefghijklmnopqrstuvwxyzABCDEFGH1234567890+/==
		····next
		····edit "backup"
		········set passwd ClearFortiPw
		····next
		end
		config system snmp community
		····edit 1
		········set name "fortiCommunityName"
		········config hosts
		············edit 1
		················set ip 10.0.0.5 255.255.255.255
		············next
		········end
		····next
		end
		config user ldap
		····edit "ldap1"
		········set server "10.0.0.9"
		········set password ENC LdapEncBlobABCDEFG0123456789==
		····next
		end
		config vpn ipsec phase1-interface
		····edit "vpn1"
		········set psksecret ENC PskEncBlobXYZ0123456789ABCDEF==
		····next
		end
		config vpn certificate local
		····edit "cert1"
		········set password ENC CertPwdEncBlob0123456789==
		········set private-key "-----BEGIN ENCRYPTED PRIVATE KEY-----
		MIIFHDBOBgkqhkiG9w0BBQ0wQTApBgkqhkiG9w0BBQwwHAQIKeyBodyLine1Aaaa
		BbbbBodyLine2CcccDdddEeeeFfff0123456789+/BodyLine3==
		-----END ENCRYPTED PRIVATE KEY-----
		"
		····next
		end
		config router bgp
		····config neighbor
		········edit "10.1.1.1"
		············set password ENC BgpEnc0123456789ABCDEF==
		········next
		····end
		end
		""";

	private const string PALO_ALTO_PAN_OS_CLI = """
		deviceconfig {
		··system {
		····hostname fw1;
		····snmp-setting {
		······access-setting {
		········version {
		··········v2c {
		············snmp-community-string cliSnmpComm77;
		··········}
		········}
		······}
		····}
		··}
		}
		mgt-config {
		··users {
		····admin {
		······phash $1$cliSalt$CliPasswordHash;
		······permissions {
		········role-based {
		··········superuser yes;
		········}
		······}
		····}
		··}
		}
		shared {
		··server-profile {
		····radius {
		······rad1 {
		········server {
		··········r1 {
		············ip-address 10.0.0.9;
		············secret -AQ==cliRadiusSecret9=;
		··········}
		········}
		······}
		····}
		··}
		}
		network {
		··ike {
		····gateway {
		······gw1 {
		········authentication {
		··········pre-shared-key {
		············key -AQ==cliPskEncBlob0123456789=;
		··········}
		········}
		······}
		····}
		··}
		}
		set network ike gateway gw2 authentication pre-shared-key key SetFormPsk77
		set deviceconfig system snmp-setting access-setting version v2c snmp-community-string setSnmpComm88
		set deviceconfig system hostname fw1
		""";
}
