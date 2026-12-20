// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// The late-bound <see cref="ISapGuiGridView"/>.
/// </summary>
/// <remarks>
/// <para>
/// Reading all rows scrolls the grid by pages through <c>FirstVisibleRow</c> so that rows outside the visible area are loaded, and then restores the scroll position. The
/// row selection is never touched by a read.
/// </para>
/// </remarks>
internal sealed class SapGuiGridView : SapGuiComponent, ISapGuiGridView
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SapGuiGridView"/> class.
	/// </summary>
	/// <param name="session">The session that tracks the COM object.</param>
	/// <param name="comObject">The component COM object.</param>
	/// <param name="componentType">The component type that SAP GUI reported.</param>
	internal SapGuiGridView(SapGuiSession session, object comObject, SapGuiComponentType componentType)
		: base(session, comObject, componentType)
	{
	}

	/// <inheritdoc />
	public int RowCount => Dispatcher.GetInt32(ComObject, SapGuiMembers.ROW_COUNT);

	/// <inheritdoc />
	public IReadOnlyList<string> ColumnNames => Dispatcher.ReadStrings(Dispatcher.GetProperty(ComObject, SapGuiMembers.COLUMN_ORDER));

	/// <inheritdoc />
	public string GetColumnTitle(string column)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(column);

		return Convert.ToString(Dispatcher.Invoke(ComObject, SapGuiMembers.GET_DISPLAYED_COLUMN_TITLE, column), CultureInfo.InvariantCulture) ?? string.Empty;
	}

	/// <inheritdoc />
	public string GetCellValue(int row, string column)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(row);
		ArgumentException.ThrowIfNullOrWhiteSpace(column);

		return Convert.ToString(Dispatcher.Invoke(ComObject, SapGuiMembers.GET_CELL_VALUE, row, column), CultureInfo.InvariantCulture) ?? string.Empty;
	}

	/// <inheritdoc />
	public IReadOnlyList<IReadOnlyDictionary<string, string>> ReadRows(IReadOnlyList<string>? columns = null)
	{
		IReadOnlyList<string> names = columns ?? ColumnNames;
		List<IReadOnlyDictionary<string, string>> rows = [];
		ForEachRow(row =>
		{
			Dictionary<string, string> values = new(names.Count, StringComparer.Ordinal);
			foreach (string name in names)
			{
				values[name] = GetCellValue(row, name);
			}

			rows.Add(values);
			return false;
		});

		return rows;
	}

	/// <inheritdoc />
	public int FindRow(string column, string value)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(column);
		ArgumentNullException.ThrowIfNull(value);

		int found = -1;
		ForEachRow(row =>
		{
			if (!string.Equals(GetCellValue(row, column), value, StringComparison.Ordinal))
			{
				return false;
			}

			found = row;
			return true;
		});

		return found;
	}

	/// <inheritdoc />
	public void SelectRows(IEnumerable<int> rows)
	{
		ArgumentNullException.ThrowIfNull(rows);

		string selection = string.Join(',', rows.Distinct().Order().Select(static row => row.ToString(CultureInfo.InvariantCulture)));
		Dispatcher.SetProperty(ComObject, SapGuiMembers.SELECTED_ROWS, selection);
		WaitReady();
	}

	/// <inheritdoc />
	public void SetCurrentCell(int row, string column)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(row);
		ArgumentException.ThrowIfNullOrWhiteSpace(column);

		Dispatcher.Invoke(ComObject, SapGuiMembers.SET_CURRENT_CELL, row, column);
		WaitReady();
	}

	private protected override string ContextMenuMember => SapGuiMembers.CONTEXT_MENU;

	/// <inheritdoc />
	public ISapGuiContextMenu ShowCellContextMenu(int row, string column)
	{
		SetCurrentCell(row, column);
		return ShowContextMenu();
	}

	/// <inheritdoc />
	public void Click(int row, string column)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(row);
		ArgumentException.ThrowIfNullOrWhiteSpace(column);

		Dispatcher.Invoke(ComObject, SapGuiMembers.CLICK, row, column);
		WaitReady();
	}

	/// <inheritdoc />
	public void DoubleClick(int row, string column)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(row);
		ArgumentException.ThrowIfNullOrWhiteSpace(column);

		Dispatcher.Invoke(ComObject, SapGuiMembers.DOUBLE_CLICK, row, column);
		WaitReady();
	}

	/// <inheritdoc />
	public void ModifyCell(int row, string column, string value)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(row);
		ArgumentException.ThrowIfNullOrWhiteSpace(column);
		ArgumentNullException.ThrowIfNull(value);

		Dispatcher.Invoke(ComObject, SapGuiMembers.MODIFY_CELL, row, column, value);
		Dispatcher.Invoke(ComObject, SapGuiMembers.TRIGGER_MODIFIED);
		WaitReady();
	}

	/// <inheritdoc />
	public void PressToolbarButton(string functionCode)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(functionCode);

		Dispatcher.Invoke(ComObject, SapGuiMembers.PRESS_TOOLBAR_BUTTON, functionCode);
		WaitReady();
	}

	/// <inheritdoc />
	public void SelectContextMenuItem(string functionCode)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(functionCode);

		Dispatcher.Invoke(ComObject, SapGuiMembers.SELECT_CONTEXT_MENU_ITEM, functionCode);
		WaitReady();
	}

	/// <inheritdoc />
	public bool IsCellChangeable(int row, string column) => ReadCellFlag(SapGuiMembers.GET_CELL_CHANGEABLE, row, column);

	/// <inheritdoc />
	public bool IsCheckBoxChecked(int row, string column) => ReadCellFlag(SapGuiMembers.GET_CELL_CHECK_BOX_CHECKED, row, column);

	/// <inheritdoc />
	public void SetCheckBox(int row, string column, bool isChecked)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(row);
		ArgumentException.ThrowIfNullOrWhiteSpace(column);

		Dispatcher.Invoke(ComObject, SapGuiMembers.MODIFY_CHECK_BOX, row, column, isChecked);
		Dispatcher.Invoke(ComObject, SapGuiMembers.TRIGGER_MODIFIED);
		WaitReady();
	}

	/// <inheritdoc />
	public void PressCellButton(int row, string column)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(row);
		ArgumentException.ThrowIfNullOrWhiteSpace(column);

		Dispatcher.Invoke(ComObject, SapGuiMembers.PRESS_BUTTON, row, column);
		WaitReady();
	}

	/// <inheritdoc />
	public void SelectAll()
	{
		Dispatcher.Invoke(ComObject, SapGuiMembers.SELECT_ALL);
		WaitReady();
	}

	private bool ReadCellFlag(string member, int row, string column)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(row);
		ArgumentException.ThrowIfNullOrWhiteSpace(column);

		return Convert.ToBoolean(Dispatcher.Invoke(ComObject, member, row, column), CultureInfo.InvariantCulture);
	}

	private void ForEachRow(Func<int, bool> visit)
	{
		int total = RowCount;
		if (total <= 0)
		{
			return;
		}

		int pageSize = Math.Max(Dispatcher.GetInt32(ComObject, SapGuiMembers.VISIBLE_ROW_COUNT), 1);
		int originalFirstRow = Dispatcher.GetInt32(ComObject, SapGuiMembers.FIRST_VISIBLE_ROW);
		try
		{
			for (int start = 0; start < total; start += pageSize)
			{
				Dispatcher.SetProperty(ComObject, SapGuiMembers.FIRST_VISIBLE_ROW, start);
				WaitReady();

				int end = Math.Min(start + pageSize, total);
				for (int row = start; row < end; row++)
				{
					if (visit(row))
					{
						return;
					}
				}
			}
		}
		finally
		{
			Dispatcher.SetProperty(ComObject, SapGuiMembers.FIRST_VISIBLE_ROW, originalFirstRow);
		}
	}
}
