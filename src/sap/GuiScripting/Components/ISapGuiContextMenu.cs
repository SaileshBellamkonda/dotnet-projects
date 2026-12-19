// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Components;

/// <summary>
/// An open context menu.
/// </summary>
/// <remarks>
/// <para>
/// Select an entry right after opening the menu; another action on the session closes it.
/// </para>
/// </remarks>
public interface ISapGuiContextMenu
{
	/// <summary>
	/// Gets the entries of the menu.
	/// </summary>
	/// <value>The entries in menu order.</value>
	IReadOnlyList<SapGuiContextMenuItem> Items { get; }

	/// <summary>
	/// Selects an entry by its function code.
	/// </summary>
	/// <param name="functionCode">The function code.</param>
	void SelectItem(string functionCode);

	/// <summary>
	/// Selects an entry by its text, which depends on the logon language.
	/// </summary>
	/// <param name="text">The text of the entry.</param>
	void SelectItemByText(string text);
}
