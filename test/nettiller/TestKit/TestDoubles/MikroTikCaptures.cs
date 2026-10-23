// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// Verbatim transcripts of a real MikroTik RouterOS 7 CLI over SSH, the fixtures the <c>mikrotik_routeros</c> driver, its simulator and its classifier tests are written against.
/// </summary>
/// <remarks>
/// <para>
/// Provenance: image <c>evilfreelancer/docker-routeros:7.23.8</c> (RouterOS <c>7.23.8 (long-term)</c>, Cloud Hosted Router, free licence), digest <c>sha256:f8a8fd412668f5e995d239621caa98b70ba178d2fb0f6eb938fe977e97b166d9</c>, started with plain <c>docker run</c> and the SSH port published
/// (no KVM, no extra Docker flags), captured on 2026-10-31 through OpenSSH on a pseudo terminal (24 x 80 unless the member says otherwise; the <c>Sized</c> members use a 1000 x 511 <c>vt100</c> pty and a password-protected account) logged in as <c>admin</c> with the empty (or, for the <c>Sized</c> members, a lab password set through an SSH exec request first)
/// password, with the login options named in the members (<c>+ct</c> turns colours and terminal detection off, <c>200w500h</c> sets the terminal size). Each member is the byte stream that
/// arrived after one input line (or at login), with the line breaks and ESC sequences as the device sent them (the <c>ESC [ 9999 B</c> before each prompt is real). The ssh client's own
/// known-host warning is not part of any member.
/// </para>
/// <para>
/// Only the system id (<c>system-id</c> and the <c>system id =</c> export header line) is not verbatim: it is replaced by <c>XXXXXXXXXXX</c>. The empty-password lab login is the image default,
/// no credential of a real device is captured. RouterOS 6 could not be captured in the lab (its container image did not answer SSH through a published port), so there are no version 6 transcripts here.
/// </para>
/// </remarks>
internal static class MikroTikCaptures
{
	/// <summary>Banner, first interactive login of a fresh image (login <c>admin+ct</c>), ending at the licence question; the input line sent next was <c>n</c> and Enter.</summary>
	public static string FirstLoginBanner { get; } =
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\n" +
		"  MMM      MMM       KKK                          TTTTTTTTTTT      KKK\r\n" +
		"  MMMM    MMMM       KKK                          TTTTTTTTTTT      KKK\r\n" +
		"  MMM MMMM MMM  III  KKK  KKK  RRRRRR     OOOOOO      TTT     III  KKK  KKK\r\n" +
		"  MMM  MM  MMM  III  KKKKK     RRR  RRR  OOO  OOO     TTT     III  KKKKK\r\n" +
		"  MMM      MMM  III  KKK KKK   RRRRRR    OOO  OOO     TTT     III  KKK KKK\r\n" +
		"  MMM      MMM  III  KKK  KKK  RRR  RRR   OOOOOO      TTT     III  KKK  KKK\r\n" +
		"\n" +
		"  MikroTik RouterOS 7.23.8 (c) 1999-2026       https://www.mikrotik.com/\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"Do you want to see the software license? [Y/n]: ";

	/// <summary>Reply to the licence answer: the F1 hint, then the forced password-change prompt that the next input, Ctrl-C (<c>0x03</c>), skips.</summary>
	public static string FirstLoginAfterLicenceAnswer { get; } =
		"n\r\n" +
		"\n" +
		"Press F1 for help\r\n" +
		"\r\u001b[9999B\r\u001b[9999B\r\n" +
		"\r\n" +
		"\r\n" +
		"Change your password (Ctrl-C to skip)\r\n" +
		"\r\r\r\u001b[9999Bnew password> \rnew password> ";

	/// <summary>Reply to Ctrl-C at the password-change prompt: the first command prompt (login <c>admin+ct</c>).</summary>
	public static string FirstLoginAfterPasswordSkip { get; } =
		"\r\n" +
		"\r\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary>Tail of the login with the default terminal handling (login <c>admin</c>, 24 x 80 pty): after the Ctrl-C reply the prompt is drawn, padded, and drawn again.</summary>
	public static string LoginDefaultTerminalTail { get; } =
		"\rnew password> \r\n" +
		"\r\r\r\r\r[admin@CHR] >                                                                  \r[admin@CHR] > ";

