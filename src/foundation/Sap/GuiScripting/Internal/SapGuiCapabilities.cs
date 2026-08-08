// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// The capabilities of the validated SAP GUI releases.
/// </summary>
/// <remarks>
/// <para>
/// Every release in the validated range 8.00 through 8.10 offers table, tree, and toolbar controls, so all features are reported as available. The first release-specific
/// feature would be derived from the attached version here.
/// </para>
/// </remarks>
internal sealed class SapGuiCapabilities : ISapGuiCapabilities
{
	/// <inheritdoc />
	public bool SupportsTableControl => true;

	/// <inheritdoc />
	public bool SupportsTreeControl => true;

	/// <inheritdoc />
	public bool SupportsToolbarControl => true;
}
