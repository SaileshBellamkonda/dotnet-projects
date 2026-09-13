// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// The port-state profile of the Cisco ASA platform (<c>cisco_asa</c>).
/// </summary>
/// <remarks>
/// <para>
/// Port state: "Interface GigabitEthernet0/0 ..., is administratively down" / "line protocol is up"; the ASA has no err-disable concept.
/// </para>
/// </remarks>
internal static class CiscoAsaPortStateProfile
{
	/// <summary>Gets the profile.</summary>
	/// <value>An immutable profile that validates clean.</value>
	internal static PortStateProfile Value { get; } = new()
	{
		StatusCommand = "show interface {interface}",
		DiagnosticCommands =
		[
			"show interface {interface}",
			"show interface {interface} detail",
			"show logging | include {interface}",
		],
		ShutdownCommands = ["interface {interface}", "shutdown"],
		NoShutdownCommands = ["interface {interface}", "no shutdown"],
		AdminDownPatterns = ["is administratively down"],
		OperUpPatterns = ["line protocol is up"],
		OperDownPatterns = ["line protocol is down"],
		NotFoundPatterns = ["Invalid interface", CiscoPortStatePatterns.INVALID_INPUT, CiscoPortStatePatterns.AMBIGUOUS_COMMAND],
		NamePattern = @"^Interface (?<name>\S+)",
	};
}
