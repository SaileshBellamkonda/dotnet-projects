// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Sap.GuiScripting.Testing.Internal;

namespace GoldBull.Sap.GuiScripting.Testing;

/// <summary>
/// A table control of a mocked screen, which is read page by page as in SAP GUI.
/// </summary>
public sealed class SapGuiMockTable : SapGuiMockElement
{
	private readonly string[] _titles;
	private readonly List<string[]> _rows = [];
	private readonly SortedSet<int> _selected = [];
	private int _position;

	internal SapGuiMockTable(string id, string[] columnTitles)
		: base(id, SapGuiComponentType.TableControl)
	{
		_titles = [.. columnTitles];
	}

	/// <summary>Gets the number of rows.</summary>
	/// <value>The count.</value>
	public int RowCount => _rows.Count;

	/// <summary>Gets or sets the number of rows that are on screen at once.</summary>
	/// <value>The default is 10.</value>
	public int VisibleRowCount { get; set; } = 10;

	/// <summary>Gets the selected rows.</summary>
	/// <value>Zero-based row numbers.</value>
	public IReadOnlyCollection<int> SelectedRows => _selected;

	private int MaximumPosition => Math.Max(RowCount - VisibleRowCount, 0);

	/// <summary>Adds a row.</summary>
	/// <param name="values">One value per column; missing values are empty.</param>
	/// <returns>This table.</returns>
	public SapGuiMockTable AddRow(params string[] values)
	{
		ArgumentNullException.ThrowIfNull(values);
		_rows.Add([.. Enumerable.Range(0, _titles.Length).Select(index => index < values.Length ? values[index] : string.Empty)]);
		return this;
	}

	/// <summary>Gets the value of a cell.</summary>
	/// <param name="row">The zero-based row.</param>
	/// <param name="column">The zero-based column.</param>
	/// <returns>The value.</returns>
	public string Cell(int row, int column) => _rows[row][column];

	internal override object? Get(MockElementCall call) => call.Member switch
	{
		"RowCount" => RowCount,
		"VisibleRowCount" => VisibleRowCount,
		"Columns" => new MockCollection([.. _titles.Select(static title => new MockValues(new() { ["Title"] = title }))]),
		"VerticalScrollbar" => new MockScrollbar(() => _position, value => _position = Math.Clamp(value, 0, MaximumPosition), () => MaximumPosition),
		_ => base.Get(call),
	};

	internal override object? Call(MockElementCall call)
	{
		switch (call.Member)
		{
			case "GetCell":
				int row = _position + call.NumberArgument(0);
				int column = call.NumberArgument(1);
				if (row >= RowCount || column >= _titles.Length)
				{
					throw call.InvalidArgument("there is no such cell.");
				}

				return new MockValues(
					new() { ["Text"] = _rows[row][column] },
					(_, value) =>
					{
						_rows[row][column] = MockComObject.Text(value);
						call.Input(string.Create(CultureInfo.InvariantCulture, $"{row},{column}={_rows[row][column]}"));
					});
			case "GetAbsoluteRow":
				int absolute = call.NumberArgument(0);
				if (absolute < 0 || absolute >= RowCount)
				{
					throw call.InvalidArgument($"the table has {RowCount} rows.");
				}

				return new MockValues(
					new() { ["Selected"] = _selected.Contains(absolute) },
					(_, value) =>
					{
						if (MockComObject.Flag(value))
						{
							_selected.Add(absolute);
						}
						else
						{
							_selected.Remove(absolute);
						}
					});
			default:
				return base.Call(call);
		}
	}
}
