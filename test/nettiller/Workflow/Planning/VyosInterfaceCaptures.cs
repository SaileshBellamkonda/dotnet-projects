// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// The text a real VyOS printed for <c>show interfaces ethernet eth1</c>, for the tests of the <c>vyos</c> port-down profile.
/// </summary>
/// <remarks>
/// <para>
/// Provenance: captured over SSH on 2026-10-09 from VyOS 2026.03 (release train <c>circinus</c>, container image <c>ghcr.io/gold-bull/vyos-stream:latest</c>, build UUID
/// <c>3969e1c7-a4bb-459a-ac7f-54749c153d21</c>; the image digest was not recorded), node <c>n1</c>, login <c>admin</c>, one containerlab link <c>n1:eth1</c> to a Linux peer. The text is the
/// command output as the worker returns it: the command echo and the trailing prompt are removed and line ends are <c>\n</c>; nothing else was changed (the trailing blanks that
/// <c>ip</c> prints after <c>group default</c> and <c>scope link</c> are kept). The device printed <c>\r\n</c> on the wire, which <see cref="PortStateClassifierVyosTests"/> also covers by
/// converting these constants.
/// </para>
/// <para>
/// How each state was reached: <c>up</c> is the freshly deployed link; <c>peer down</c> is <c>ip link set eth1 down</c> on the Linux peer (the carrier on <c>n1:eth1</c> is lost while
/// <c>n1</c> keeps the port enabled); <c>admin down</c> is <c>set interfaces ethernet eth1 disable</c> plus <c>commit</c> on <c>n1</c> (with the peer up or down: the output is the same);
/// <c>up after delete disable</c> is <c>delete interfaces ethernet eth1 disable</c> plus <c>commit</c> with the peer up. The MTU changes from 9500 to 1500 once the interface is configured.
/// </para>
/// </remarks>
internal static class VyosInterfaceCaptures
{
	/// <summary><c>show interfaces ethernet eth1</c> on a port that is enabled and has carrier (<c>LOWER_UP</c>).</summary>
	public const string SHOW_INTERFACE_UP =
		"eth1@if2213: <BROADCAST,MULTICAST,UP,LOWER_UP> mtu 9500 qdisc noqueue state UP group default \n"
		+ "    link/ether aa:c1:ab:32:b7:1a brd ff:ff:ff:ff:ff:ff link-netnsid 1\n"
		+ "    altname clab-o-9c40bf7566dd9751\n"
		+ "    inet6 fe80::a8c1:abff:fe32:b71a/64 scope link proto kernel_ll \n"
		+ "       valid_lft forever preferred_lft forever\n"
		+ "\n"
		+ "    RX:  bytes  packets  errors  dropped  overrun       mcast\n"
		+ "           796       10       0        0        0           0\n"
		+ "    TX:  bytes  packets  errors  dropped  carrier  collisions\n"
		+ "          1006        9       0        0        0           0";

	/// <summary><c>show interfaces ethernet eth1</c> when the peer's end went down: the port stays enabled (<c>UP</c> flag) but has no carrier (<c>NO-CARRIER</c>, no <c>LOWER_UP</c>).</summary>
	public const string SHOW_INTERFACE_PEER_DOWN =
		"eth1@if2213: <NO-CARRIER,BROADCAST,MULTICAST,UP> mtu 9500 qdisc noqueue state DOWN group default \n"
		+ "    link/ether aa:c1:ab:32:b7:1a brd ff:ff:ff:ff:ff:ff link-netnsid 1\n"
		+ "    altname clab-o-9c40bf7566dd9751\n"
		+ "    inet6 fe80::a8c1:abff:fe32:b71a/64 scope link proto kernel_ll \n"
		+ "       valid_lft forever preferred_lft forever\n"
		+ "\n"
		+ "    RX:  bytes  packets  errors  dropped  overrun       mcast\n"
		+ "           866       11       0        0        0           0\n"
		+ "    TX:  bytes  packets  errors  dropped  carrier  collisions\n"
		+ "          1006        9       0        0        0           0";

	/// <summary><c>show interfaces ethernet eth1</c> after <c>set interfaces ethernet eth1 disable</c> was committed: no <c>UP</c> flag at all, administratively down.</summary>
	public const string SHOW_INTERFACE_ADMIN_DOWN =
		"eth1@if2213: <BROADCAST,MULTICAST> mtu 1500 qdisc noqueue state DOWN group default \n"
		+ "    link/ether aa:c1:ab:32:b7:1a brd ff:ff:ff:ff:ff:ff link-netnsid 1\n"
		+ "    altname clab-o-9c40bf7566dd9751\n"
		+ "\n"
		+ "    RX:  bytes  packets  errors  dropped  overrun       mcast\n"
		+ "           866       11       0        0        0           0\n"
		+ "    TX:  bytes  packets  errors  dropped  carrier  collisions\n"
		+ "          1006        9       0        0        0           0";

	/// <summary><c>show interfaces ethernet eth1</c> after <c>delete interfaces ethernet eth1 disable</c> was committed while the peer was up: enabled, with carrier.</summary>
	public const string SHOW_INTERFACE_UP_AFTER_DELETE_DISABLE =
		"eth1@if2213: <BROADCAST,MULTICAST,UP,LOWER_UP> mtu 1500 qdisc noqueue state UP group default \n"
		+ "    link/ether aa:c1:ab:32:b7:1a brd ff:ff:ff:ff:ff:ff link-netnsid 1\n"
		+ "    altname clab-o-9c40bf7566dd9751\n"
		+ "    inet6 fe80::a8c1:abff:fe32:b71a/64 scope link \n"
		+ "       valid_lft forever preferred_lft forever\n"
		+ "\n"
		+ "    RX:  bytes  packets  errors  dropped  overrun       mcast\n"
		+ "          1702       21       0        0        0           0\n"
		+ "    TX:  bytes  packets  errors  dropped  carrier  collisions\n"
		+ "          2738       23       0        0        0           0";

	/// <summary><c>show interfaces ethernet eth1</c> after <c>delete interfaces ethernet eth1 disable</c> was committed while the peer was still down: enabled again, still no carrier.</summary>
	public const string SHOW_INTERFACE_PEER_DOWN_AFTER_DELETE_DISABLE =
		"eth1@if2213: <NO-CARRIER,BROADCAST,MULTICAST,UP> mtu 1500 qdisc noqueue state DOWN group default \n"
		+ "    link/ether aa:c1:ab:32:b7:1a brd ff:ff:ff:ff:ff:ff link-netnsid 1\n"
		+ "    altname clab-o-9c40bf7566dd9751\n"
		+ "    inet6 fe80::a8c1:abff:fe32:b71a/64 scope link tentative \n"
		+ "       valid_lft forever preferred_lft forever\n"
		+ "\n"
		+ "    RX:  bytes  packets  errors  dropped  overrun       mcast\n"
		+ "           866       11       0        0        0           0\n"
		+ "    TX:  bytes  packets  errors  dropped  carrier  collisions\n"
		+ "          1006        9       0        0        0           0";

	/// <summary>
	/// <c>show interfaces ethernet eth9</c> for an interface the node does not have: the device prints <em>nothing</em> (no <c>does not exist</c>, no error), so the worker returns an empty
	/// string. The profile's <c>NotFound</c> patterns therefore never fire on VyOS 2026.03, and the classifier answers <see cref="PortState.Unknown"/> before it looks at any pattern.
	/// </summary>
	public const string SHOW_INTERFACE_MISSING = "";
}
