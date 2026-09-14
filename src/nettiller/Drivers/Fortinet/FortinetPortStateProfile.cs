// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Fortinet;

/// <summary>
/// The port-state profile of the Fortinet FortiOS platform (<c>fortinet</c>).
/// </summary>
/// <remarks>
/// <para>
/// Port state, diagnostics only: the link-state commands and the wording of FortiOS were not verified against a real device, so the profile lists no change line and no state pattern. On a unit with virtual
/// domains the driver types both commands inside <c>config global</c>. <c>diagnose netlink interface list</c> is not listed: FortiOS 8.0.3 rejects it.
/// </para>
/// </remarks>
internal static class FortinetPortStateProfile
{
	/// <summary>Gets the profile.</summary>
	/// <value>An immutable profile that validates clean.</value>
	internal static PortStateProfile Value { get; } = new()
	{
		StatusCommand = "get system interface physical {interface}",
		DiagnosticCommands =
		[
			"get system interface physical {interface}",
			"diagnose hardware deviceinfo nic {interface}",
		],
		SupportsRemediation = false,
	};
}
