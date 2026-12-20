// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Components;

/// <summary>
/// An ALV grid control.
/// </summary>
/// <remarks>
/// <para>
/// Columns are addressed by their technical name, which is independent of the logon language; <see cref="GetColumnTitle"/> returns the displayed title. Rows are zero-based.
/// </para>
/// <para>
/// <see cref="ReadRows"/> reads every row, including rows outside the visible area, by scrolling the grid. It restores the scroll position afterwards and never changes the
/// selection.
/// </para>
/// </remarks>
public interface ISapGuiGridView : ISapGuiComponent
{
	/// <summary>
	/// Gets the number of rows in the grid.
	/// </summary>
	/// <value>The total row count, not only the visible rows.</value>
	int RowCount { get; }

	/// <summary>
	/// Gets the technical names of the columns.
	/// </summary>
	/// <value>The column names in display order.</value>
	IReadOnlyList<string> ColumnNames { get; }

	/// <summary>
	/// Gets the displayed title of a column.
	/// </summary>
	/// <param name="column">The technical column name.</param>
	/// <returns>The title, in the logon language.</returns>
	string GetColumnTitle(string column);

	/// <summary>
	/// Gets the value of a cell.
	/// </summary>
	/// <param name="row">The zero-based row index.</param>
	/// <param name="column">The technical column name.</param>
	/// <returns>The cell value as displayed.</returns>
	string GetCellValue(int row, string column);

	/// <summary>
	/// Reads the rows of the grid.
	/// </summary>
	/// <param name="columns">The technical names of the columns to read, or <see langword="null"/> to read all columns.</param>
	/// <returns>One dictionary per row that maps each column name to the cell value, in row order.</returns>
	IReadOnlyList<IReadOnlyDictionary<string, string>> ReadRows(IReadOnlyList<string>? columns = null);

	/// <summary>
	/// Finds the first row whose cell has a given value.
	/// </summary>
	/// <param name="column">The technical column name.</param>
	/// <param name="value">The value to look for.</param>
	/// <returns>The zero-based index of the first matching row, or -1 when none matches.</returns>
	int FindRow(string column, string value);

	/// <summary>
	/// Selects rows and clears any previous row selection.
	/// </summary>
	/// <param name="rows">The zero-based indexes of the rows to select.</param>
	void SelectRows(IEnumerable<int> rows);

	/// <summary>
	/// Moves the current cell.
	/// </summary>
	/// <param name="row">The zero-based row index.</param>
	/// <param name="column">The technical column name.</param>
	void SetCurrentCell(int row, string column);

	/// <summary>
	/// Clicks a cell.
	/// </summary>
	/// <param name="row">The zero-based row index.</param>
	/// <param name="column">The technical column name.</param>
	void Click(int row, string column);

	/// <summary>
	/// Double-clicks a cell.
	/// </summary>
	/// <param name="row">The zero-based row index.</param>
	/// <param name="column">The technical column name.</param>
	void DoubleClick(int row, string column);

	/// <summary>
	/// Changes the value of a cell and reports the change to SAP.
	/// </summary>
	/// <param name="row">The zero-based row index.</param>
	/// <param name="column">The technical column name.</param>
	/// <param name="value">The new value.</param>
	void ModifyCell(int row, string column, string value);

	/// <summary>
	/// Presses a button of the grid toolbar.
	/// </summary>
	/// <param name="functionCode">The function code of the button.</param>
	void PressToolbarButton(string functionCode);

	/// <summary>
	/// Selects an entry of the grid context menu.
	/// </summary>
	/// <param name="functionCode">The function code of the entry.</param>
	void SelectContextMenuItem(string functionCode);

	/// <summary>
	/// Determines whether a cell accepts input.
	/// </summary>
	/// <param name="row">The zero-based row index.</param>
	/// <param name="column">The column name.</param>
	/// <returns><see langword="true"/> when the cell can be changed; otherwise, <see langword="false"/>.</returns>
	bool IsCellChangeable(int row, string column);

	/// <summary>
	/// Determines whether the check box in a cell is checked.
	/// </summary>
	/// <param name="row">The zero-based row index.</param>
	/// <param name="column">The column name.</param>
	/// <returns><see langword="true"/> when it is checked; otherwise, <see langword="false"/>.</returns>
	bool IsCheckBoxChecked(int row, string column);

	/// <summary>
	/// Checks or clears the check box in a cell.
	/// </summary>
	/// <param name="row">The zero-based row index.</param>
	/// <param name="column">The column name.</param>
	/// <param name="isChecked"><see langword="true"/> to check the box.</param>
	void SetCheckBox(int row, string column, bool isChecked);

	/// <summary>
	/// Presses the button in a cell.
	/// </summary>
	/// <param name="row">The zero-based row index.</param>
	/// <param name="column">The column name.</param>
	void PressCellButton(int row, string column);

	/// <summary>
	/// Selects all rows and columns.
	/// </summary>
	void SelectAll();

	/// <summary>
	/// Makes a cell current and opens its context menu.
	/// </summary>
	/// <param name="row">The zero-based row.</param>
	/// <param name="column">The technical column name.</param>
	/// <returns>The menu.</returns>
	ISapGuiContextMenu ShowCellContextMenu(int row, string column);
}
