// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.PaloAlto;

/// <summary>
/// The port-state profile of the Palo Alto PAN-OS platform (<c>paloalto_panos</c>).
/// </summary>
/// <remarks>
/// <para>
/// Port state, diagnostics only: the link-state wording of PAN-OS was not verified against a real device, so the profile lists no change line and no state pattern. The one pattern it has recognises the reply for an
/// interface the firewall does not have, <c>Server error : Interface '...' not found</c>, recorded on a PAN-OS 12.1.4 virtual firewall.
/// </para>
/// </remarks>
internal static class PanOsPortStateProfile
{
	/// <summary>Gets the profile.</summary>
	/// <value>An immutable profile that validates clean.</value>
	internal static PortStateProfile Value { get; } = new()
	{
		StatusCommand = "show interface {interface}",
		DiagnosticCommands =
		[
			"show interface {interface}",
			"show counter interface {interface}",
			"show lldp neighbors {interface}",
		],
		NotFoundPatterns = [@"Server error : Interface '[^'\r\n]*' not found"],
		SupportsRemediation = false,
	};
}
