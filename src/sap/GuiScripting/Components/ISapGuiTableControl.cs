// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Components;

/// <summary>
/// A classic table control.
/// </summary>
/// <remarks>
/// <para>
/// A table control shows only a window of its rows. <see cref="ReadRows"/> scrolls through all rows and looks the control up again by ID after each scroll, because the
/// scroll invalidates the references into the control.
/// </para>
/// </remarks>
public interface ISapGuiTableControl : ISapGuiComponent
{
	/// <summary>
	/// Gets the number of rows in the table.
	/// </summary>
	/// <value>
	/// The row count that SAP GUI reports. It can exceed the number of rows that <see cref="ReadRows"/> returns, because SAP GUI counts the empty lines behind the
	/// last row of a scrollable table.
	/// </value>
	int RowCount { get; }

	/// <summary>
	/// Gets the titles of the columns.
	/// </summary>
	/// <value>The column titles in display order, in the logon language.</value>
	IReadOnlyList<string> ColumnTitles { get; }

	/// <summary>
	/// Reads the rows of the table.
	/// </summary>
	/// <returns>One list of cell values per row, in column order.</returns>
	/// <remarks>
	/// <para>
	/// The read scrolls through the table and stops behind the last row that has cells.
	/// </para>
	/// </remarks>
	IReadOnlyList<IReadOnlyList<string>> ReadRows();

	/// <summary>
	/// Selects a row.
	/// </summary>
	/// <param name="absoluteRow">The zero-based row index within the whole table.</param>
	void SelectRow(int absoluteRow);
}
