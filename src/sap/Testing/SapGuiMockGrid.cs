// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Sap.GuiScripting.Testing.Internal;

namespace GoldBull.Sap.GuiScripting.Testing;

/// <summary>
/// An ALV grid of a mocked screen.
/// </summary>
/// <remarks>
/// <para>
/// A check box cell is checked when it holds <c>X</c>. Actions name a cell as <c>row,column</c> with a zero-based row.
/// </para>
/// </remarks>
public sealed partial class SapGuiMockGrid : SapGuiMockElement
{
	private readonly string[] _columns;
	private readonly Dictionary<string, string> _titles = new(StringComparer.Ordinal);
	private readonly HashSet<string> _readOnly = new(StringComparer.Ordinal);
	private readonly List<string[]> _rows = [];
	private List<int> _selected = [];

	internal SapGuiMockGrid(string id, string[] columns)
		: base(id, SapGuiComponentType.Shell)
	{
		SubType = "GridView";
		_columns = [.. columns];
	}

	/// <summary>Gets the number of rows.</summary>
	/// <value>The count.</value>
	public int RowCount => _rows.Count;

	/// <summary>Gets or sets the number of rows that are on screen at once.</summary>
	/// <value>The default is 20.</value>
	public int VisibleRowCount { get; set; } = 20;

	/// <summary>Gets the selected rows.</summary>
	/// <value>Zero-based row numbers.</value>
	public IReadOnlyList<int> SelectedRows => _selected;

	/// <summary>Gets the row of the current cell.</summary>
	/// <value>The row, or -1 before a cell was chosen.</value>
	public int CurrentRow { get; private set; } = -1;

	/// <summary>Gets the column of the current cell.</summary>
	/// <value>The column, or an empty string before a cell was chosen.</value>
	public string CurrentColumn { get; private set; } = string.Empty;

	private int FirstVisibleRow { get; set; }

	internal string FirstColumn => _columns[0];

	/// <summary>Adds a row.</summary>
	/// <param name="values">One value per column; missing values are empty.</param>
	/// <returns>This grid.</returns>
	/// <exception cref="ArgumentException">Thrown when there are more values than columns.</exception>
	public SapGuiMockGrid AddRow(params string[] values)
	{
		ArgumentNullException.ThrowIfNull(values);
		if (values.Length > _columns.Length)
		{
			throw new ArgumentException($"The grid has {_columns.Length} columns.", nameof(values));
		}

		string[] row = new string[_columns.Length];
		for (int index = 0; index < row.Length; index++)
		{
			row[index] = index < values.Length ? values[index] : string.Empty;
		}

		_rows.Add(row);
		return this;
	}

	/// <summary>Gets the value of a cell.</summary>
	/// <param name="row">The zero-based row.</param>
	/// <param name="column">The technical column name.</param>
	/// <returns>The value.</returns>
	public string Cell(int row, string column) => _rows[row][IndexOf(column)];

	/// <summary>Sets the value of a cell.</summary>
	/// <param name="row">The zero-based row.</param>
	/// <param name="column">The technical column name.</param>
	/// <param name="value">The value.</param>
	public void SetCell(int row, string column, string value)
	{
		ArgumentNullException.ThrowIfNull(value);
		_rows[row][IndexOf(column)] = value;
	}

	/// <summary>Sets the title shown above a column; it is the column name by default.</summary>
	/// <param name="column">The technical column name.</param>
	/// <param name="title">The title.</param>
	/// <returns>This grid.</returns>
	public SapGuiMockGrid Title(string column, string title)
	{
		ArgumentNullException.ThrowIfNull(title);
		_titles[_columns[IndexOf(column)]] = title;
		return this;
	}

	/// <summary>Makes columns refuse input.</summary>
	/// <param name="columns">The technical column names.</param>
	/// <returns>This grid.</returns>
	public SapGuiMockGrid ReadOnly(params string[] columns)
	{
		ArgumentNullException.ThrowIfNull(columns);
		foreach (string column in columns)
		{
			_readOnly.Add(_columns[IndexOf(column)]);
		}

		return this;
	}

	internal void ResetSelection()
	{
		_selected = [];
		(CurrentRow, CurrentColumn) = (-1, string.Empty);
	}

	private int IndexOf(string column)
	{
		int index = Array.IndexOf(_columns, column);
		return index >= 0 ? index : throw new ArgumentException($"The grid has no column '{column}'.", nameof(column));
	}
}
