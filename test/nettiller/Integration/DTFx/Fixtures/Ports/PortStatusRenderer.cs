// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using FrrVtyshCaptures = GoldBull.NetTiller.TestKit.TestDoubles.FrrVtyshCaptures;

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// Renders the status output of an interface in the wording of each platform, from an <see cref="InterfaceStatus"/>: up, administratively down, operationally down,
/// err-disabled, and not found. It also seeds the diagnostic commands with a recognisable line.
/// </summary>
/// <remarks>
/// <para>
/// The text is representative and <b>written by us, not captured from a device</b> (the same caveat as <c>PortStateClassifierTests</c>): each platform's header line follows the
/// long-standing convention the patterns of the profiles are written against, and the IOS body follows the shape of the <c>cisco_ios_show_interfaces2.raw</c> sample of the template
/// collection that the repository keeps for its template conformance tests. What this proves is that the orchestration, the activities, the drivers and the policy work end to end for each platform. It
/// does <b>not</b> prove that the classifier's patterns match what a real device prints; that stays a known gap until real captures exist.
/// </para>
/// <para>
/// PAN-OS and FortiOS always classify as unknown (their profiles have no state patterns), so their text is the kind of thing the commands print, and does not change with the state.
/// A platform with no err-disabled state renders an err-disabled port as operationally down.
/// </para>
/// <para>
/// The two exceptions to "written by us" are FRRouting and Nokia SR Linux: their text is what a real FRR 10.7.1 and a real SR Linux 26.7.2 printed (the captures behind
/// <c>FrrVtyshCaptures</c> and <c>NokiaSrlCaptures</c>, with the interface name substituted), so the classifier's patterns for those two are also proven against real text here. The
/// tests of this class pin the renderers to the captures.
/// </para>
/// </remarks>
internal static class PortStatusRenderer
{
	/// <summary>The marker every seeded diagnostic output carries, so a test can tell a seeded output from the device's invalid-command text.</summary>
	public const string DIAGNOSTIC_MARKER = "nt-sim diagnostic output";

	private enum Kind
	{
		Up,
		AdminDown,
		OperDown,
		ErrDisabled,
	}

	/// <summary>Renders the output of the status command for a port that exists.</summary>
	/// <param name="dialect">The platform.</param>
	/// <param name="name">The full name the platform prints for the port.</param>
	/// <param name="status">The state of the port.</param>
	/// <returns>The output lines.</returns>
	public static string[] Status(PortDialect dialect, string name, InterfaceStatus status)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		if (!status.Exists)
		{
			return NotFound(dialect, name);
		}

