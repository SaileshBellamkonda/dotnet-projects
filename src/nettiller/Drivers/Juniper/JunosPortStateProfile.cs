// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Juniper;

/// <summary>
/// The port-state profile of the Juniper Junos platform (<c>juniper_junos</c>).
/// </summary>
/// <remarks>
/// <para>
/// Port state: "Physical interface: ge-0/0/1, Enabled, Physical link is Up" / "..., Disabled, Physical link is Down" (or "Administratively down" on some releases). The candidate is shared between
/// sessions and a change takes effect with a commit.
/// </para>
/// </remarks>
internal static class JunosPortStateProfile
{
	/// <summary>Gets the profile.</summary>
	/// <value>An immutable profile that validates clean.</value>
	internal static PortStateProfile Value { get; } = new()
	{
		StatusCommand = "show interfaces {interface}",
		DiagnosticCommands =
		[
			"show interfaces {interface}",
			"show interfaces descriptions {interface}",
			"show interfaces diagnostics optics {interface}",
			"show poe interface {interface}",
			"show lldp neighbors interface {interface}",
			"show interfaces {interface} extensive",
			"show log messages | match {interface} | last 50",
		],
		ShutdownCommands = ["set interfaces {interface} disable"],
		NoShutdownCommands = ["delete interfaces {interface} disable"],
		AdminDownPatterns = [@"^Physical interface: \S+, (?:Disabled|Administratively down)\b"],
		OperUpPatterns = ["Physical link is Up"],
		OperDownPatterns = ["Physical link is Down"],
		NotFoundPatterns = ["error: device .* not found", "is not a valid interface name"],
		NamePattern = @"^Physical interface: (?<name>[^,\s]+),",
	};
}
