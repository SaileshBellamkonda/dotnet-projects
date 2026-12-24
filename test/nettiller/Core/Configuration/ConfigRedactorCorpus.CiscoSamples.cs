// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

internal static partial class ConfigRedactorCorpus
{
	private const string CISCO_IOS = """
		version 17.6
		service timestamps debug datetime msec
		service password-encryption
		!
		hostname edge-r1
		!
		security passwords min-length 8
		enable secret 9 $9$abcdEFGH1234$sEcReTiOsHaSh0123456789abcdefghijklmnopqrstuvwxyz
		enable password 7 0861A0D55422
		username admin privilege 15 secret 5 $1$sAlT$AbcdefghijklmnopqrstUV
		username ops privilege 1 password 7 0614F4236050
		username lab password 0 lab pass with spaces
		username guest privilege 1
		aaa new-model
		aaa authentication login default group tacacs+ local
		!
		key chain KC1
		·key 1
		··key-string 7 108160A000D4
		·key 2
		··key-string secretKeyString
		!
		crypto isakmp key MyPresharedKey123 address 10.1.1.2
		crypto ikev2 keyring KR1
		·peer PEER1
		··address 10.20.30.40
		··pre-shared-key local KeyringLocalPsk1
		··pre-shared-key remote 6 !KeyringRemoteHash6==
		·peer PEER2
		··address 10.20.30.41
		··pre-shared-key local 0 KeyringClearFirst KeyringClearSecond
		crypto ikev2 profile PROF1
		·match identity remote address 10.20.30.40 255.255.255.255
		·authentication remote pre-share
		·authentication local pre-share key ProfileLocalPsk1
		·keyring local KR1
		crypto map CM1 10 ipsec-manual
		·set peer 10.20.30.40
		·set session-key inbound ah 256 3F1A2B3C4D5E6F708192A3B4C5D6E7F8
		·set session-key outbound esp 257 cipher 0123456789ABCDEF0123456789ABCDEF authenticator FEDCBA9876543210FEDCBA9876543210
		crypto isakmp policy 10
		·encryption aes 256
		·authentication pre-share
		!
		crypto key import rsa my-key pem terminal MyPassphrase01
		-----BEGIN RSA PRIVATE KEY-----
		MIIEowIBAAKCAQEAyFakeBodyLineOne
		··BodyLineTwoBBBBBBBBBB
		-----END RSA PRIVATE KEY-----
		crypto pki certificate chain TP
		·certificate ca 01
		··30820343 30820267 A0030201 02020101 300D0609 2A864886 F70D0101 0B050030
		··quit
		!
		interface GigabitEthernet0/0
		·description uplink to core
		·ip address 10.0.0.1 255.255.255.252
		·ip ospf message-digest-key 1 md5 7 13878755308010E160
		·standby 1 authentication md5 key-string 7 0760D4F582C0
		·standby 2 authentication SHRDkey1
		·vrrp 10 authentication text VrrpTextKey
		·glbp 10 authentication text GlbpTextKey
		·ip ospf authentication-key 7 155270F12011
		·ipv6 ospf authentication ipsec spi 500 md5 A1B2C3D4E5F60718293A4B5C6D7E8F90
		·ipv6 ospf encryption ipsec spi 501 esp aes-cbc 128 90F8E7D6C5B4A3928170695A4B3C2D1E sha1 0F1E2D3C4B5A69788796A5B4C3D2E1F00A1B2C3D
		!
		interface Tunnel10
		·ip address 172.16.0.1 255.255.255.0
		·ip nhrp authentication NhrpKey01
		·authentication mode hmac-sha-256 7 CorpusEigrpKey
		·sap pmk CorpusSapPmk mode-list gcm-encrypt
		·ip pim hello-authentication ah-md5 3 CorpusPimKey
		ip msdp password peer 10.0.0.9 7 CorpusMsdpKey
		·ip nhrp network-id 100
		·ip nhrp holdtime 300
		·tunnel key 1234
		!
		router bgp 65000
		·neighbor 10.0.0.2 remote-as 65001
		·neighbor 10.0.0.2 password 7 12401140C0A1
		·neighbor 10.0.0.2 send-community both
		!
		snmp-server community publicRO RO
		snmp-server community s3cr3tRW RW 10
		snmp-server host 10.9.9.9 version 2c trapCommunity99
		snmp-server user nms grp v3 auth sha AuthPassw0rd priv aes 128 PrivPassw0rd
		tacacs-server host 10.5.5.5 key 7 08A1F0D4E402
		tacacs-server key MyTacacsSecret
		radius server RAD1
		·address ipv4 10.6.6.6 auth-port 1812 acct-port 1813
		·key 7 07F0B0A02350
		radius-server key 0 PlainRadiusKey
		ntp authentication-key 1 md5 12401140C0A1 7
		line vty 0 4
		·password 7 053422C1F080
		·login local
		·transport input ssh
		banner motd ^C
		Authorized users only
		^C
		crypto key generate rsa modulus 2048
		ip ssh version 2
		end
		""";

