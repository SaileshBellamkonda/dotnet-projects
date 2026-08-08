// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Components;

/// <summary>
/// A toolbar control.
/// </summary>
/// <remarks>
/// <para>
/// Buttons are addressed by the ID that SAP assigns to them; the IDs are independent of the logon language.
/// </para>
/// </remarks>
public interface ISapGuiToolbarControl : ISapGuiComponent
{
	/// <summary>
	/// Gets the IDs of the buttons.
	/// </summary>
	/// <value>The button IDs in toolbar order.</value>
	IReadOnlyList<string> ButtonIds { get; }

	/// <summary>
	/// Presses a button.
	/// </summary>
	/// <param name="buttonId">The button ID.</param>
	void PressButton(string buttonId);

	/// <summary>
	/// Selects an entry of the drop-down menu of a button.
	/// </summary>
	/// <param name="buttonId">The ID of the menu entry.</param>
	void SelectMenuItem(string buttonId);
}
