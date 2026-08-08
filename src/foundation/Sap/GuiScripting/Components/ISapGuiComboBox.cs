// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Components;

/// <summary>
/// A combo box (drop-down list).
/// </summary>
/// <remarks>
/// <para>
/// Select an entry by assigning <see cref="Key"/>, which is independent of the logon language, or <see cref="Value"/>, which is the displayed text.
/// </para>
/// </remarks>
/// <seealso cref="SapGuiComboBoxEntry"/>
public interface ISapGuiComboBox : ISapGuiComponent
{
	/// <summary>
	/// Gets or sets the key of the selected entry.
	/// </summary>
	/// <value>The technical key of the selected entry.</value>
	string Key { get; set; }

	/// <summary>
	/// Gets or sets the displayed text of the selected entry.
	/// </summary>
	/// <value>The text of the selected entry, in the logon language.</value>
	string Value { get; set; }

	/// <summary>
	/// Gets the entries of the list.
	/// </summary>
	/// <value>The entries in display order; empty when the list has none.</value>
	IReadOnlyList<SapGuiComboBoxEntry> Entries { get; }
}
