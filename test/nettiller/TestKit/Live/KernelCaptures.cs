// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Live;

/// <summary>
/// What a real node of a real containerlab lab printed for <c>ip link</c>, captured on 2026-10-09 through <c>DeployedContainerLab.ExecAsync</c> on a two-node lab (<c>alpine:3.20</c>, BusyBox v1.36.1,
/// <c>kind: linux</c>, four veth links <c>n1:ethK</c> to <c>n2:ethK</c>), verbatim except that the long runs are split over lines for the compiler. The hermetic tests pin the parser, the state and the
/// fake kernel to it; the live suite proves the same text is what the kernel prints today.
/// </summary>
/// <remarks>
/// <para>
/// What the captures show, and the rules the code relies on: the one-line form joins the lines of <c>ip link show</c> with a backslash; <c>UP</c> is the administrative state and <c>LOWER_UP</c> the
/// carrier; an end whose peer is down reads <c>NO-CARRIER,...,UP</c> with <c>state DOWN</c>; an end taken down reads neither <c>UP</c> nor <c>LOWER_UP</c>; <c>M-DOWN</c> is on every veth end and means
/// nothing here. A missing interface is <c>ip: can't find device 'X'</c> on standard error (exit code 2); BusyBox <c>ip</c> has no <c>-s</c>, and the image has no <c>ethtool</c>.
/// </para>
/// </remarks>
internal static class KernelCaptures
{
	/// <summary><c>n1: ip link set dev eth1 down; ip -o link show</c>: <c>eth1</c> is administratively down, the other ends are up.</summary>
	public const string N1_ETH1_ADMIN_DOWN =
		"1: lo: <LOOPBACK,UP,LOWER_UP> mtu 65536 qdisc noqueue state UNKNOWN qlen 1000\\    link/loopback 00:00:00:00:00:00 brd 00:00:00:00:00:00\n"
		+ "2: eth0@if3763: <BROADCAST,MULTICAST,UP,LOWER_UP,M-DOWN> mtu 1500 qdisc noqueue state UP \\    link/ether 16:64:1e:4a:36:25 brd ff:ff:ff:ff:ff:ff\n"
		+ "3766: eth1@if3765: <BROADCAST,MULTICAST,M-DOWN> mtu 9500 qdisc noqueue state DOWN \\    link/ether aa:c1:ab:89:cb:c5 brd ff:ff:ff:ff:ff:ff\n"
		+ "3768: eth2@if3767: <BROADCAST,MULTICAST,UP,LOWER_UP,M-DOWN> mtu 9500 qdisc noqueue state UP \\    link/ether aa:c1:ab:0a:58:72 brd ff:ff:ff:ff:ff:ff\n"
		+ "3770: eth3@if3769: <BROADCAST,MULTICAST,UP,LOWER_UP,M-DOWN> mtu 9500 qdisc noqueue state UP \\    link/ether aa:c1:ab:f4:8d:52 brd ff:ff:ff:ff:ff:ff\n"
		+ "3772: eth4@if3771: <BROADCAST,MULTICAST,UP,LOWER_UP,M-DOWN> mtu 9500 qdisc noqueue state UP \\    link/ether aa:c1:ab:f5:ba:84 brd ff:ff:ff:ff:ff:ff\n";

