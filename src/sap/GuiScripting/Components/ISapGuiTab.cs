// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Components;

/// <summary>
/// A tab of a tab strip.
/// </summary>
/// <remarks>
/// <para>
/// A tab strip cannot be assigned a selected tab; select the tab itself instead.
/// </para>
/// </remarks>
public interface ISapGuiTab : ISapGuiComponent
{
	/// <summary>
	/// Selects the tab.
	/// </summary>
	[SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "Mirrors the SAP GUI member name.")]
	void Select();
}
