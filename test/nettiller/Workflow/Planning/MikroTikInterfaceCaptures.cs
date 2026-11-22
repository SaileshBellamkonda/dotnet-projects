// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// The text a real MikroTik RouterOS 7 printed for the state of an interface, for the tests of the <c>mikrotik_routeros</c> port-down profile.
/// </summary>
/// <remarks>
/// <para>
/// Provenance: captured over SSH on 2026-10-31 from RouterOS 7.23.8 (long-term), a Cloud Hosted Router (image <c>evilfreelancer/docker-routeros:7.23.8</c>), the way NetTiller connects (a 1000 x 511 <c>vt100</c> pty,
/// login <c>admin+ct512w1000h</c>, a password set), from <c>/interface print terse without-paging where name=&lt;name&gt;</c> after a bridge (<c>br-lab</c>), a VLAN on it (<c>vlan-lab</c>) and an EoIP tunnel to an
/// address nothing answers on (<c>eoip-lab</c>) had been added, and again after <c>/interface disable vlan-lab</c> and <c>/interface enable vlan-lab</c>. The constants are the single line each read printed, exactly as the
/// device printed it (the command echo and the prompt are removed, and line ends are <c>\n</c>); the same lines are the <c>SizedInterfacePrintTerseWhere</c> members of the <c>MikroTikCaptures</c> class of the shared test kit.
/// </para>
/// <para>
/// A read that names an interface prints one line, with the item number, the flags and then <c>key=value</c> pairs. The flags are <c>R</c> (running) and <c>X</c> (disabled); a tunnel that is enabled and not running has
/// none. The flags column is as wide as the flags of the one line printed, so a running line is <c>4 R name=</c>, a disabled one <c>4 X name=</c> and a line without flags <c>2 name=</c>. For a name the device does not
/// have the read prints no line and no error: the reply is the blank line and the prompt.
/// </para>
/// </remarks>
internal static class MikroTikInterfaceCaptures
{
	/// <summary>The line of an interface that is enabled and running (<c>R</c>): a VLAN that was never disabled.</summary>
	public const string RUNNING =
		"4 R name=vlan-lab type=vlan mtu=1500 actual-mtu=1500 l2mtu=65531 vrf=main mac-address=46:22:F9:99:F6:81 last-link-up-time=2026-10-31 08:34:32 link-downs=0";

	/// <summary>The line of a physical port that is enabled and running (<c>R</c>).</summary>
	public const string RUNNING_PHYSICAL =
		"0 R name=ether1 default-name=ether1 type=ether mtu=1500 actual-mtu=1500 vrf=main mac-address=52:54:00:12:34:56 last-link-up-time=2026-10-31 08:33:34 link-downs=0";

	/// <summary>The line of an interface that was disabled and enabled again: running, with the time of the last link down and one link down counted.</summary>
	public const string RUNNING_AFTER_ENABLE =
		"4 R name=vlan-lab type=vlan mtu=1500 actual-mtu=1500 l2mtu=65531 vrf=main mac-address=46:22:F9:99:F6:81 last-link-down-time=2026-10-31 08:34:36 last-link-up-time=2026-10-31 08:34:38 link-downs=1";

	/// <summary>The line of an interface that an operator disabled (<c>X</c>); it has no <c>actual-mtu</c>.</summary>
	public const string DISABLED =
		"4 X name=vlan-lab type=vlan mtu=1500 vrf=main mac-address=46:22:F9:99:F6:81 last-link-down-time=2026-10-31 08:34:36 last-link-up-time=2026-10-31 08:34:32 link-downs=1";

	/// <summary>The line of an EoIP tunnel that is enabled and not running: no flag and no link-up time.</summary>
	public const string NOT_RUNNING =
		"2 name=eoip-lab type=eoip mtu=auto actual-mtu=1458 l2mtu=65535 vrf=main mac-address=FE:49:A5:FE:A4:B0 link-downs=0";

	/// <summary>The reply of the device to a read of an interface it does not have: nothing (the blank line and the prompt are not part of the output).</summary>
	public const string NO_SUCH_INTERFACE = "";
}
