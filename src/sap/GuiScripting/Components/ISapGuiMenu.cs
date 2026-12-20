// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Components;

/// <summary>
/// An entry of the menu bar or of a menu.
/// </summary>
/// <remarks>
/// <para>
/// Selecting a menu entry usually triggers a server round-trip.
/// </para>
/// </remarks>
public interface ISapGuiMenu : ISapGuiComponent
{
	/// <summary>
	/// Selects the menu entry.
	/// </summary>
	[SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "Mirrors the SAP GUI member name.")]
	void Select();
}
