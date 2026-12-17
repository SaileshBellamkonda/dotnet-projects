// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

internal static partial class MikroTikCaptures
{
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
}