		Kind kind = status.ErrDisabled ? Kind.ErrDisabled : !status.AdminUp ? Kind.AdminDown : status.LowerUp ? Kind.Up : Kind.OperDown;
		return dialect switch
		{
			PortDialect.Ios => IosFamily(name, kind),
			PortDialect.NxOs => NxOs(name, kind),
			PortDialect.Xr => Xr(name, kind),
			PortDialect.Asa => Asa(name, kind),
			PortDialect.Eos => Eos(name, kind),
			PortDialect.Junos => Junos(name, kind),
			PortDialect.PaloAlto => PaloAlto(name),
			PortDialect.Fortinet => Fortinet(name, kind),
			PortDialect.Huawei or PortDialect.HuaweiV8 => Huawei(name, kind),
			PortDialect.VyOs => IpLink(name, kind, index: null),
			PortDialect.Linux => IpLink(name, kind, index: name == "lo" ? 1 : 2),
			PortDialect.Frr => Frr(name, kind),
			PortDialect.NokiaSrl => NokiaSrl(name, kind),
			PortDialect.RouterOs => RouterOs(name, kind),
			_ => throw new ArgumentOutOfRangeException(nameof(dialect), dialect, "No renderer for this dialect."),
		};
	}

	/// <summary>Renders the output of the status command for a port the platform does not have.</summary>
	/// <param name="dialect">The platform.</param>
	/// <param name="name">The name as typed.</param>
	/// <returns>The output lines.</returns>
	public static string[] NotFound(PortDialect dialect, string name) => dialect switch
	{
		PortDialect.Ios or PortDialect.Xr => ["                         ^", "% Invalid input detected at '^' marker."],
		PortDialect.NxOs => ["                         ^", "Invalid interface format at '^' marker."],
		PortDialect.Asa => ["                         ^", "ERROR: % Invalid input detected at '^' marker."],
		PortDialect.Eos => [$"% Invalid interface name: {name}"],
		PortDialect.Junos => [$"error: device {name} not found"],
		PortDialect.PaloAlto => ["Invalid syntax."],
		PortDialect.Fortinet => ["Command fail. Return code 1"],
		PortDialect.Huawei or PortDialect.HuaweiV8 => ["                     ^", "Error: Wrong parameter found at '^' position."],
		PortDialect.VyOs or PortDialect.Linux => [$"Device \"{name}\" does not exist."],
		PortDialect.Frr => [FrrVtyshCaptures.SHOW_INTERFACE_MISSING.Replace("eth9", name, StringComparison.Ordinal)],

		// A port SR Linux does not have prints the two rule lines of the frame and nothing between them (no error text).
		PortDialect.NokiaSrl => [NokiaSrlCaptures.EqualsRule, NokiaSrlCaptures.EqualsRule],

		// RouterOS answers the read of an interface it does not have (a filter in print) with nothing at all: no line and no error code. (The disable or enable of a missing name answers "no such item".)
		PortDialect.RouterOs => [],
		_ => throw new ArgumentOutOfRangeException(nameof(dialect), dialect, "No renderer for this dialect."),
	};

	/// <summary>Seeds the output of a diagnostic command that is not the status command.</summary>
	/// <param name="command">The command as typed.</param>
	/// <returns>The output lines.</returns>
	public static string[] Diagnostic(string command)
	{
		ArgumentNullException.ThrowIfNull(command);

		return [$"{DIAGNOSTIC_MARKER} for: {command}"];
	}

	private static string[] IosFamily(string name, Kind kind) => kind switch
	{
		Kind.Up => [$"{name} is up, line protocol is up (connected) ", .. IosBody(name)],
		Kind.AdminDown => [$"{name} is administratively down, line protocol is down (disabled) ", .. IosBody(name)],
		Kind.ErrDisabled => [$"{name} is down, line protocol is down (err-disabled) ", .. IosBody(name)],
		_ => [$"{name} is down, line protocol is down (notconnect) ", .. IosBody(name)],
	};

	private static string[] IosBody(string name) =>
	[
		"  Hardware is Gigabit Ethernet, address is 0014.1c57.a4c1 (bia 0014.1c57.a4c1)",
		$"  Description: nt-sim uplink {name}",
		"  MTU 1500 bytes, BW 1000000 Kbit/sec, DLY 10 usec,",
		"     reliability 255/255, txload 1/255, rxload 1/255",
		"  Encapsulation ARPA, loopback not set",
		"  Keepalive set (10 sec)",
		"  Last input 00:00:01, output 00:00:00, output hang never",
		"  Input queue: 0/75/0/0 (size/max/drops/flushes); Total output drops: 0",
		"     0 input errors, 0 CRC, 0 frame, 0 overrun, 0 ignored",
		"     0 output errors, 0 collisions, 1 interface resets",
	];

	private static string[] NxOs(string name, Kind kind) =>
	[
		kind switch
		{
			Kind.Up => $"{name} is up",
			Kind.AdminDown => $"{name} is down (Administratively down)",
			Kind.ErrDisabled => $"{name} is down (err-disabled)",
			_ => $"{name} is down (Link not connected)",
		},
		kind == Kind.AdminDown ? "admin state is down, Dedicated Interface" : "admin state is up, Dedicated Interface",
		"  Hardware: 1000/10000 Ethernet, address: 0050.56a0.00b1 (bia 0050.56a0.00b1)",
		$"  Description: nt-sim uplink {name}",
		"  MTU 1500 bytes, BW 1000000 Kbit, DLY 10 usec",
		"  reliability 255/255, txload 1/255, rxload 1/255",
		"  Encapsulation ARPA, medium is broadcast",
		"  0 input error 0 short frame 0 overrun 0 underrun 0 ignored",
	];

	private static string[] Xr(string name, Kind kind) =>
	[
		kind switch
		{
			Kind.Up => $"{name} is up, line protocol is up ",
			Kind.AdminDown => $"{name} is administratively down, line protocol is administratively down ",
			_ => $"{name} is down, line protocol is down ",
		},
		"  Interface state transitions: 1",
		"  Hardware is GigabitEthernet, address is 0050.56a0.00b1 (bia 0050.56a0.00b1)",
		$"  Description: nt-sim uplink {name}",
		"  MTU 1514 bytes, BW 1000000 Kbit (Max: 1000000 Kbit)",
		"     reliability 255/255, txload 0/255, rxload 0/255",
		"  Encapsulation ARPA,",
		"     0 input errors, 0 CRC, 0 frame, 0 overrun, 0 ignored, 0 abort",
	];

	private static string[] Asa(string name, Kind kind) =>
	[
		kind switch
		{
			Kind.Up => $"Interface {name} \"outside\", is up, line protocol is up",
			Kind.AdminDown => $"Interface {name} \"outside\", is administratively down, line protocol is down",
			_ => $"Interface {name} \"outside\", is down, line protocol is down",
		},
		"  Hardware is i82546GB rev03, BW 1000 Mbps, DLY 10 usec",
		"        Auto-Duplex(Full-duplex), Auto-Speed(1000 Mbps)",
		"        MAC address 0050.56a0.00b1, MTU 1500",
		"        IP address 10.0.0.1, subnet mask 255.255.255.0",
		"        0 input errors, 0 CRC, 0 frame, 0 overrun, 0 ignored, 0 abort",
	];

	private static string[] Eos(string name, Kind kind) =>
	[
		kind switch
		{
			Kind.Up => $"{name} is up, line protocol is up (connected)",
			Kind.AdminDown => $"{name} is administratively down, line protocol is down (disabled)",
			Kind.ErrDisabled => $"{name} is down, line protocol is down (err-disabled)",
			_ => $"{name} is down, line protocol is notpresent (notconnect)",
		},
		"  Hardware is Ethernet, address is 0050.56a0.00b1 (bia 0050.56a0.00b1)",
		$"  Description: nt-sim uplink {name}",
		"  Ethernet MTU 9214 bytes, BW 1000000 kbit",
		"  Full-duplex, 1Gb/s, auto negotiation: on, uni-link: n/a",
		"     0 input errors, 0 CRC, 0 alignment, 0 symbol, 0 input discards",
	];

	private static string[] Junos(string name, Kind kind) =>
	[
		kind switch
		{
			Kind.AdminDown => $"Physical interface: {name}, Administratively down, Physical link is Down",
			Kind.Up => $"Physical interface: {name}, Enabled, Physical link is Up",
			_ => $"Physical interface: {name}, Enabled, Physical link is Down",
		},
		"  Interface index: 134, SNMP ifIndex: 509",
		"  Link-level type: Ethernet, MTU: 1514, Speed: 1000mbps, BPDU Error: None, Loopback: Disabled, Flow control: Enabled",
		$"  Description: nt-sim uplink {name}",
		"  Device flags   : Present Running",
		"  Interface flags: SNMP-Traps Internal: 0x4000",
	];

	private static string[] PaloAlto(string name) =>
	[
		"--------------------------------------------------------------------------------",
		$"Name: {name}, ID: 16",
		"Link status:",
		"  Runtime link speed/duplex/state: 1000/full/up",
		"  Configured link speed/duplex/state: auto/auto/auto",
		"MAC address:",
		"  Port MAC address 00:50:56:a0:00:01",
	];

	private static string[] Fortinet(string name, Kind kind) =>
	[
		"== [onboard]",
		$"\t==[{name}]",
		"\t\tmode: static",
		kind == Kind.Up ? "\t\tstatus: up" : "\t\tstatus: down",
		kind == Kind.Up ? "\t\tspeed: 1000Mbps (Duplex: full)" : "\t\tspeed: n/a",
	];

	private static string[] Huawei(string name, Kind kind) =>
	[
		kind switch
		{
			Kind.AdminDown => $"{name} current state : Administratively DOWN",
			Kind.ErrDisabled => $"{name} current state : ERROR DOWN(storm-control)",
			Kind.Up => $"{name} current state : UP",
			_ => $"{name} current state : DOWN",
		},
		kind == Kind.Up ? "Line protocol current state : UP" : "Line protocol current state : DOWN",
		$"Description: nt-sim uplink {name}",
		"Switch Port, PVID :    1, TPID : 8100(Hex), The Maximum Frame Length is 9216",
		"Hardware address is 0050-56a0-00b1",
		"Last physical up time   : 2026-01-01 00:00:00 UTC-08:00",
	];

	// FRR 10.7.1 vtysh, "show interface eth1": the captured text, with the name substituted in the header. FRR has no err-disabled state, so it reads as the peer being gone.
	private static string[] Frr(string name, Kind kind)
	{
		string capture = kind switch
		{
			Kind.Up => FrrVtyshCaptures.SHOW_INTERFACE_UP,
			Kind.AdminDown => FrrVtyshCaptures.SHOW_INTERFACE_ADMIN_DOWN,
			_ => FrrVtyshCaptures.SHOW_INTERFACE_PEER_DOWN,
		};

		string[] lines = capture.Split('\n');
		lines[0] = lines[0].Replace("Interface eth1 ", $"Interface {name} ", StringComparison.Ordinal);
		return lines;
	}

	// SR Linux 26.7.2, "show interface ethernet-1/1": the header between two rule lines (the frame of the capture), flush left. An err-disabled port reads as the link being down.
	private static string[] NokiaSrl(string name, Kind kind) =>
	[
		NokiaSrlCaptures.EqualsRule,
		kind switch
		{
			Kind.Up => $"{name} is up, speed 25G, type None",
			Kind.AdminDown => $"{name} is down, reason port-admin-disabled",
			_ => $"{name} is down, reason lower-layer-down",
		},
		NokiaSrlCaptures.DashRule,
		NokiaSrlCaptures.EqualsRule,
	];

	// RouterOS 7.23.8, "/interface print terse without-paging where name=<name>": the one line the device printed, with the name substituted. Running is the VLAN, disabled is the VLAN after "/interface disable"
	// (flag X), and an interface that is enabled and not running is the EoIP tunnel whose peer does not answer (no flag). An err-disabled port reads as not running.
	private static string[] RouterOs(string name, Kind kind)
	{
		(string capture, string captured) = kind switch
		{
			Kind.Up => (MikroTikCaptures.SizedInterfacePrintTerseWhereVlan, "vlan-lab"),
			Kind.AdminDown => (MikroTikCaptures.SizedInterfacePrintTerseWhereVlanDisabled, "vlan-lab"),
			_ => (MikroTikCaptures.SizedInterfacePrintTerseWhereEoip, "eoip-lab"),
		};

		string line = capture.Split("\r\n")[1].TrimStart('\r');
		return [line.Replace($"name={captured} ", $"name={name} ", StringComparison.Ordinal)];
	}

	private static string[] IpLink(string name, Kind kind, int? index)
	{
		string prefix = index is { } position ? string.Create(CultureInfo.InvariantCulture, $"{position}: {name}") : name;
		return
		[
			kind switch
			{
				Kind.Up => $"{prefix}: <BROADCAST,MULTICAST,UP,LOWER_UP> mtu 1500 qdisc mq state UP mode DEFAULT group default qlen 1000",
				Kind.AdminDown => $"{prefix}: <BROADCAST,MULTICAST> mtu 1500 qdisc mq state DOWN mode DEFAULT group default qlen 1000",
				_ => $"{prefix}: <NO-CARRIER,BROADCAST,MULTICAST,UP> mtu 1500 qdisc mq state DOWN mode DEFAULT group default qlen 1000",
			},
			"    link/ether 02:42:ac:12:00:02 brd ff:ff:ff:ff:ff:ff",
		];
	}
}
