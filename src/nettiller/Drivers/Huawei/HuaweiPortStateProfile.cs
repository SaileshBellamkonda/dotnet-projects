// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Huawei;

/// <summary>
/// The port-state profile of the Huawei VRP platform (<c>huawei</c>).
/// </summary>
/// <remarks>
/// <para>
/// Port state: "GigabitEthernet0/0/1 current state : Administratively DOWN" / "Line protocol current state : UP"; "current state : ERROR DOWN" for a port that the platform disabled (a loop or a
/// storm-control violation), which is not an operator's shutdown.
/// </para>
/// <para>
/// <c>huawei_vrpv8</c> has the same profile: the CLI convention is the same, and the commit that VRPv8 needs is derived from its commit model, so the description of that platform holds this instance as well.
/// </para>
/// </remarks>
internal static class HuaweiPortStateProfile
{
	/// <summary>Gets the profile.</summary>
	/// <value>An immutable profile that validates clean.</value>
	internal static PortStateProfile Value { get; } = new()
	{
		StatusCommand = "display interface {interface}",
		DiagnosticCommands =
		[
			"display interface {interface}",
			"display interface description {interface}",
			"display transceiver interface {interface} verbose",
			"display poe power-state interface {interface}",
			"display lldp neighbor interface {interface}",
			"display logbuffer | include {interface}",
		],
		ShutdownCommands = ["interface {interface}", "shutdown"],
		NoShutdownCommands = ["interface {interface}", "undo shutdown"],
		AdminDownPatterns = [@"current state\s*:\s*Administratively\s*DOWN"],
		OperUpPatterns = [@"Line protocol current state\s*:\s*UP"],
		OperDownPatterns = [@"Line protocol current state\s*:\s*DOWN"],
		ErrDisabledPatterns = [@"current state\s*:\s*ERROR DOWN"],
		NotFoundPatterns = ["Wrong parameter found", "Unrecognized command found"],
		NamePattern = @"^(?<name>\S+) current state\s*:",
	};
}
