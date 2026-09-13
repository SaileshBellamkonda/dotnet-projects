// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Arista;

/// <summary>
/// The port-state profile of the Arista EOS platform (<c>arista_eos</c>).
/// </summary>
/// <remarks>
/// <para>
/// Port state: EOS mirrors the wording of classic IOS for "show interfaces"; a port whose link is down may print "line protocol is notpresent (notconnect)" instead of "down".
/// </para>
/// </remarks>
internal static class AristaPortStateProfile
{
	/// <summary>An abbreviation the device cannot resolve to one command: never read as a link that is down, so a bounce is never attempted on it.</summary>
	/// <remarks>The Cisco-style profiles of the profiles package keep their own copy of the text; the frozen port-state vectors hold the text of each profile, and a test of the aggregate tests compares this copy with the profile of a Cisco platform, so a change to either copy fails there.</remarks>
	private const string AMBIGUOUS_COMMAND = @"%\s*(?:Ambiguous|Incomplete) command";

	/// <summary>The rejection of a command by the IOS-style CLI.</summary>
	/// <remarks>The Cisco-style profiles of the profiles package keep their own copy of the text; see <see cref="AMBIGUOUS_COMMAND"/>.</remarks>
	private const string INVALID_INPUT = @"%\s*Invalid input detected";

	/// <summary>The leading <c>&lt;name&gt; is ...</c> line of the IOS-style <c>show interfaces</c> output.</summary>
	/// <remarks>The Cisco-style profiles of the profiles package keep their own copy of the text; see <see cref="AMBIGUOUS_COMMAND"/>.</remarks>
	private const string HEADER_NAME = @"^(?<name>\S+) is ";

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
			"show interfaces {interface} phy detail",
			"show interfaces {interface} transceiver detail",
			"show lldp neighbors {interface} detail",
			"show logging | include {interface}",
		],
		ShutdownCommands = ["interface {interface}", "shutdown"],
		NoShutdownCommands = ["interface {interface}", "no shutdown"],
		AdminDownPatterns = ["is administratively down"],
		OperUpPatterns = ["line protocol is up"],
		OperDownPatterns = ["line protocol is (?:down|notpresent)"],
		ErrDisabledPatterns = ["err-disabled"],
		NotFoundPatterns = ["Invalid interface", INVALID_INPUT, AMBIGUOUS_COMMAND],
		NamePattern = HEADER_NAME,
	};
}
