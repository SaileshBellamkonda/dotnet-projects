// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Components;

/// <summary>
/// The open value help (F4) of a field.
/// </summary>
/// <remarks>
/// <para>
/// Hit lists shown as a grid or as a list of text lines are read. A list of text lines is returned as it is shown, so it can begin with heading lines.
/// </para>
/// </remarks>
public interface ISapGuiValueHelp
{
	/// <summary>
	/// Gets the title of the value help window.
	/// </summary>
	/// <value>The title.</value>
	string Title { get; }

	/// <summary>
	/// Gets the column titles of a grid hit list.
	/// </summary>
	/// <value>The titles; empty for a list of text lines.</value>
	IReadOnlyList<string> ColumnTitles { get; }

	/// <summary>
	/// Reads the hit list.
	/// </summary>
	/// <returns>One list of cell texts for each row.</returns>
	IReadOnlyList<IReadOnlyList<string>> ReadRows();

	/// <summary>
	/// Chooses a row, which closes the value help and fills the field.
	/// </summary>
	/// <param name="row">The zero-based row, as <see cref="ReadRows"/> returns them.</param>
	void SelectRow(int row);

	/// <summary>
	/// Closes the value help without a choice.
	/// </summary>
	void Cancel();
}