	/// <summary>Reply to Ctrl-C at the password-change prompt on a later login (login <c>admin+ct</c>; the licence question is not asked again).</summary>
	public static string LoginAfterPasswordSkip { get; } =
		"\r\n" +
		"\r\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/system resource print</c>.</summary>
	public static string SystemResourcePrint { get; } =
		"/system resource print\r\n" +
		"\r                   uptime: 1m19s                                     \r\n" +
		"                  version: 7.23.8 (long-term)                        \r\n" +
		"               build-time: 2026-10-08 09:46:16                       \r\n" +
		"         factory-software: 7.1                                       \r\n" +
		"              free-memory: 304.3MiB                                  \r\n" +
		"             total-memory: 512.0MiB                                  \r\n" +
		"                      cpu: QEMU                                      \r\n" +
		"                cpu-count: 4                                         \r\n" +
		"            cpu-frequency: 4008MHz                                   \r\n" +
		"                 cpu-load: 0%                                        \r\n" +
		"           free-hdd-space: 69.2MiB                                   \r\n" +
		"          total-hdd-space: 89.2MiB                                   \r\n" +
		"  write-sect-since-reboot: 1352                                      \r\n" +
		"         write-sect-total: 1352                                      \r\n" +
		"        architecture-name: x86_64                                    \r\n" +
		"               board-name: CHR QEMU Standard PC (i440FX + PIIX, 1996)\r\n" +
		"                 platform: MikroTik                                  \r\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/system identity print</c>.</summary>
	public static string SystemIdentityPrint { get; } =
		"/system identity print\r\n" +
		"\r  name: CHR\r\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/system routerboard print</c> on the virtual router: an error (there is no board).</summary>
	public static string SystemRouterboardPrintOnVirtualRouter { get; } =
		"/system routerboard print\r\n" +
		"\rbad command name routerboard (line 1 column 9)\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/system clock print</c>: the date is ISO (<c>2026-10-31</c>).</summary>
	public static string SystemClockPrint { get; } =
		"/system clock print\r\n" +
		"\r                  time: 06:22:49  \r\n" +
		"                  date: 2026-10-31\r\n" +
		"  time-zone-autodetect: yes       \r\n" +
		"        time-zone-name: manual    \r\n" +
		"            gmt-offset: +00:00    \r\n" +
		"            dst-active: no        \r\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/system package print</c>.</summary>
	public static string SystemPackagePrint { get; } =
		"/system package print\r\n" +
		"\rColumns: NAME, VERSION, BUILD-TIME, SIZE\r\n" +
		"# NAME      VERSION  BUILD-TIME           SIZE   \r\n" +
		"0 routeros  7.23.8   2026-10-08 09:46:16  19.8MiB\r\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/system license print</c> (the system id is scrubbed).</summary>
	public static string SystemLicensePrint { get; } =
		"/system license print\r\n" +
		"\r  system-id: XXXXXXXXXXX\r\n" +
		"      level: free       \r\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface print without-paging</c>.</summary>
	public static string InterfacePrint { get; } =
		"/interface print without-paging\r\n" +
		"\rFlags: R - RUNNING\r\n" +
		"Columns: NAME, TYPE, ACTUAL-MTU, MAC-ADDRESS\r\n" +
		"#   NAME    TYPE      ACTUAL-MTU  MAC-ADDRESS      \r\n" +
		"0 R ether1  ether           1500  52:54:00:12:34:56\r\n" +
		"1 R lo      loopback       65536  00:00:00:00:00:00\r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface print terse without-paging</c>.</summary>
	public static string InterfacePrintTerse { get; } =
		"/interface print terse without-paging\r\n" +
		"\r0 R name=ether1 default-name=ether1 type=ether mtu=1500 actual-mtu=1500 vrf=main mac-address=52:54:00:12:34:56 last-link-up-time=2026-10-31 06:21:39 link-downs=0\r\n" +
		"1 R name=lo type=loopback mtu=65536 actual-mtu=65536 vrf=main mac-address=00:00:00:00:00:00 last-link-up-time=2026-10-31 06:21:38 link-downs=0\r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface print detail without-paging</c>.</summary>
	public static string InterfacePrintDetail { get; } =
		"/interface print detail without-paging\r\n" +
		"\rFlags: D - DYNAMIC; X - DISABLED; I - INACTIVE, R - RUNNING; S - SLAVE; \r\n" +
		"P - PASSTHROUGH \r\n" +
		" 0   R   name=\"ether1\" default-name=\"ether1\" type=\"ether\" mtu=1500 \r\n" +
		"         actual-mtu=1500 vrf=main mac-address=52:54:00:12:34:56 \r\n" +
		"         last-link-up-time=2026-10-31 06:21:39 link-downs=0 \r\n" +
		"\r\n" +
		" 1   R   name=\"lo\" type=\"loopback\" mtu=65536 actual-mtu=65536 vrf=main \r\n" +
		"         mac-address=00:00:00:00:00:00 last-link-up-time=2026-10-31 06:21:38 \r\n" +
		"         link-downs=0 \r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface print brief without-paging</c>.</summary>
	public static string InterfacePrintBrief { get; } =
		"/interface print brief without-paging\r\n" +
		"\rFlags: R - RUNNING\r\n" +
		"Columns: NAME, TYPE, ACTUAL-MTU, MAC-ADDRESS\r\n" +
		"#   NAME    TYPE      ACTUAL-MTU  MAC-ADDRESS      \r\n" +
		"0 R ether1  ether           1500  52:54:00:12:34:56\r\n" +
		"1 R lo      loopback       65536  00:00:00:00:00:00\r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface ethernet print without-paging</c>.</summary>
	public static string InterfaceEthernetPrint { get; } =
		"/interface ethernet print without-paging\r\n" +
		"\rFlags: R - RUNNING\r\n" +
		"Columns: NAME, MTU, MAC-ADDRESS, ARP\r\n" +
		"#   NAME     MTU  MAC-ADDRESS        ARP    \r\n" +
		"0 R ether1  1500  52:54:00:12:34:56  enabled\r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/ip address print without-paging</c>.</summary>
	public static string IpAddressPrint { get; } =
		"/ip address print without-paging\r\n" +
		"\rFlags: D - DYNAMIC\r\n" +
		"Columns: ADDRESS, NETWORK, INTERFACE, VRF\r\n" +
		"#   ADDRESS       NETWORK   INTERFACE  VRF \r\n" +
		"0 D 10.0.2.15/24  10.0.2.0  ether1     main\r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/ip route print terse without-paging</c>.</summary>
	public static string IpRoutePrintTerse { get; } =
		"/ip route print terse without-paging\r\n" +
		"\rDAd dst-address=0.0.0.0/0 routing-table=main gateway=10.0.2.2 immediate-gw=10.0.2.2%ether1 distance=1 scope=30 target-scope=10 vrf-interface=ether1\r\n" +
		"DAc dst-address=10.0.2.0/24 routing-table=main gateway=ether1 immediate-gw=ether1 distance=0 scope=10 target-scope=5 local-address=10.0.2.15%ether1\r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/ip route print detail without-paging</c>.</summary>
	public static string IpRoutePrintDetail { get; } =
		"/ip route print detail without-paging\r\n" +
		"\rFlags: D - DYNAMIC; X - DISABLED, I - INACTIVE, A - ACTIVE; \r\n" +
		"c - CONNECT, s - STATIC, r - RIP, b - BGP, o - OSPF, i - IS-IS, d - DHCP, v - VPN, m - MODEM, y - BGP-MPLS-VPN;\r\n" +
		"H - HW-OFFLOADED; + - ECMP \r\n" +
		"   DAd   dst-address=0.0.0.0/0 routing-table=main gateway=10.0.2.2 \r\n" +
		"         immediate-gw=10.0.2.2%ether1 distance=1 scope=30 target-scope=10 \r\n" +
		"         vrf-interface=ether1 \r\n" +
		"\r\n" +
		"   DAc   dst-address=10.0.2.0/24 routing-table=main gateway=ether1 \r\n" +
		"         immediate-gw=ether1 distance=0 scope=10 target-scope=5 \r\n" +
		"         local-address=10.0.2.15%ether1 \r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/ip arp print without-paging</c>.</summary>
	public static string IpArpPrint { get; } =
		"/ip arp print without-paging\r\n" +
		"\rFlags: D - DYNAMIC; C - COMPLETE\r\n" +
		"Columns: ADDRESS, MAC-ADDRESS, INTERFACE, VRF, STATUS\r\n" +
		"#    ADDRESS   MAC-ADDRESS        INTERFACE  VRF   STATUS   \r\n" +
		"0 DC 10.0.2.2  52:55:0A:00:02:02  ether1     main  reachable\r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/ip arp print terse without-paging</c>.</summary>
	public static string IpArpPrintTerse { get; } =
		"/ip arp print terse without-paging\r\n" +
		"\r0 DC address=10.0.2.2 mac-address=52:55:0A:00:02:02 interface=ether1 published=no status=reachable vrf=main\r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/ip neighbor print detail without-paging</c> with no neighbours: nothing is printed.</summary>
	public static string IpNeighborPrintDetailEmpty { get; } =
		"/ip neighbor print detail without-paging\r\n" +
		"\r\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/ip dhcp-server lease print without-paging</c> with no leases: nothing is printed.</summary>
	public static string IpDhcpServerLeasePrintEmpty { get; } =
		"/ip dhcp-server lease print without-paging\r\n" +
		"\r\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/ip firewall filter print all without-paging</c> with no rules: only the flags line is printed.</summary>
	public static string IpFirewallFilterPrintEmpty { get; } =
		"/ip firewall filter print all without-paging\r\n" +
		"\rFlags: X - DISABLED, I - INVALID; D - DYNAMIC \r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/ip firewall nat print all without-paging</c> with no rules: only the flags line is printed.</summary>
	public static string IpFirewallNatPrintEmpty { get; } =
		"/ip firewall nat print all without-paging\r\n" +
		"\rFlags: X - DISABLED, I - INVALID; D - DYNAMIC \r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/snmp community print without-paging</c>.</summary>
	public static string SnmpCommunityPrint { get; } =
		"/snmp community print without-paging\r\n" +
		"\rFlags: * - DEFAULT\r\n" +
		"Columns: NAME, ADDRESSES, SECURITY, READ-ACCESS, WRITE-ACCESS\r\n" +
		"#   NAME    ADDRESSES  SECURITY  READ-ACCESS  WRITE-ACCESS\r\n" +
		"0 * public  ::/0       none      yes          no          \r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/user print without-paging</c>.</summary>
	public static string UserPrint { get; } =
		"/user print without-paging\r\n" +
		"\rFlags: E - EXPIRED\r\n" +
		"Columns: NAME, GROUP, LAST-LOGGED-IN, INACTIVITY-POLICY\r\n" +
		"#   NAME   GROUP  LAST-LOGGED-IN       INACTIVITY-POLICY\r\n" +
		";;; system default user\r\n" +
		"0 E admin  full   2026-10-31 06:21:51  none             \r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/user active print without-paging</c>.</summary>
	public static string UserActivePrint { get; } =
		"/user active print without-paging\r\n" +
		"\rColumns: WHEN, NAME, ADDRESS, VIA\r\n" +
		"# WHEN                 NAME   ADDRESS        VIA\r\n" +
		"0 2026-10-31 06:21:52  admin  192.168.127.1  ssh\r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/log print detail without-paging</c>.</summary>
	public static string LogPrintDetail { get; } =
		"/log print detail without-paging\r\n" +
		"\r time=2026-10-31 06:21:38 topics=system,info message=\"router rebooted\" \r\n" +
		"   extra-info=\"\" \r\n" +
		"\r\n" +
		" time=2026-10-31 06:21:39 topics=interface,info message=\"lo link up\" \r\n" +
		"   extra-info=\"\" \r\n" +
		"\r\n" +
		" time=2026-10-31 06:21:39 topics=interface,info \r\n" +
		"   message=\"ether1 link up (speed 1G, full duplex)\" extra-info=\"\" \r\n" +
		"\r\n" +
		" time=2026-10-31 06:21:44 topics=dhcp,info \r\n" +
		"   message=\"client1 on ether1 got IP address 10.0.2.15\" extra-info=\"\" \r\n" +
		"\r\n" +
		" time=2026-10-31 06:21:51 topics=system,info,account \r\n" +
		"   message=\"user admin logged in from 192.168.127.1 via ssh\" \r\n" +
		"   extra-info=\"app=ssh duser=admin outcome=success src=192.168.127.1 \" \r\n" +
		"\r\n" +
		" time=2026-10-31 06:21:52 topics=system,info,account \r\n" +
		"   message=\"user admin logged out from 192.168.127.1 via ssh\" \r\n" +
		"   extra-info=\"app=ssh duser=admin outcome=success src=192.168.127.1 \" \r\n" +
		"\r\n" +
		" time=2026-10-31 06:21:52 topics=system,info,account \r\n" +
		"   message=\"user admin logged in from 192.168.127.1 via ssh\" \r\n" +
		"   extra-info=\"app=ssh duser=admin outcome=success src=192.168.127.1 \" \r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/ping 127.0.0.1 count=2</c>.</summary>
	public static string Ping { get; } =
		"/ping 127.0.0.1 count=2\r\n" +
		"\r  SEQ HOST                                     SIZE TTL TIME       STATUS      \r\n" +
		"    0 127.0.0.1                                  56  64 6ms305us  \r\n" +
		"    1 127.0.0.1                                  56  64 3ms789us  \r\n" +
		"    sent=2 received=2 packet-loss=0% min-rtt=3ms789us avg-rtt=5ms47us \r\n" +
		"   max-rtt=6ms305us \r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface bridge add name=br-lab</c>: a successful change prints nothing.</summary>
	public static string InterfaceBridgeAdd { get; } =
		"/interface bridge add name=br-lab\r\n" +
		"\r\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface vlan add name=vlan-lab vlan-id=10 interface=br-lab</c>.</summary>
	public static string InterfaceVlanAdd { get; } =
		"/interface vlan add name=vlan-lab vlan-id=10 interface=br-lab\r\n" +
		"\r\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface eoip add name=eoip-lab remote-address=10.99.99.1 tunnel-id=7</c>.</summary>
	public static string InterfaceEoipAdd { get; } =
		"/interface eoip add name=eoip-lab remote-address=10.99.99.1 tunnel\r\n" +
		"-id=7\r\n" +
		"\r\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface print terse without-paging</c> with the bridge, the VLAN and the tunnel added (the VLAN runs, the tunnel does not).</summary>
	public static string InterfacePrintTerseWithLabInterfaces { get; } =
		"/interface print terse without-paging\r\n" +
		"\r0 R name=ether1 default-name=ether1 type=ether mtu=1500 actual-mtu=1500 vrf=main mac-address=52:54:00:12:34:56 last-link-up-time=2026-10-31 06:21:39 link-downs=0\r\n" +
		"1 R name=br-lab type=bridge mtu=auto actual-mtu=1500 l2mtu=65535 vrf=main mac-address=76:8A:82:6D:E0:56 last-link-up-time=2026-10-31 06:23:04 link-downs=0\r\n" +
		"2   name=eoip-lab type=eoip mtu=auto actual-mtu=1458 l2mtu=65535 vrf=main mac-address=FE:7F:CC:87:E2:64 link-downs=0\r\n" +
		"3 R name=lo type=loopback mtu=65536 actual-mtu=65536 vrf=main mac-address=00:00:00:00:00:00 last-link-up-time=2026-10-31 06:21:38 link-downs=0\r\n" +
		"4 R name=vlan-lab type=vlan mtu=1500 actual-mtu=1500 l2mtu=65531 vrf=main mac-address=76:8A:82:6D:E0:56 last-link-up-time=2026-10-31 06:23:05 link-downs=0\r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface print without-paging</c> with the three lab interfaces.</summary>
	public static string InterfacePrintWithLabInterfaces { get; } =
		"/interface print without-paging\r\n" +
		"\rFlags: R - RUNNING\r\n" +
		"Columns: NAME, TYPE, ACTUAL-MTU, L2MTU, MAC-ADDRESS\r\n" +
		"#   NAME      TYPE      ACTUAL-MTU  L2MTU  MAC-ADDRESS      \r\n" +
		"0 R ether1    ether           1500         52:54:00:12:34:56\r\n" +
		"1 R br-lab    bridge          1500  65535  76:8A:82:6D:E0:56\r\n" +
		"2   eoip-lab  eoip            1458  65535  FE:7F:CC:87:E2:64\r\n" +
		"3 R lo        loopback       65536         00:00:00:00:00:00\r\n" +
		"4 R vlan-lab  vlan            1500  65531  76:8A:82:6D:E0:56\r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface bridge print without-paging</c>.</summary>
	public static string InterfaceBridgePrint { get; } =
		"/interface bridge print without-paging\r\n" +
		"\rFlags: Y - MANAGED; D - DYNAMIC; X - DISABLED, R - RUNNING \r\n" +
		" 0   R name=\"br-lab\" mtu=auto actual-mtu=1500 l2mtu=65535 arp=enabled \r\n" +
		"       arp-timeout=auto mac-address=76:8A:82:6D:E0:56 protocol-mode=rstp \r\n" +
		"       fast-forward=yes igmp-snooping=no auto-mac=yes ageing-time=5m \r\n" +
		"       priority=0x8000 max-message-age=20s forward-delay=15s \r\n" +
		"       transmit-hold-count=6 vlan-filtering=no dhcp-snooping=no \r\n" +
		"       dhcpv6-snooping=no ra-guard=no port-cost-mode=long \r\n" +
		"       max-learned-entries=auto mlag-peer-port=none mlag-priority=128 \r\n" +
		"       mlag-heartbeat=5s \r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface disable vlan-lab</c>.</summary>
	public static string InterfaceDisableVlan { get; } =
		"/interface disable vlan-lab\r\n" +
		"\r\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface print terse without-paging</c> after the VLAN was disabled (flag <c>X</c>).</summary>
	public static string InterfacePrintTerseAfterDisable { get; } =
		"/interface print terse without-paging\r\n" +
		"\r0  R name=ether1 default-name=ether1 type=ether mtu=1500 actual-mtu=1500 vrf=main mac-address=52:54:00:12:34:56 last-link-up-time=2026-10-31 06:21:39 link-downs=0\r\n" +
		"1  R name=br-lab type=bridge mtu=auto actual-mtu=1500 l2mtu=65535 vrf=main mac-address=76:8A:82:6D:E0:56 last-link-up-time=2026-10-31 06:23:04 link-downs=0\r\n" +
		"2    name=eoip-lab type=eoip mtu=auto actual-mtu=1458 l2mtu=65535 vrf=main mac-address=FE:7F:CC:87:E2:64 link-downs=0\r\n" +
		"3  R name=lo type=loopback mtu=65536 actual-mtu=65536 vrf=main mac-address=00:00:00:00:00:00 last-link-up-time=2026-10-31 06:21:38 link-downs=0\r\n" +
		"4 X  name=vlan-lab type=vlan mtu=1500 vrf=main mac-address=76:8A:82:6D:E0:56 last-link-down-time=2026-10-31 06:23:09 last-link-up-time=2026-10-31 06:23:05 link-downs=1\r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface print without-paging</c> after the VLAN was disabled.</summary>
	public static string InterfacePrintAfterDisable { get; } =
		"/interface print without-paging\r\n" +
		"\rFlags: X - DISABLED; R - RUNNING\r\n" +
		"Columns: NAME, TYPE, ACTUAL-MTU, L2MTU, MAC-ADDRESS\r\n" +
		"#    NAME      TYPE      ACTUAL-MTU  L2MTU  MAC-ADDRESS      \r\n" +
		"0  R ether1    ether           1500         52:54:00:12:34:56\r\n" +
		"1  R br-lab    bridge          1500  65535  76:8A:82:6D:E0:56\r\n" +
		"2    eoip-lab  eoip            1458  65535  FE:7F:CC:87:E2:64\r\n" +
		"3  R lo        loopback       65536         00:00:00:00:00:00\r\n" +
		"4 X  vlan-lab  vlan                         76:8A:82:6D:E0:56\r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface enable vlan-lab</c>.</summary>
	public static string InterfaceEnableVlan { get; } =
		"/interface enable vlan-lab\r\n" +
		"\r\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface print terse without-paging</c> after the VLAN was enabled again.</summary>
	public static string InterfacePrintTerseAfterEnable { get; } =
		"/interface print terse without-paging\r\n" +
		"\r0 R name=ether1 default-name=ether1 type=ether mtu=1500 actual-mtu=1500 vrf=main mac-address=52:54:00:12:34:56 last-link-up-time=2026-10-31 06:21:39 link-downs=0\r\n" +
		"1 R name=br-lab type=bridge mtu=auto actual-mtu=1500 l2mtu=65535 vrf=main mac-address=76:8A:82:6D:E0:56 last-link-up-time=2026-10-31 06:23:04 link-downs=0\r\n" +
		"2   name=eoip-lab type=eoip mtu=auto actual-mtu=1458 l2mtu=65535 vrf=main mac-address=FE:7F:CC:87:E2:64 link-downs=0\r\n" +
		"3 R name=lo type=loopback mtu=65536 actual-mtu=65536 vrf=main mac-address=00:00:00:00:00:00 last-link-up-time=2026-10-31 06:21:38 link-downs=0\r\n" +
		"4 R name=vlan-lab type=vlan mtu=1500 actual-mtu=1500 l2mtu=65531 vrf=main mac-address=76:8A:82:6D:E0:56 last-link-down-time=2026-10-31 06:23:09 last-link-up-time=2026-10-31 06:23:11 link-downs=1\r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface disable nosuchinterface</c>: an error line, no error code.</summary>
	public static string InterfaceDisableNoSuchItem { get; } =
		"/interface disable nosuchinterface\r\n" +
		"\rno such item\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/bogus</c>: <c>bad command name</c>.</summary>
	public static string BadCommandName { get; } =
		"/bogus\r\n" +
		"\rbad command name bogus (line 1 column 2)\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface print bogus</c>: <c>bad parameter</c>.</summary>
	public static string BadParameter { get; } =
		"/interface print bogus\r\n" +
		"\rbad parameter bogus (line 1 column 23)\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/ip address add address=1.2.3.4</c> without the required interface: the device asks <c>interface: </c> and waits for the value on the same line (there is no command prompt).</summary>
	public static string IpAddressAddMissingArgument { get; } =
		"/ip address add address=1.2.3.4\r\n" +
		"\r\r\r\r\u001b[9999Binterface: ";

