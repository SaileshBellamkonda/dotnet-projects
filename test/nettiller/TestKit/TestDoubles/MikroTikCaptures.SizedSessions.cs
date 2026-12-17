// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

internal static partial class MikroTikCaptures
{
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
