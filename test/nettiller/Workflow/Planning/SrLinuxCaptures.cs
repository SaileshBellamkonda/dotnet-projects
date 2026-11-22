// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// The text a real Nokia SR Linux CLI printed for the interface status command, for the tests of the <c>nokia_srl</c> port-down profile.
/// </summary>
/// <remarks>
/// <para>
/// Provenance: captured over SSH on 2026-10-09 from SR Linux <c>v26.7.2</c> (container image <c>ghcr.io/nokia/srlinux:26.7.2</c>, node <c>n1</c>, login <c>admin</c>, terminal
/// <c>vt100</c> 511 columns), one containerlab link <c>n1:e1-1</c> to a Linux peer. The commands are given on each member. The text is the command output as the worker returns it: the
/// command echo, the blank line before the context line, the context line (<c>--{ running }--[  ]--</c>) and the prompt line are removed and line ends are <c>\n</c>; nothing else was changed.
/// The rule lines are 511 characters wide, the width of the capture terminal, and are built from that width instead of being written out.
/// </para>
/// <para>
/// How each state was reached: <c>up</c> is the freshly deployed link; <c>peer down</c> is <c>ip link set e1-1 down</c> on the Linux peer (the carrier on <c>n1:ethernet-1/1</c> is lost
/// while <c>n1</c> keeps the port enabled); <c>admin down</c> is a port that was never enabled (<c>ethernet-1/9</c>). A port the device does not have, and a subinterface name, print the
/// two rule lines with nothing between them.
/// </para>
/// </remarks>
internal static class SrLinuxCaptures
{
	private const int RULE_WIDTH = 511;

	private static readonly string _equalsRule = new('=', RULE_WIDTH);
	private static readonly string _dashRule = new('-', RULE_WIDTH);

	/// <summary>Gets <c>show interface ethernet-1/1</c> on a port that is enabled and has carrier.</summary>
	public static string ShowInterfaceUp { get; } =
		_equalsRule + "\n"
		+ "ethernet-1/1 is up, speed 25G, type None\n"
		+ _dashRule + "\n"
		+ _equalsRule;

	/// <summary>Gets <c>show interface ethernet-1/1</c> on an enabled port with a configured subinterface: the indented block under the header reads "up" too.</summary>
	public static string ShowInterfaceUpWithSubinterface { get; } =
		_equalsRule + "\n"
		+ "ethernet-1/1 is up, speed 25G, type None\n"
		+ "  ethernet-1/1.0 is up\n"
		+ "    Network-instances:\n"
		+ "      * Name: default (default)\n"
		+ "    Encapsulation   : null\n"
		+ "    Type            : routed\n"
		+ "    IPv4 addr    : 10.9.9.1/24 (static, tentative)\n"
		+ _dashRule + "\n"
		+ _equalsRule;

	/// <summary>Gets <c>show interface mgmt0</c>, the management interface that carries the SSH session.</summary>
	public static string ShowInterfaceMgmt0 { get; } =
		_equalsRule + "\n"
		+ "mgmt0 is up, speed 1G, type None\n"
		+ "  mgmt0.0 is up\n"
		+ "    Network-instances:\n"
		+ "      * Name: mgmt (ip-vrf)\n"
		+ "    Encapsulation   : null\n"
		+ "    Type            : None\n"
		+ "    IPv4 addr    : 172.18.0.2/16 (dhcp, preferred)\n"
		+ "    IPv6 addr    : fe80::181a:ff:fe00:0/64 (link-layer, preferred)\n"
		+ _dashRule + "\n"
		+ _equalsRule;

	/// <summary>Gets <c>show interface ethernet-1/9</c> on a port that is administratively disabled.</summary>
	public static string ShowInterfaceAdminDown { get; } =
		_equalsRule + "\n"
		+ "ethernet-1/9 is down, reason port-admin-disabled\n"
		+ _dashRule + "\n"
		+ _equalsRule;

	/// <summary>Gets <c>show interface ethernet-1/1</c> on an enabled port whose peer took the link down.</summary>
	public static string ShowInterfacePeerDown { get; } =
		_equalsRule + "\n"
		+ "ethernet-1/1 is down, reason lower-layer-down\n"
		+ _dashRule + "\n"
		+ _equalsRule;

	/// <summary>Gets <c>show interface ethernet-1/99</c> (a port the device does not have) and <c>show interface ethernet-1/1.0</c> (a subinterface name): two rule lines and nothing between them.</summary>
	public static string ShowInterfaceMissing { get; } = _equalsRule + "\n" + _equalsRule;

	/// <summary>Gets <c>frobnicate</c>, a line the CLI cannot parse: the shape of the reply to any rejected command.</summary>
	public static string ParsingError { get; } =
		"Parsing error: Unknown token 'frobnicate'. Options are ['!', '#', '..', '/', 'acl', 'back', 'bash', 'bfd', 'cls', 'date', 'diff', 'echo', 'enter', 'environment', 'exit', 'file', 'help', 'history', 'info', 'interface', 'list', 'monitor', 'network-instance', 'passwd', 'ping', 'ping6', 'platform', 'pwc', 'qos', 'quit', 'references', 'routing-policy', 'save', 'show', 'source', 'ssh', 'system', 'tcptraceroute', 'tech-support', 'tools', 'traceroute', 'traceroute6', 'tree', 'tunnel', 'tunnel-interface', 'watch', '{']";

	/// <summary>Gets <c>show interface eth1/1</c>: a name the CLI does not take for an interface (the list of the names it takes is shortened).</summary>
	public static string ShowInterfaceNameRefused { get; } =
		_equalsRule + "\n"
		+ "Error: Failed to parse value 'eth1/1' for key 'name' (node 'interface') - Invalid value \"eth1/1\": Must match the pattern '(mgmt0|system0|ethernet-([1-9]/[1-9]))'\n"
		+ "\n"
		+ _equalsRule;
}