	/// <summary>The next input line (<c>/ip address add address=notanaddress interface=ether1</c>) sent while the device waited at <c>interface: </c>: it was taken as the value, and the command ended in <c>Script Error: action cancelled</c>.</summary>
	public static string ScriptErrorActionCancelled { get; } =
		"/ip address add address=notanaddress interface=ether1\r\n" +
		"\rScript Error: action cancelled\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/ip address add address=192.0.2.1/24 interface=br-lab</c>.</summary>
	public static string IpAddressAdd { get; } =
		"/ip address add address=192.0.2.1/24 interface=br-lab\r\n" +
		"\r\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/ip address print without-paging</c> with the lab address.</summary>
	public static string IpAddressPrintWithLabAddress { get; } =
		"/ip address print without-paging\r\n" +
		"\rFlags: D - DYNAMIC\r\n" +
		"Columns: ADDRESS, NETWORK, INTERFACE, VRF\r\n" +
		"#   ADDRESS       NETWORK    INTERFACE  VRF \r\n" +
		"0 D 10.0.2.15/24  10.0.2.0   ether1     main\r\n" +
		"1   192.0.2.1/24  192.0.2.0  br-lab     main\r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/system identity set name=lab1</c>: the prompt shows the new identity at once.</summary>
	public static string IdentitySet { get; } =
		"/system identity set name=lab1\r\n" +
		"\r\r\r\r\u001b[9999B[admin@lab1] > ";

