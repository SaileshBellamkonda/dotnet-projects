// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.TestDoubles;

/// <summary>
/// The text a real FRRouting <c>vtysh</c> printed for the interface status command, for the tests of the <c>frr</c> port-down profile.
/// </summary>
/// <remarks>
/// <para>
/// Provenance: captured over SSH on 2026-10-09 from FRR 10.7.1_git (container image <c>quay.io/frrouting/frr:containerlab-10.7.1</c>, node <c>n1</c>, login <c>admin</c>,
/// whose shell is <c>vtysh</c>), one containerlab link <c>n1:eth1</c> to a Linux peer. The commands are given on each constant. The text is the command output as the worker returns it:
/// the command echo and the trailing prompt are removed and line ends are <c>\n</c>; nothing else was changed. The device printed <c>\r\n</c> on the wire, which
/// <c>PortStateClassifierTests</c> (in <c>Dom.DTFx.NetTiller.Tests</c>) also covers by converting these constants.
/// </para>
/// <para>
/// How each state was reached: <c>up</c> is the freshly deployed link; <c>peer down</c> is <c>ip link set eth1 down</c> on the Linux peer (the carrier on <c>n1:eth1</c> is lost while
/// <c>n1</c> keeps the port enabled); <c>admin down</c> is <c>interface eth1</c> / <c>shutdown</c> in configuration mode on <c>n1</c>.
/// </para>
/// </remarks>
internal static class FrrVtyshCaptures
{
	/// <summary><c>show interface eth1</c> on a port that is enabled and has carrier.</summary>
	public const string SHOW_INTERFACE_UP =
		"Interface eth1 is up, line protocol is up\n"
		+ "  Link ups:       0    last: (never)\n"
		+ "  Link downs:     0    last: (never)\n"
		+ "  Total Carrier Changes: 2\n"
		+ "  vrf: default\n"
		+ "  index 1780 metric 0 mtu 9500 speed 10000 txqlen 0\n"
		+ "  flags: <UP,LOWER_UP,BROADCAST,RUNNING,MULTICAST>\n"
		+ "  MPLS  Not specified by CLI\n"
		+ "  Multicast config is Not specified by CLI\n"
		+ "  Shutdown config is Not specified by CLI\n"
		+ "  Type: Ethernet\n"
		+ "  HWaddr: aa:c1:ab:b8:45:db\n"
		+ "  inet6 fe80::a8c1:abff:feb8:45db/64\n"
		+ "  Interface Type VETH\n"
		+ "  Interface Slave Type None\n"
		+ "  protodown: off \n"
		+ "  Parent ifindex: 1781";

	/// <summary><c>show interface eth1</c> after <c>no shutdown</c> (the port was shut down before): same as <see cref="SHOW_INTERFACE_UP"/> but with the shutdown config explicitly disabled.</summary>
	public const string SHOW_INTERFACE_UP_AFTER_NO_SHUTDOWN =
		"Interface eth1 is up, line protocol is up\n"
		+ "  Link ups:       1    last: 2026/10/09 11:58:43.19\n"
		+ "  Link downs:     2    last: 2026/10/09 11:58:43.19\n"
		+ "  Total Carrier Changes: 4\n"
		+ "  vrf: default\n"
		+ "  index 1780 metric 0 mtu 9500 speed 10000 txqlen 0\n"
		+ "  flags: <UP,LOWER_UP,BROADCAST,RUNNING,MULTICAST>\n"
		+ "  MPLS  Not specified by CLI\n"
		+ "  Multicast config is Not specified by CLI\n"
		+ "  Shutdown config is Disabled by CLI\n"
		+ "  Type: Ethernet\n"
		+ "  HWaddr: aa:c1:ab:b8:45:db\n"
		+ "  Interface Type VETH\n"
		+ "  Interface Slave Type None\n"
		+ "  protodown: off \n"
		+ "  Parent ifindex: 1781";

	/// <summary><c>show interface eth1</c> when the peer's end went down: the port stays enabled but has no carrier. This is operationally down, not administratively down.</summary>
	public const string SHOW_INTERFACE_PEER_DOWN =
		"Interface eth1 is up, line protocol is down\n"
		+ "  Link ups:       1    last: 2026/10/09 11:58:43.19\n"
		+ "  Link downs:     3    last: 2026/10/09 11:59:14.10\n"
		+ "  Total Carrier Changes: 5\n"
		+ "  vrf: default\n"
		+ "  index 1780 metric 0 mtu 9500 speed 10000 txqlen 0\n"
		+ "  flags: <UP,BROADCAST,MULTICAST>\n"
		+ "  MPLS  Not specified by CLI\n"
		+ "  Multicast config is Not specified by CLI\n"
		+ "  Shutdown config is Disabled by CLI\n"
		+ "  Type: Ethernet\n"
		+ "  HWaddr: aa:c1:ab:b8:45:db\n"
		+ "  inet6 fe80::a8c1:abff:feb8:45db/64\n"
		+ "  Interface Type VETH\n"
		+ "  Interface Slave Type None\n"
		+ "  protodown: off \n"
		+ "  Parent ifindex: 1781";

	/// <summary><c>show interface eth1</c> after <c>shutdown</c> under <c>interface eth1</c>: FRR prints only <c>is down</c>, never "administratively".</summary>
	public const string SHOW_INTERFACE_ADMIN_DOWN =
		"Interface eth1 is down\n"
		+ "  Link ups:       0    last: (never)\n"
		+ "  Link downs:     1    last: 2026/10/09 11:58:38.43\n"
		+ "  Total Carrier Changes: 3\n"
		+ "  vrf: default\n"
		+ "  index 1780 metric 0 mtu 9500 speed 10000 txqlen 0\n"
		+ "  flags: <BROADCAST,MULTICAST>\n"
		+ "  MPLS  Not specified by CLI\n"
		+ "  Multicast config is Not specified by CLI\n"
		+ "  Shutdown config is Enabled by CLI\n"
		+ "  Type: Ethernet\n"
		+ "  HWaddr: aa:c1:ab:b8:45:db\n"
		+ "  Interface Type VETH\n"
		+ "  Interface Slave Type None\n"
		+ "  protodown: off \n"
		+ "  Parent ifindex: 1781";

	/// <summary><c>show interface eth9</c> for an interface the node does not have.</summary>
	public const string SHOW_INTERFACE_MISSING = "% Can't find interface eth9";

	/// <summary><c>show interfaces eth1</c> (the plural, which vtysh does not have).</summary>
	public const string SHOW_INTERFACES_PLURAL = "% Unknown command: show interfaces eth1";
}
