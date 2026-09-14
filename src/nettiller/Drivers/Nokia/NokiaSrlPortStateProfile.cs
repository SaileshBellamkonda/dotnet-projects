// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Nokia;

/// <summary>
/// The port-state profile of the Nokia SR Linux platform (<c>nokia_srl</c>).
/// </summary>
/// <remarks>
/// <para>
/// Port state, captured from ghcr.io/nokia/srlinux:26.7.2 (2026-10-09). The named form "show interface &lt;name&gt;" prints the header between two rule lines: "ethernet-1/1 is up, speed 25G, type
/// None" for a port that is up, "ethernet-1/9 is down, reason port-admin-disabled" for an operator's disable, and "ethernet-1/1 is down, reason lower-layer-down" for an enabled port whose peer is
/// gone (the OperDown case: neither of the other patterns matches). A port the device does not have prints the two rule lines and nothing between them, no error text, which is the NotFound pattern
/// here; a line it cannot parse prints "Parsing error:", and a name it does not take for an interface prints "Error: Failed to parse value ...", both also NotFound so that a rejected command is never
/// read as a link that is down. The header is anchored flush left, because the indented
/// subinterface lines under it ("  ethernet-1/1.0 is up") would otherwise read a port that is down as up. The change is a private-candidate "set" that needs "commit stay" (CommitAfter), and the
/// candidate is private to the session (SharedCandidate stays false). mgmt0 (the SSH path) is already in the platform-independent deny list of the flow; system0 (the system loopback of the node) is
/// protected here, on this platform only. The lldp diagnostic combines "show system lldp neighbor" (captured) with the "| grep" output modifier (captured on "show interface brief") and was not run
/// together; a device that rejects it fails that one diagnostic without stopping the rest.
/// </para>
/// </remarks>
internal static class NokiaSrlPortStateProfile
{
	/// <summary>
	/// The leading <c>&lt;name&gt; is up|down</c> line, flush left: <c>ethernet-1/1 is up, speed 25G, type None</c>, <c>ethernet-1/9 is down, reason port-admin-disabled</c>. The subinterface lines under the header are indented, so the anchor never reads one of them as the port.
	/// </summary>
	/// <remarks>The Cisco NX-OS profile reads the same line shape and keeps its own copy of the text in the profiles package; the frozen port-state vectors hold the text of each profile, so a change to either copy is a change to a vector that fails there.</remarks>
	private const string UP_DOWN_HEADER_NAME = @"^(?<name>\S+) is (?:up|down)\b";

	/// <summary>Gets the profile.</summary>
	/// <value>An immutable profile that validates clean.</value>
	internal static PortStateProfile Value { get; } = new()
	{
		StatusCommand = "show interface {interface}",
		DiagnosticCommands =
		[
			"show interface {interface}",
			"show interface {interface} detail",
			"info from state interface {interface}",
			"show system lldp neighbor | grep {interface}",
		],
		ShutdownCommands = ["set / interface {interface} admin-state disable"],
		NoShutdownCommands = ["set / interface {interface} admin-state enable"],
		AdminDownPatterns = [@"^\S+ is down, reason port-admin-disabled\b"],
		OperUpPatterns = [@"^\S+ is up\b"],
		OperDownPatterns = [@"^\S+ is down\b"],
		NotFoundPatterns = [@"\A\s*=+\s*=+\s*\z", @"^Parsing error:", @"^Error: Failed to parse value"],
		NamePattern = UP_DOWN_HEADER_NAME,
		ManagementInterfacePatterns = [@"^(?:mgmt|system)0(?:\.\d+)?$"],
	};
}