	/// <summary><c>/system identity print</c> after the identity was set.</summary>
	public static string SystemIdentityPrintAfterSet { get; } =
		"/system identity print\r\n" +
		"\r  name: lab1\r\r\n" +
		"\r\r\r\u001b[9999B[admin@lab1] > ";

	/// <summary><c>/ip address export verbose</c> (no addresses at that point).</summary>
	public static string IpAddressExportVerbose { get; } =
		"/ip address export verbose\r\n" +
		"\r# 2026-10-31 06:23:39 by RouterOS 7.23.8\r\n" +
		"# system id = XXXXXXXXXXX\r\n" +
		"#\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/export file=labtest</c>: writes a file on the router and prints nothing.</summary>
	public static string ExportToFile { get; } =
		"/export file=labtest\r\n" +
		"\r\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/file print without-paging</c> after the export.</summary>
	public static string FilePrint { get; } =
		"/file print without-paging\r\n" +
		"\rColumns: NAME, TYPE, SIZE, LAST-MODIFIED\r\n" +
		"# NAME         TYPE       SIZE  LAST-MODIFIED      \r\n" +
		"0 skins        directory        2026-10-31 06:21:35\r\n" +
		"1 labtest.rsc  script      415  2026-10-31 06:23:41\r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary>Output of <c>/ip route print detail</c> up to the pager prompt <c>-- [Q quit|D dump|right]</c> (login <c>admin</c>, 24 x 80).</summary>
	public static string PagedRoutePrintDetail { get; } =
		"/ip route print detail\r[admin@CHR] > /ip route print detail\r\n" +
		"\r\rFlags: D - DYNAMIC; X - DISABLED, I - INACTIVE, A - ACTIVE; \r\n" +
		"\rc - CONNECT, s - STATIC, r - RIP, b - BGP, o - OSPF, i - IS-IS, d - DHCP, v - >\r\n" +
		"\rH - HW-OFFLOADED; + - ECMP \r\n" +
		"\r   DAd   dst-address=0.0.0.0/0 routing-table=main gateway=10.0.2.2 \r\n" +
		"\r         immediate-gw=10.0.2.2%ether1 distance=1 scope=30 target-scope=10 \r\n" +
		"\r         vrf-interface=ether1 \r\n" +
		"\r\r\n" +
		"\r   DAc   dst-address=10.0.2.0/24 routing-table=main gateway=ether1 \r\n" +
		"\r         immediate-gw=ether1 distance=0 scope=10 target-scope=5 \r\n" +
		"\r         local-address=10.0.2.15%ether1 \r\n" +
		"-- [Q quit|D dump|right]\r";

	/// <summary>Reply to <c>q</c> at the pager prompt.</summary>
	public static string PagedRoutePrintDetailAfterQ { get; } =
		"\r\n" +
		"\r\r\r\r[admin@CHR] >                                                                  \r[admin@CHR] > ";

	/// <summary>Output of <c>/export</c> up to the pager prompt (login <c>admin</c>, 24 x 80).</summary>
	public static string PagedExportToPagerPrompt { get; } =
		"/export\r[admin@CHR] > /export\r\n" +
		"\r# 2026-10-31 06:24:29 by RouterOS 7.23.8\r\n" +
		"# system id = XXXXXXXXXXX\r\n" +
		"#\r\n" +
		"/interface ethernet\r\n" +
		"set [ find default-name=ether1 ] disable-running-check=no\r\n" +
		"/ip dhcp-client\r\n" +
		"add interface=ether1 name=client1\r\n" +
		"\r\r\r\r[admin@CHR] >                                                                  \r[admin@CHR] > ";

	/// <summary>Reply to <c>q</c> at the pager prompt of the export.</summary>
	public static string PagedExportAfterQ { get; } = "q";

	/// <summary><c>/system identity print</c> sent after the previous reply to <c>q</c>: the <c>q</c> reached the command line and the next input was rejected.</summary>
	public static string IdentityPrintAfterQAtPrompt { get; } =
		"/system identity print\r[admin@CHR] > q/system identity print\r\n" +
		"\rexpected end of command (line 1 column 2)\r\n" +
		"\r\r\r\r[admin@CHR] >                                                                  \r[admin@CHR] > ";