	private const string CISCO_IOS_XR = """
		!! IOS XR Configuration version = 7.3.2
		!
		hostname xr1
		username labuser
		·group root-lr
		·group cisco-support
		·secret 10 $6$abc12$Hn9zXK.kQmL0ZzZzLongSaltedSha512HashValueXYZ
		!
		tacacs-server host 10.1.1.1 port 49
		·key 7 0861A0D55422
		!
		snmp-server community xrSecretCommunity RO SystemOwner
		router bgp 65000
		·neighbor 192.0.2.1
		··remote-as 65001
		··password encrypted 155270F12011
		·!
		!
		key chain OSPF-KEYS
		·key 1
		··accept-lifetime 00:00:00 january 01 2024 infinite
		··key-string password 7 06A2F5E3C190
		·!
		!
		ntp
		·authentication-key 1 md5 encrypted 02908084D050
		·authentication-key 2 md5 clear XrNtpClearKey
		·authenticate
		·trusted-key 1
		·server 10.1.1.1 key 1
		!
		router ospf 1
		·area 0
		··message-digest-key 1 md5 encrypted 13878755308010E160
		·!
		!
		router isis CORE
		·interface TenGigE0/0/0/1
		··hello-password hmac-md5 encrypted 0A0F03291D5B
		·!
		·lsp-password text clear IsisLspClearKey level 2
		!
		snmp-server user xruser xrgroup v3 auth md5 encrypted 098121A0A1F4C5 priv aes 128 encrypted 1A0F1C2A3B4D5E
		!
		ssh server v2
		end
		""";

	private const string CISCO_NXOS = """
		version 10.4(5) Bios:version 01.11
		feature tacacs+
		username admin password 5 $5$tH9bnQZk$SecretHashNx role network-admin
		username ops password 0 NxClearPw role network-operator
		snmp-server user admin network-admin auth md5 0x1122334455667788 priv aes-128 0x8877665544332211 localizedV2key
		snmp-server user ops network-operator auth sha 0xAA11BB22CC33DD44 priv 0xEE55FF6600771188 localizedkey
		snmp-server user guest network-operator auth md5 0x99AABBCCDDEEFF00 priv 0x0011223344556677 localizedkey engineID 128:0:0:9:3:0:12:41:209:213:60
		snmp-server user nopriv network-operator
		snmp-server community nxCommStr group network-operator
		snmp-server mib community-map nxMapComm context ctx1
		interface Vlan10
		··hsrp 10
		····authentication CorpusHsrpKey
		radius-server key 7 "K7hashvalue"
		radius-server host 10.2.2.2 key 7 "HostKeyHash" authentication accounting
		tacacs-server host 10.3.3.3 key 7 "TacHostKey"
		ip domain-name example.com
		end
		""";

	private const string CISCO_ASA = """
		: Saved
		ASA Version 9.12(4)67
		hostname asa1
		enable password $sha512$5000$AsaEnableHashAAAA pbkdf2
		passwd Qx7zLm2pVd.Rt9Kw encrypted
		username backupsvc password $sha512$5000$AsaUserHash== pbkdf2 privilege 15
		aaa-server TACACS protocol tacacs+
		aaa-server TACACS (inside) host 10.1.1.1
		·key AsaTacacsKey123
		snmp-server host inside 10.2.2.2 community AsaSnmpComm version 2c
		tunnel-group 1.2.3.4 ipsec-attributes
		·ikev1 pre-shared-key AsaIkeV1Psk
		·ikev2 remote-authentication pre-shared-key AsaIkeV2Remote
		·ikev2 local-authentication pre-shared-key AsaTunnelPsk
		failover key AsaFailoverKey
		crypto ikev1 policy 10
		·authentication pre-share
		""";
}
