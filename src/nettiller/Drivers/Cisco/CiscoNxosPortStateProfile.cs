// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// The port-state profile of the Cisco NX-OS platform (<c>cisco_nxos</c>).
/// </summary>
/// <remarks>
/// <para>
/// Port state: "Ethernet1/1 is down (Administratively down)" / "... is up"; the header line only, so "admin state is up" on a down port never matches.
/// </para>
/// </remarks>
internal static class CiscoNxosPortStateProfile
{
	/// <summary>Gets the profile.</summary>
	/// <value>An immutable profile that validates clean.</value>
	internal static PortStateProfile Value { get; } = new()
	{
		StatusCommand = "show interface {interface}",
		DiagnosticCommands =
		[
			"show interface {interface}",
			"show interface {interface} description",
			"show interface {interface} counters errors",
			"show interface {interface} status",
			"show interface {interface} transceiver details",
			"show lldp neighbors interface {interface} detail",
			"show cdp neighbors interface {interface} detail",
			"show logging logfile | include {interface}",
		],
		ShutdownCommands = ["interface {interface}", "shutdown"],
		NoShutdownCommands = ["interface {interface}", "no shutdown"],
		AdminDownPatterns = ["[Aa]dministratively down"],
		OperUpPatterns = [@"^\S+ is up\b"],
		OperDownPatterns = [@"^\S+ is down\b"],
		ErrDisabledPatterns = ["err-disabled"],
		NotFoundPatterns = ["Invalid interface", "Invalid range", CiscoPortStatePatterns.AMBIGUOUS_COMMAND],
		NamePattern = CiscoPortStatePatterns.UP_DOWN_HEADER_NAME,
	};
}