	/// <summary><c>/interface print</c> with paging allowed in a 500-line terminal (login <c>admin+ct200w500h</c>).</summary>
	public static string InterfacePrintTall { get; } =
		"/interface print\r\n" +
		"\rFlags: R - RUNNING\r\n" +
		"Columns: NAME, TYPE, ACTUAL-MTU, MAC-ADDRESS\r\n" +
		"#   NAME    TYPE      ACTUAL-MTU  MAC-ADDRESS      \r\n" +
		"0 R ether1  ether           1500  52:54:00:12:34:56\r\n" +
		"1 R lo      loopback       65536  00:00:00:00:00:00\r\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/export</c>.</summary>
	public static string Export { get; } =
		"/export\r\n" +
		"\r# 2026-10-31 06:25:31 by RouterOS 7.23.8\r\n" +
		"# system id = XXXXXXXXXXX\r\n" +
		"#\r\n" +
		"/interface ethernet\r\n" +
		"set [ find default-name=ether1 ] disable-running-check=no\r\n" +
		"/ip dhcp-client\r\n" +
		"add interface=ether1 name=client1\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/export terse</c>.</summary>
	public static string ExportTerse { get; } =
		"/export terse\r\n" +
		"\r# 2026-10-31 06:25:33 by RouterOS 7.23.8\r\n" +
		"# system id = XXXXXXXXXXX\r\n" +
		"#\r\n" +
		"/interface ethernet set [ find default-name=ether1 ] disable-running-check=no\r\n" +
		"/ip dhcp-client add interface=ether1 name=client1\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary>First 40 lines of <c>/export verbose</c> (the complete output is about 18 KB of defaults and is not stored).</summary>
	public static string ExportVerboseHead { get; } =
		"/export verbose\r\n" +
		"\r# 2026-10-31 06:25:35 by RouterOS 7.23.8\r\n" +
		"# system id = XXXXXXXXXXX\r\n" +
		"#\r\n" +
		"/interface ethernet\r\n" +
		"set [ find default-name=ether1 ] advertise=10M-baseT-half,10M-baseT-full,100M-baseT-half,100M-baseT-full,1G-baseT-full arp=enabled arp-timeout=auto auto-negotiation=yes cable-settings=default \\\r\n" +
		"    disable-running-check=no disabled=no loop-protect=default loop-protect-disable-time=5m loop-protect-send-interval=5s mac-address=52:54:00:12:34:56 mtu=1500 name=ether1 orig-mac-address=\\\r\n" +
		"    52:54:00:12:34:56 rx-flow-control=off tx-flow-control=off\r\n" +
		"/interface list\r\n" +
		"set [ find name=all ] comment=\"contains all interfaces\" exclude=\"\" include=\"\" name=all\r\n" +
		"set [ find name=none ] comment=\"contains no interfaces\" exclude=\"\" include=\"\" name=none\r\n" +
		"set [ find name=dynamic ] comment=\"contains dynamic interfaces\" exclude=\"\" include=\"\" name=dynamic\r\n" +
		"set [ find name=static ] comment=\"contains static interfaces\" exclude=\"\" include=\"\" name=static\r\n" +
		"/interface lte apn\r\n" +
		"set [ find default=yes ] add-default-route=yes apn=internet authentication=none default-route-distance=2 ip-type=auto name=default use-network-apn=yes use-peer-dns=yes\r\n" +
		"/interface macsec profile\r\n" +
		"set [ find default-name=default ] ciphers=aes-gcm-128 name=default server-priority=10\r\n" +
		"/ip dhcp-client option\r\n" +
		"set clientid_duid code=61 name=clientid_duid value=\"0xff\\$(CLIENT_DUID)\"\r\n" +
		"set clientid code=61 name=clientid value=\"0x01\\$(CLIENT_MAC)\"\r\n" +
		"set hostname code=12 name=hostname value=\"\\$(HOSTNAME)\"\r\n" +
		"/ip hotspot profile\r\n" +
		"set [ find default=yes ] dns-name=\"\" hotspot-address=0.0.0.0 html-directory=hotspot html-directory-override=\"\" http-cookie-lifetime=3d http-proxy=0.0.0.0:0 install-hotspot-queue=no login-by=\\\r\n" +
		"    cookie,http-chap name=default smtp-server=0.0.0.0 split-user-domain=no use-radius=no\r\n" +
		"/ip hotspot user profile\r\n" +
		"set [ find default=yes ] add-mac-cookie=yes address-list=\"\" idle-timeout=none !insert-queue-before keepalive-timeout=2m mac-cookie-timeout=3d name=default !parent-queue !queue-type shared-users=1 \\\r\n" +
		"    status-autorefresh=1m transparent-proxy=no\r\n" +
		"/ip ipsec mode-config\r\n" +
		"set [ find default=yes ] name=request-only responder=no use-responder-dns=exclusively\r\n" +
		"/ip ipsec policy group\r\n" +
		"set [ find default=yes ] name=default\r\n" +
		"/ip ipsec profile\r\n" +
		"set [ find default=yes ] dh-group=modp2048,modp1024 dpd-interval=8s dpd-maximum-failures=4 enc-algorithm=aes-128,3des hash-algorithm=sha1 lifetime=1d name=default nat-traversal=yes ppk=no \\\r\n" +
		"    proposal-check=obey\r\n" +
		"/ip ipsec proposal\r\n" +
		"set [ find default=yes ] auth-algorithms=sha1 disabled=no enc-algorithms=aes-256-cbc,aes-192-cbc,aes-128-cbc lifetime=30m name=default pfs-group=modp1024\r\n" +
		"/ip smb users\r\n" +
		"set [ find default=yes ] disabled=no name=guest read-only=yes\r\n" +
		"/ipv6 dhcp-relay option\r\n" +
		"set client_mac code=79 name=client_mac only-if-mac-available=yes value=\"0x0001\\$(CLIENT_MAC)\"\r\n";

	/// <summary><c>/export show-sensitive</c>.</summary>
	public static string ExportShowSensitive { get; } =
		"/export show-sensitive\r\n" +
		"\r# 2026-10-31 06:25:38 by RouterOS 7.23.8\r\n" +
		"# system id = XXXXXXXXXXX\r\n" +
		"#\r\n" +
		"/interface ethernet\r\n" +
		"set [ find default-name=ether1 ] disable-running-check=no\r\n" +
		"/ip dhcp-client\r\n" +
		"add interface=ether1 name=client1\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/export hide-sensitive</c>.</summary>
	public static string ExportHideSensitive { get; } =
		"/export hide-sensitive\r\n" +
		"\r# 2026-10-31 06:25:39 by RouterOS 7.23.8\r\n" +
		"# system id = XXXXXXXXXXX\r\n" +
		"#\r\n" +
		"/interface ethernet\r\n" +
		"set [ find default-name=ether1 ] disable-running-check=no\r\n" +
		"/ip dhcp-client\r\n" +
		"add interface=ether1 name=client1\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/export compact</c>.</summary>
	public static string ExportCompact { get; } =
		"/export compact\r\n" +
		"\r# 2026-10-31 06:25:41 by RouterOS 7.23.8\r\n" +
		"# system id = XXXXXXXXXXX\r\n" +
		"#\r\n" +
		"/interface ethernet\r\n" +
		"set [ find default-name=ether1 ] disable-running-check=no\r\n" +
		"/ip dhcp-client\r\n" +
		"add interface=ether1 name=client1\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary>Ctrl-X (<c>0x18</c>) sent at the prompt: the router takes a Safe Mode session and the prompt carries <c>&lt;SAFE&gt;</c>.</summary>
	public static string SafeModeEnter { get; } =
		"\r\n" +
		"Taking Safe Mode session... Success!\r\n" +
		"\r\u001b[9999B\r\r\r\r\u001b[9999B[admin@CHR] <SAFE> \u001b[c";

	/// <summary><c>/system identity print</c> in Safe Mode.</summary>
	public static string SafeModeIdentityPrint { get; } =
		"/system identity print\r\n" +
		"\r  name: CHR\r\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] <SAFE> ";

	/// <summary>Ctrl-X sent again: the router releases Safe Mode and the normal prompt returns.</summary>
	public static string SafeModeLeave { get; } =
		"\r\n" +
		"Releasing Safe Mode... Success!\r\n" +
		"\r\u001b[9999B\r\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary>Standard output of <c>/system resource print</c> run as an SSH exec request without a terminal (exit status 0, also for a failed command; standard error is empty).</summary>
	public static string ExecSystemResourcePrint { get; } =
		"                   uptime: 5m23s                                     \r\n" +
		"                  version: 7.23.8 (long-term)                        \r\n" +
		"               build-time: 2026-10-08 09:46:16                       \r\n" +
		"         factory-software: 7.1                                       \r\n" +
		"              free-memory: 295.1MiB                                  \r\n" +
		"             total-memory: 512.0MiB                                  \r\n" +
		"                      cpu: QEMU                                      \r\n" +
		"                cpu-count: 4                                         \r\n" +
		"            cpu-frequency: 4008MHz                                   \r\n" +
		"                 cpu-load: 3%                                        \r\n" +
		"           free-hdd-space: 69.2MiB                                   \r\n" +
		"          total-hdd-space: 89.2MiB                                   \r\n" +
		"  write-sect-since-reboot: 2312                                      \r\n" +
		"         write-sect-total: 2312                                      \r\n" +
		"        architecture-name: x86_64                                    \r\n" +
		"               board-name: CHR QEMU Standard PC (i440FX + PIIX, 1996)\r\n" +
		"                 platform: MikroTik                                  \r\n" +
		"\r\n";

