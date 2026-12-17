// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

internal static partial class MikroTikCaptures
{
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

	/// <summary><c>/interface print</c> with paging allowed in a 500-line terminal (login <c>admin+ct200w500h</c>).</summary>
	public static string InterfacePrintTall { get; } =
		"/interface print\r\n" +
		"\rFlags: R - RUNNING\r\n" +
		"Columns: NAME, TYPE, ACTUAL-MTU, MAC-ADDRESS\r\n" +
		"#   NAME    TYPE      ACTUAL-MTU  MAC-ADDRESS      \r\n" +
		"0 R ether1  ether           1500  52:54:00:12:34:56\r\n" +
		"1 R lo      loopback       65536  00:00:00:00:00:00\r\r\n" +
		"\r\r\r\u001b[9999B[admin@CHR] > ";
}
