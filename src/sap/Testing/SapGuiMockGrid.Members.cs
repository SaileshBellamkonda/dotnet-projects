// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Sap.GuiScripting.Testing.Internal;

namespace GoldBull.Sap.GuiScripting.Testing;

public sealed partial class SapGuiMockGrid
{
	internal override object? Get(MockElementCall call) => call.Member switch
	{
		"RowCount" => RowCount,
		"VisibleRowCount" => VisibleRowCount,
		"FirstVisibleRow" => FirstVisibleRow,
		"ColumnOrder" => new MockCollection([.. _columns]),
		"SelectedRows" => RowList(_selected),
		_ => base.Get(call),
	};

	internal override void Set(MockElementCall call, object? value)
	{
		switch (call.Member)
		{
			case "FirstVisibleRow":
				FirstVisibleRow = MockComObject.Number(value);
				break;
			case "SelectedRows":
				_selected = [.. MockComObject.Text(value).Split(',', StringSplitOptions.RemoveEmptyEntries).Select(static row => int.Parse(row, CultureInfo.InvariantCulture))];
				break;
			default:
				base.Set(call, value);
				break;
		}
	}

	internal override object? Call(MockElementCall call)
	{
		switch (call.Member)
		{
			case "GetDisplayedColumnTitle":
				string column = _columns[ColumnArgument(call, 0)];
				return _titles.GetValueOrDefault(column, column);
			case "GetCellValue":
				return _rows[RowArgument(call)][ColumnArgument(call, 1)];
			case "GetCellChangeable":
				RowArgument(call);
				return !_readOnly.Contains(_columns[ColumnArgument(call, 1)]);
			case "GetCellCheckBoxChecked":
				return string.Equals(_rows[RowArgument(call)][ColumnArgument(call, 1)], "X", StringComparison.Ordinal);
			case "ModifyCell":
				Write(call, call.TextArgument(2));
				return null;
			case "ModifyCheckBox":
				Write(call, MockComObject.Flag(call.Args[2]) ? "X" : string.Empty);
				return null;
			case "TriggerModified":
				return null;
			case "SetCurrentCell":
				(CurrentRow, CurrentColumn) = (RowArgument(call), _columns[ColumnArgument(call, 1)]);
				return null;
			case "Click":
				call.RoundTrip(SapGuiMockAction.Click(call.FullId, CellName(call)));
				return null;
			case "DoubleClick":
				call.RoundTrip(SapGuiMockAction.DoubleClick(call.FullId, CellName(call)));
				return null;
			case "PressButton":
				call.RoundTrip(SapGuiMockAction.Press(call.FullId, CellName(call)));
				return null;
			case "PressToolbarButton":
				call.RoundTrip(SapGuiMockAction.Press(call.FullId, call.TextArgument(0)));
				return null;
			case "SelectContextMenuItem":
				call.RoundTrip(SapGuiMockAction.Select(call.FullId, call.TextArgument(0)));
				return null;
			case "SelectAll":
				_selected = [.. Enumerable.Range(0, _rows.Count)];
				return null;
			default:
				return base.Call(call);
		}
	}

	private static string RowList(IEnumerable<int> rows) => string.Join(',', rows.Select(static row => row.ToString(CultureInfo.InvariantCulture)));

	private int RowArgument(MockElementCall call)
	{
		int row = call.NumberArgument(0);
		return row >= 0 && row < _rows.Count ? row : throw call.InvalidArgument($"the grid has {_rows.Count} rows.");
	}

	private int ColumnArgument(MockElementCall call, int argument)
	{
		int index = Array.IndexOf(_columns, call.TextArgument(argument));
		return index >= 0 ? index : throw call.InvalidArgument($"the grid has no column '{call.TextArgument(argument)}'.");
	}

	private string CellName(MockElementCall call) => string.Create(CultureInfo.InvariantCulture, $"{RowArgument(call)},{_columns[ColumnArgument(call, 1)]}");

	private void Write(MockElementCall call, string value)
	{
		string cell = CellName(call);
		int column = ColumnArgument(call, 1);
		if (_readOnly.Contains(_columns[column]))
		{
			throw new SapGuiException($"The cell {cell} of '{call.FullId}' is not changeable.") { MemberName = call.Member };
		}

		_rows[RowArgument(call)][column] = value;
		call.Input($"{cell}={value}");
	}
}