	/// <summary>Standard output of <c>/system identity print</c> run as an SSH exec request without a terminal (exit status 0, also for a failed command; standard error is empty).</summary>
	public static string ExecSystemIdentityPrint { get; } =
		"  name: CHR\r\n" +
		"\r\n";

	/// <summary>Standard output of <c>/interface print terse without-paging</c> run as an SSH exec request without a terminal (exit status 0, also for a failed command; standard error is empty).</summary>
	public static string ExecInterfacePrintTerse { get; } =
		"0 R name=ether1 default-name=ether1 type=ether mtu=1500 actual-mtu=1500 vrf=main mac-address=52:54:00:12:34:56 last-link-up-time=2026-10-31 06:21:39 link-downs=0\r\n" +
		"1 R name=lo type=loopback mtu=65536 actual-mtu=65536 vrf=main mac-address=00:00:00:00:00:00 last-link-up-time=2026-10-31 06:21:38 link-downs=0\r\n" +
		"\r\n";

	/// <summary>Standard output of <c>/export</c> run as an SSH exec request without a terminal (exit status 0, also for a failed command; standard error is empty).</summary>
	public static string ExecExport { get; } =
		"# 2026-10-31 06:26:53 by RouterOS 7.23.8\r\n" +
		"# system id = XXXXXXXXXXX\r\n" +
		"#\r\n" +
		"/interface ethernet\r\n" +
		"set [ find default-name=ether1 ] disable-running-check=no\r\n" +
		"/ip dhcp-client\r\n" +
		"add interface=ether1 name=client1\r\n";

	/// <summary>Standard output of <c>/bogus</c> run as an SSH exec request without a terminal (exit status 0, also for a failed command; standard error is empty).</summary>
	public static string ExecBadCommandName { get; } = "bad command name bogus (line 1 column 2)\n";

	/// <summary>Banner of the first interactive login with a password set (login <c>admin+ct512w1000h</c>, 1000 x 511 <c>vt100</c> pty), ending at the licence question; the input line sent next was <c>n</c> and Enter.</summary>
	public static string SizedFirstLoginBanner { get; } =
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"\n" +
		"  MMM      MMM       KKK                          TTTTTTTTTTT      KKK\r\n" +
		"  MMMM    MMMM       KKK                          TTTTTTTTTTT      KKK\r\n" +
		"  MMM MMMM MMM  III  KKK  KKK  RRRRRR     OOOOOO      TTT     III  KKK  KKK\r\n" +
		"  MMM  MM  MMM  III  KKKKK     RRR  RRR  OOO  OOO     TTT     III  KKKKK\r\n" +
		"  MMM      MMM  III  KKK KKK   RRRRRR    OOO  OOO     TTT     III  KKK KKK\r\n" +
		"  MMM      MMM  III  KKK  KKK  RRR  RRR   OOOOOO      TTT     III  KKK  KKK\r\n" +
		"\n" +
		"  MikroTik RouterOS 7.23.8 (c) 1999-2026       https://www.mikrotik.com/\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\n" +
		"Do you want to see the software license? [Y/n]: ";

