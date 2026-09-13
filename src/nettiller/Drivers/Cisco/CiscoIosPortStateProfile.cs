// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// The port-state profile of the Cisco IOS and IOS XE platform (<c>cisco_ios</c>).
/// </summary>
/// <remarks>
/// <para>
/// Port state: "GigabitEthernet0/1 is administratively down, line protocol is down" / "... is up, line protocol is up". The wireless controller shares this descriptor and has no profile.
/// </para>
/// </remarks>
internal static class CiscoIosPortStateProfile
{
	/// <summary>Gets the profile.</summary>
	/// <value>An immutable profile that validates clean.</value>
	internal static PortStateProfile Value { get; } = new()
	{
		StatusCommand = "show interfaces {interface}",
		DiagnosticCommands =
		[
			"show interfaces {interface}",
			"show interfaces {interface} description",
			"show interfaces {interface} counters errors",
			"show interfaces {interface} status",
			"show interfaces {interface} transceiver detail",
			"show power inline {interface} detail",
			"show lldp neighbors {interface} detail",
			"show cdp neighbors {interface} detail",
			"show logging | include {interface}",
		],
		ShutdownCommands = ["interface {interface}", "shutdown"],
		NoShutdownCommands = ["interface {interface}", "no shutdown"],
		AdminDownPatterns = ["is administratively down"],
		OperUpPatterns = ["line protocol is up"],
		OperDownPatterns = ["line protocol is down"],
		ErrDisabledPatterns = ["err-disabled"],
		NotFoundPatterns = ["Invalid interface", CiscoPortStatePatterns.INVALID_INPUT, CiscoPortStatePatterns.AMBIGUOUS_COMMAND],
		NamePattern = CiscoPortStatePatterns.HEADER_NAME,
		ExceptDeviceTypes = ["cisco_ioswlc"],
	};
}