	/// <summary><c>n1: ip -o link show</c> after <c>n2: ip link set dev eth2 down</c>: <c>eth2</c> is administratively up with no carrier because its peer is down.</summary>
	public const string N1_ETH2_PEER_DOWN =
		"1: lo: <LOOPBACK,UP,LOWER_UP> mtu 65536 qdisc noqueue state UNKNOWN qlen 1000\\    link/loopback 00:00:00:00:00:00 brd 00:00:00:00:00:00\n"
		+ "2: eth0@if3763: <BROADCAST,MULTICAST,UP,LOWER_UP,M-DOWN> mtu 1500 qdisc noqueue state UP \\    link/ether 16:64:1e:4a:36:25 brd ff:ff:ff:ff:ff:ff\n"
		+ "3766: eth1@if3765: <BROADCAST,MULTICAST,UP,LOWER_UP,M-DOWN> mtu 9500 qdisc noqueue state UP \\    link/ether aa:c1:ab:89:cb:c5 brd ff:ff:ff:ff:ff:ff\n"
		+ "3768: eth2@if3767: <NO-CARRIER,BROADCAST,MULTICAST,UP,M-DOWN> mtu 9500 qdisc noqueue state DOWN \\    link/ether aa:c1:ab:0a:58:72 brd ff:ff:ff:ff:ff:ff\n"
		+ "3770: eth3@if3769: <BROADCAST,MULTICAST,UP,LOWER_UP,M-DOWN> mtu 9500 qdisc noqueue state UP \\    link/ether aa:c1:ab:f4:8d:52 brd ff:ff:ff:ff:ff:ff\n"
		+ "3772: eth4@if3771: <BROADCAST,MULTICAST,UP,LOWER_UP,M-DOWN> mtu 9500 qdisc noqueue state UP \\    link/ether aa:c1:ab:f5:ba:84 brd ff:ff:ff:ff:ff:ff\n";

	/// <summary><c>n1: ip -o link show eth4</c>, up with a carrier.</summary>
	public const string ETH4_UP_ONE_LINE = "3772: eth4@if3771: <BROADCAST,MULTICAST,UP,LOWER_UP,M-DOWN> mtu 9500 qdisc noqueue state UP \\    link/ether aa:c1:ab:f5:ba:84 brd ff:ff:ff:ff:ff:ff";

	/// <summary><c>n1: ip link show eth4</c> at the same moment; the first line ends in a space.</summary>
	public const string ETH4_UP_LONG_FIRST = "3772: eth4@if3771: <BROADCAST,MULTICAST,UP,LOWER_UP,M-DOWN> mtu 9500 qdisc noqueue state UP ";

	/// <summary>The second line of <c>ip link show eth4</c>.</summary>
	public const string ETH4_UP_LONG_SECOND = "    link/ether aa:c1:ab:f5:ba:84 brd ff:ff:ff:ff:ff:ff";

	/// <summary><c>n1: ip -o link show eth4</c> after <c>ip link set dev eth4 down</c>.</summary>
	public const string ETH4_ADMIN_DOWN_ONE_LINE = "3772: eth4@if3771: <BROADCAST,MULTICAST,M-DOWN> mtu 9500 qdisc noqueue state DOWN \\    link/ether aa:c1:ab:f5:ba:84 brd ff:ff:ff:ff:ff:ff";

	/// <summary><c>n1: ip link show eth4</c> after <c>ip link set dev eth4 down</c>: first line.</summary>
	public const string ETH4_ADMIN_DOWN_LONG_FIRST = "3772: eth4@if3771: <BROADCAST,MULTICAST,M-DOWN> mtu 9500 qdisc noqueue state DOWN ";

	/// <summary><c>n2: ip -o link show eth4</c> while <c>n1:eth4</c> is down: the peer reads up with no carrier.</summary>
	public const string ETH4_PEER_NO_CARRIER_ONE_LINE = "3771: eth4@if3772: <NO-CARRIER,BROADCAST,MULTICAST,UP,M-DOWN> mtu 9500 qdisc noqueue state DOWN \\    link/ether aa:c1:ab:7e:43:9a brd ff:ff:ff:ff:ff:ff";

	/// <summary><c>n2: ip link show eth4</c> at the same moment: first line.</summary>
	public const string ETH4_PEER_NO_CARRIER_LONG_FIRST = "3771: eth4@if3772: <NO-CARRIER,BROADCAST,MULTICAST,UP,M-DOWN> mtu 9500 qdisc noqueue state DOWN ";

	/// <summary>The second line of <c>n2: ip link show eth4</c>.</summary>
	public const string ETH4_PEER_NO_CARRIER_LONG_SECOND = "    link/ether aa:c1:ab:7e:43:9a brd ff:ff:ff:ff:ff:ff";

	/// <summary>Standard error of <c>ip link show nosuch</c> (exit code 2).</summary>
	public const string MISSING_DEVICE = "ip: can't find device 'nosuch'";
}