	/// <summary>Reply to the licence answer when a password is set: the F1 hint and the first command prompt; there is no password-change prompt.</summary>
	public static string SizedFirstLoginAfterLicenceAnswer { get; } =
		"n\r\n" +
		"\n" +
		"Press F1 for help\r\n" +
		"\r\u001b[9999B\r\u001b[9999B\r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/system resource print</c> at the sized login.</summary>
	public static string SizedSystemResourcePrint { get; } =
		"/system resource print\r\n" +
		"\r                   uptime: 1m4s                                      \r\n" +
		"                  version: 7.23.8 (long-term)                        \r\n" +
		"               build-time: 2026-10-08 09:46:16                       \r\n" +
		"         factory-software: 7.1                                       \r\n" +
		"              free-memory: 304.2MiB                                  \r\n" +
		"             total-memory: 512.0MiB                                  \r\n" +
		"                      cpu: QEMU                                      \r\n" +
		"                cpu-count: 4                                         \r\n" +
		"            cpu-frequency: 4008MHz                                   \r\n" +
		"                 cpu-load: 0%                                        \r\n" +
		"           free-hdd-space: 69.2MiB                                   \r\n" +
		"          total-hdd-space: 89.2MiB                                   \r\n" +
		"  write-sect-since-reboot: 1312                                      \r\n" +
		"         write-sect-total: 1312                                      \r\n" +
		"        architecture-name: x86_64                                    \r\n" +
		"               board-name: CHR QEMU Standard PC (i440FX + PIIX, 1996)\r\n" +
		"                 platform: MikroTik                                  \r\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/system resource print without-paging</c>: accepted, same output as without the option.</summary>
	public static string SizedSystemResourcePrintWithoutPaging { get; } =
		"/system resource print without-paging\r\n" +
		"\r                   uptime: 1m5s                                      \r\n" +
		"                  version: 7.23.8 (long-term)                        \r\n" +
		"               build-time: 2026-10-08 09:46:16                       \r\n" +
		"         factory-software: 7.1                                       \r\n" +
		"              free-memory: 304.2MiB                                  \r\n" +
		"             total-memory: 512.0MiB                                  \r\n" +
		"                      cpu: QEMU                                      \r\n" +
		"                cpu-count: 4                                         \r\n" +
		"            cpu-frequency: 4008MHz                                   \r\n" +
		"                 cpu-load: 0%                                        \r\n" +
		"           free-hdd-space: 69.2MiB                                   \r\n" +
		"          total-hdd-space: 89.2MiB                                   \r\n" +
		"  write-sect-since-reboot: 1312                                      \r\n" +
		"         write-sect-total: 1312                                      \r\n" +
		"        architecture-name: x86_64                                    \r\n" +
		"               board-name: CHR QEMU Standard PC (i440FX + PIIX, 1996)\r\n" +
		"                 platform: MikroTik                                  \r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/system identity print</c> at the sized login.</summary>
	public static string SizedSystemIdentityPrint { get; } =
		"/system identity print\r\n" +
		"\r  name: CHR\r\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface print terse without-paging</c> on the fresh router.</summary>
	public static string SizedInterfacePrintTerse { get; } =
		"/interface print terse without-paging\r\n" +
		"\r0 R name=ether1 default-name=ether1 type=ether mtu=1500 actual-mtu=1500 vrf=main mac-address=52:54:00:12:34:56 last-link-up-time=2026-10-31 08:33:34 link-downs=0\r\n" +
		"1 R name=lo type=loopback mtu=65536 actual-mtu=65536 vrf=main mac-address=00:00:00:00:00:00 last-link-up-time=2026-10-31 08:33:33 link-downs=0\r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface print terse without-paging where name=ether1</c>: the one line of the interface.</summary>
	public static string SizedInterfacePrintTerseWhereEther1 { get; } =
		"/interface print terse without-paging where name=ether1\r\n" +
		"\r0 R name=ether1 default-name=ether1 type=ether mtu=1500 actual-mtu=1500 vrf=main mac-address=52:54:00:12:34:56 last-link-up-time=2026-10-31 08:33:34 link-downs=0\r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface print terse without-paging where name=nosuch</c>: no line and no error, only the blank line and the prompt.</summary>
	public static string SizedInterfacePrintTerseWhereNoSuchItem { get; } =
		"/interface print terse without-paging where name=nosuch\r\n" +
		"\r\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface bridge add name=br-lab</c> at the sized login.</summary>
	public static string SizedInterfaceBridgeAdd { get; } =
		"/interface bridge add name=br-lab\r\n" +
		"\r\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface vlan add name=vlan-lab vlan-id=10 interface=br-lab</c> at the sized login.</summary>
	public static string SizedInterfaceVlanAdd { get; } =
		"/interface vlan add name=vlan-lab vlan-id=10 interface=br-lab\r\n" +
		"\r\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface eoip add name=eoip-lab remote-address=10.99.99.1 tunnel-id=7</c>: the echo is not wrapped at 511 columns.</summary>
	public static string SizedInterfaceEoipAdd { get; } =
		"/interface eoip add name=eoip-lab remote-address=10.99.99.1 tunnel-id=7\r\n" +
		"\r\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface print terse without-paging</c> with the bridge, the VLAN and the tunnel added.</summary>
	public static string SizedInterfacePrintTerseWithLabInterfaces { get; } =
		"/interface print terse without-paging\r\n" +
		"\r0 R name=ether1 default-name=ether1 type=ether mtu=1500 actual-mtu=1500 vrf=main mac-address=52:54:00:12:34:56 last-link-up-time=2026-10-31 08:33:34 link-downs=0\r\n" +
		"1 R name=br-lab type=bridge mtu=auto actual-mtu=1500 l2mtu=65535 vrf=main mac-address=46:22:F9:99:F6:81 last-link-up-time=2026-10-31 08:34:31 link-downs=0\r\n" +
		"2   name=eoip-lab type=eoip mtu=auto actual-mtu=1458 l2mtu=65535 vrf=main mac-address=FE:49:A5:FE:A4:B0 link-downs=0\r\n" +
		"3 R name=lo type=loopback mtu=65536 actual-mtu=65536 vrf=main mac-address=00:00:00:00:00:00 last-link-up-time=2026-10-31 08:33:33 link-downs=0\r\n" +
		"4 R name=vlan-lab type=vlan mtu=1500 actual-mtu=1500 l2mtu=65531 vrf=main mac-address=46:22:F9:99:F6:81 last-link-up-time=2026-10-31 08:34:32 link-downs=0\r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface print terse without-paging where name=vlan-lab</c> while the VLAN runs (flag <c>R</c>).</summary>
	public static string SizedInterfacePrintTerseWhereVlan { get; } =
		"/interface print terse without-paging where name=vlan-lab\r\n" +
		"\r4 R name=vlan-lab type=vlan mtu=1500 actual-mtu=1500 l2mtu=65531 vrf=main mac-address=46:22:F9:99:F6:81 last-link-up-time=2026-10-31 08:34:32 link-downs=0\r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface print terse without-paging where name=eoip-lab</c>: the tunnel does not run (no <c>R</c> flag, no link-up time).</summary>
	public static string SizedInterfacePrintTerseWhereEoip { get; } =
		"/interface print terse without-paging where name=eoip-lab\r\n" +
		"\r2 name=eoip-lab type=eoip mtu=auto actual-mtu=1458 l2mtu=65535 vrf=main mac-address=FE:49:A5:FE:A4:B0 link-downs=0\r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface disable vlan-lab</c> at the sized login.</summary>
	public static string SizedInterfaceDisableVlan { get; } =
		"/interface disable vlan-lab\r\n" +
		"\r\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface print terse without-paging where name=vlan-lab</c> after the VLAN was disabled (flag <c>X</c>).</summary>
	public static string SizedInterfacePrintTerseWhereVlanDisabled { get; } =
		"/interface print terse without-paging where name=vlan-lab\r\n" +
		"\r4 X name=vlan-lab type=vlan mtu=1500 vrf=main mac-address=46:22:F9:99:F6:81 last-link-down-time=2026-10-31 08:34:36 last-link-up-time=2026-10-31 08:34:32 link-downs=1\r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface print without-paging where name=vlan-lab</c> after the VLAN was disabled (table form, flag <c>X</c>).</summary>
	public static string SizedInterfacePrintWhereVlanDisabled { get; } =
		"/interface print without-paging where name=vlan-lab\r\n" +
		"\rFlags: X - DISABLED\r\n" +
		"Columns: NAME, TYPE, MAC-ADDRESS\r\n" +
		"#   NAME      TYPE  MAC-ADDRESS      \r\n" +
		"4 X vlan-lab  vlan  46:22:F9:99:F6:81\r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface enable vlan-lab</c> at the sized login.</summary>
	public static string SizedInterfaceEnableVlan { get; } =
		"/interface enable vlan-lab\r\n" +
		"\r\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface print terse without-paging where name=vlan-lab</c> after the VLAN was enabled again.</summary>
	public static string SizedInterfacePrintTerseWhereVlanEnabled { get; } =
		"/interface print terse without-paging where name=vlan-lab\r\n" +
		"\r4 R name=vlan-lab type=vlan mtu=1500 actual-mtu=1500 l2mtu=65531 vrf=main mac-address=46:22:F9:99:F6:81 last-link-down-time=2026-10-31 08:34:36 last-link-up-time=2026-10-31 08:34:38 link-downs=1\r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface enable nosuch</c>: <c>no such item</c>.</summary>
	public static string SizedInterfaceEnableNoSuchItem { get; } =
		"/interface enable nosuch\r\n" +
		"\rno such item\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface disable nosuch</c>: <c>no such item</c>.</summary>
	public static string SizedInterfaceDisableNoSuchItem { get; } =
		"/interface disable nosuch\r\n" +
		"\rno such item\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary>Adding a bridge whose name is taken: a <c>failure:</c> line.</summary>
	public static string SizedFailureAlreadyHave { get; } =
		"/interface bridge add name=br-lab\r\n" +
		"\rfailure: already have interface with name br-lab\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/interface vlan add</c> naming an interface that does not exist: <c>input does not match any value of interface</c>.</summary>
	public static string SizedInputDoesNotMatchVlan { get; } =
		"/interface vlan add name=v2 vlan-id=11 interface=nosuch\r\n" +
		"\rinput does not match any value of interface\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/ip address add</c> naming an interface that does not exist: <c>input does not match any value of interface</c>.</summary>
	public static string SizedInputDoesNotMatchAddress { get; } =
		"/ip address add address=192.0.2.9/24 interface=nosuch\r\n" +
		"\rinput does not match any value of interface\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/ip address add address=300.1.1.1/24 interface=br-lab</c>: <c>invalid value for argument address</c>.</summary>
	public static string SizedInvalidValueForArgument { get; } =
		"/ip address add address=300.1.1.1/24 interface=br-lab\r\n" +
		"\rinvalid value for argument address\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/system identity set name="my router"</c>: the prompt shows the name with its space.</summary>
	public static string SizedIdentitySetWithSpace { get; } =
		"/system identity set name=\"my router\"\r\n" +
		"\r\r\r\r\u001b[9999B[admin@my router] > ";

	/// <summary><c>/system identity print</c> with an identity that contains a space.</summary>
	public static string SizedIdentityPrintWithSpace { get; } =
		"/system identity print\r\n" +
		"\r  name: my router\r\r\n" +
		"\r\r\r\u001b[9999B[admin@my router] > ";

	/// <summary><c>/system identity set name=CHR</c> at the sized login.</summary>
	public static string SizedIdentitySetBack { get; } =
		"/system identity set name=CHR\r\n" +
		"\r\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/ip address add address=1.2.3.4</c>: the device asks <c>interface: </c> and prints no command prompt.</summary>
	public static string SizedMissingArgumentQuestion { get; } =
		"/ip address add address=1.2.3.4\r\n" +
		"\r\r\r\r\u001b[9999Binterface: ";

