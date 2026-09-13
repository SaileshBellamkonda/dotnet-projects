// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// The port-state profile of the Cisco IOS XR platform (<c>cisco_xr</c>).
/// </summary>
/// <remarks>
/// <para>
/// Port state: IOS XR mirrors the wording of classic IOS for "show interfaces", and a change takes effect with a commit.
/// </para>
/// </remarks>
internal static class CiscoXrPortStateProfile
{
	/// <summary>Gets the profile.</summary>
	/// <value>An immutable profile that validates clean.</value>
	internal static PortStateProfile Value { get; } = new()
	{
		StatusCommand = "show interfaces {interface}",
		DiagnosticCommands =
		[
			"show interfaces {interface}",
			"show controllers {interface} stats",
			"show lldp neighbors {interface} detail",
			"show cdp neighbors {interface} detail",
			"show logging | include {interface}",
		],
		ShutdownCommands = ["interface {interface}", "shutdown"],
		NoShutdownCommands = ["interface {interface}", "no shutdown"],
		AdminDownPatterns = ["administratively down"],
		OperUpPatterns = ["line protocol is up"],
		OperDownPatterns = ["line protocol is down"],
		NotFoundPatterns = ["Invalid interface", CiscoPortStatePatterns.INVALID_INPUT, CiscoPortStatePatterns.AMBIGUOUS_COMMAND],
		NamePattern = CiscoPortStatePatterns.HEADER_NAME,
	};
}