	/// <summary>Reply to Ctrl-C (<c>0x03</c>) at the argument question: <c>Script Error: action cancelled</c> and the command prompt.</summary>
	public static string SizedCtrlCAtTheQuestion { get; } =
		"\r\n" +
		"\rScript Error: action cancelled\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/system identity print</c> after the cancelled question: the session is back at the command line.</summary>
	public static string SizedIdentityPrintAfterCtrlC { get; } =
		"/system identity print\r\n" +
		"\r  name: CHR\r\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary>Reply to a bare Enter at the argument question: also <c>Script Error: action cancelled</c> and the command prompt.</summary>
	public static string SizedEnterAtTheQuestion { get; } =
		"\r\n" +
		"\rScript Error: action cancelled\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary>Reply to Ctrl-C sent at the command prompt: a new prompt line.</summary>
	public static string SizedCtrlCAtThePrompt { get; } =
		"\r\n" +
		"\r\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/ip route print detail</c> at the sized login: no pager.</summary>
	public static string SizedIpRoutePrintDetail { get; } =
		"/ip route print detail\r\n" +
		"\rFlags: D - DYNAMIC; X - DISABLED, I - INACTIVE, A - ACTIVE; c - CONNECT, s - STATIC, r - RIP, b - BGP, o - OSPF, i - IS-IS, d - DHCP, v - VPN, m - MODEM, y - BGP-MPLS-VPN; H - HW-OFFLOADED; + - ECMP \r\n" +
		"   DAd   dst-address=0.0.0.0/0 routing-table=main gateway=10.0.2.2 immediate-gw=10.0.2.2%ether1 distance=1 scope=30 target-scope=10 vrf-interface=ether1 \r\n" +
		"\r\n" +
		"   DAc   dst-address=10.0.2.0/24 routing-table=main gateway=ether1 immediate-gw=ether1 distance=0 scope=10 target-scope=5 local-address=10.0.2.15%ether1 \r\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/ip firewall filter print</c> at the sized login: no pager.</summary>
	public static string SizedIpFirewallFilterPrint { get; } =
		"/ip firewall filter print\r\n" +
		"\rFlags: X - DISABLED, I - INVALID; D - DYNAMIC \r\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/export</c> at the sized login.</summary>
	public static string SizedExport { get; } =
		"/export\r\n" +
		"\r# 2026-10-31 08:35:01 by RouterOS 7.23.8\r\n" +
		"# system id = XXXXXXXXXXX\r\n" +
		"#\r\n" +
		"/interface bridge\r\n" +
		"add name=br-lab\r\n" +
		"/interface ethernet\r\n" +
		"set [ find default-name=ether1 ] disable-running-check=no\r\n" +
		"/interface eoip\r\n" +
		"add mac-address=FE:49:A5:FE:A4:B0 name=eoip-lab remote-address=10.99.99.1 tunnel-id=7\r\n" +
		"/interface vlan\r\n" +
		"add interface=br-lab name=vlan-lab vlan-id=10\r\n" +
		"/ip dhcp-client\r\n" +
		"add interface=ether1 name=client1\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary><c>/log print</c> at the sized login.</summary>
	public static string SizedLogPrint { get; } =
		"/log print\r\n" +
		"\r 2026-10-31 08:33:33 system,info router rebooted\r\n" +
		" 2026-10-31 08:33:33 interface,info lo link up\r\n" +
		" 2026-10-31 08:33:34 interface,info ether1 link up (speed 1G, full duplex)\r\n" +
		" 2026-10-31 08:33:39 dhcp,info client1 on ether1 got IP address 10.0.2.15\r\n" +
		" 2026-10-31 08:33:46 system,info,account user admin logged in from 192.168.127.1 via ssh\r\n" +
		" 2026-10-31 08:33:46 system,info,account user admin logged out from 192.168.127.1 via ssh\r\n" +
		" 2026-10-31 08:33:46 system,info,account user admin logged in from 192.168.127.1 via ssh\r\n" +
		" 2026-10-31 08:33:47 system,info,account user admin logged out from 192.168.127.1 via ssh\r\n" +
		" 2026-10-31 08:33:47 system,info user admin changed by ssh-cmd:admin@192.168.127.1/action:0 ()\r\n" +
		" 2026-10-31 08:33:47 system,info,account user admin logged in from 192.168.127.1 via ssh\r\n" +
		" 2026-10-31 08:34:31 bridge,info \"br-lab\" mac address changed to 46:22:F9:99:F6:81\r\n" +
		" 2026-10-31 08:34:32 system,info device added by ssh:admin+ct512w1000h@192.168.127.1 (*3 = /interface bridge add name=br-lab)\r\n" +
		" 2026-10-31 08:34:32 interface,info vlan-lab link up\r\n" +
		" 2026-10-31 08:34:32 system,info device added by ssh:admin+ct512w1000h@192.168.127.1 (*4 = /interface vlan add interface=br-lab name=vlan-lab vlan-id=10)\r\n" +
		" 2026-10-31 08:34:33 system,info device added by ssh:admin+ct512w1000h@192.168.127.1 (*5 = /interface eoip add name=eoip-lab remote-address=10.99.99.1 tunnel-id=7)\r\n" +
		" 2026-10-31 08:34:36 system,info device changed by ssh:admin+ct512w1000h@192.168.127.1/action:0 (/interface set vlan-lab disabled=yes)\r\n" +
		" 2026-10-31 08:34:38 system,info device changed by ssh:admin+ct512w1000h@192.168.127.1/action:1 (/interface set vlan-lab disabled=no)\r\n" +
		" 2026-10-31 08:34:43 system,info system identity changed by ssh:admin+ct512w1000h@192.168.127.1 (/system identity set name=\"my router\")\r\n" +
		" 2026-10-31 08:34:44 system,info system identity changed by ssh:admin+ct512w1000h@192.168.127.1 (/system identity set name=CHR)\r\n" +
		"\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";

	/// <summary>Tail of the banner of a login without options (login <c>admin</c>, 1000 x 511 <c>vt100</c> pty, password set): the prompt is drawn, padded with spaces, and drawn again.</summary>
	public static string DefaultLoginWideBannerTail { get; } =
		" TTT     III  KKK KKK\r\n" +
		"  MMM      MMM  III  KKK  KKK  RRR  RRR   OOOOOO      TTT     III  KKK  KKK\r\n" +
		"\n" +
		"  MikroTik RouterOS 7.23.8 (c) 1999-2026       https://www.mikrotik.com/\r\n" +
		"\r\n" +
		"\r\n" +
		"Press F1 for help\r\n" +
		"\r\n" +
		"\r\n" +
		"\r\r\r\r[admin@CHR] >                                                                  \r[admin@CHR] > ";

	/// <summary><c>/system identity print</c> at the login without options: the typed line is echoed twice, around the prompt redraw.</summary>
	public static string DefaultLoginWideIdentityPrint { get; } =
		"/system identity print\r[admin@CHR] > /system identity print\r\n" +
		"\r  name: CHR\r\r\n" +
		"\r\r\r\r[admin@CHR] >                                                                  \r[admin@CHR] > ";

	/// <summary><c>/interface print terse without-paging</c> at the login without options.</summary>
	public static string DefaultLoginWideInterfacePrintTerse { get; } =
		"/interface print terse without-paging\r[admin@CHR] > /interface print terse without-paging\r\n" +
		"\r0 R name=ether1 default-name=ether1 type=ether mtu=1500 actual-mtu=1500 vrf=main \r\n" +
		"mac-address=52:54:00:12:34:56 last-link-up-time=2026-10-31 08:33:34 link-downs=0\r\n" +
		"\r\n" +
		"1 R name=br-lab type=bridge mtu=auto actual-mtu=1500 l2mtu=65535 vrf=main mac-add\r\n" +
		"ress=46:22:F9:99:F6:81 last-link-up-time=2026-10-31 08:34:31 link-downs=0\r\n" +
		"2   name=eoip-lab type=eoip mtu=auto actual-mtu=1458 l2mtu=65535 vrf=main mac-add\r\n" +
		"ress=FE:49:A5:FE:A4:B0 link-downs=0\r\n" +
		"3 R name=lo type=loopback mtu=65536 actual-mtu=65536 vrf=main mac-address=00:00:0\r\n" +
		"0:00:00:00 last-link-up-time=2026-10-31 08:33:33 link-downs=0\r\n" +
		"4 R name=vlan-lab type=vlan mtu=1500 actual-mtu=1500 l2mtu=65531 vrf=main mac-add\r\n" +
		"ress=46:22:F9:99:F6:81 last-link-down-time=2026-10-31 08:34:36 last-link-up-time\r\n" +
		"=2026-10-31 08:34:38 link-downs=1\r\n" +
		"\r\n" +
		"\r\r\r\r[admin@CHR] >                                                                  \r[admin@CHR] > ";

	/// <summary><c>/interface disable vlan-lab</c> at the login without options.</summary>
	public static string DefaultLoginWideInterfaceDisable { get; } =
		"/interface disable vlan-lab\r[admin@CHR] > /interface disable vlan-lab\r\n" +
		"\r\r\r\r\r[admin@CHR] >                                                                  \r[admin@CHR] > ";

	/// <summary>Ctrl-X with a password set: <c>Taking Safe Mode session... Success!</c> and the <c>&lt;SAFE&gt;</c> prompt.</summary>
	public static string SizedSafeModeEnter { get; } =
		"\r\n" +
		"Taking Safe Mode session... Success!\r\n" +
		"\r\u001b[9999B\r\r\r\r\u001b[9999B[admin@CHR] <SAFE> \u001b[c";

	/// <summary><c>/interface disable vlan-lab</c> in Safe Mode.</summary>
	public static string SizedSafeModeInterfaceDisable { get; } =
		"/interface disable vlan-lab\r\n" +
		"\r\r\r\r\u001b[9999B[admin@CHR] <SAFE> ";

	/// <summary>Ctrl-X again: <c>Releasing Safe Mode... Success!</c> and the normal prompt.</summary>
	public static string SizedSafeModeLeave { get; } =
		"\r\n" +
		"Releasing Safe Mode... Success!\r\n" +
		"\r\u001b[9999B\r\r\r\r\u001b[9999B[admin@CHR] > ";
}
