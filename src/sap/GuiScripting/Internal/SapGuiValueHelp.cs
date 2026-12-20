// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// The value help popup of a session.
/// </summary>
/// <remarks>
/// <para>
/// Every member reads the popup that is open now, because SAP GUI replaces its objects on each round-trip.
/// </para>
/// </remarks>
internal sealed class SapGuiValueHelp(SapGuiSession session) : ISapGuiValueHelp
{
	/// <inheritdoc />
	public string Title => Popup.Title;

	/// <inheritdoc />
	public IReadOnlyList<string> ColumnTitles
	{
		get
		{
			ISapGuiGridView? grid = FindGrid();
			return grid is null ? [] : [.. grid.ColumnNames.Select(grid.GetColumnTitle)];
		}
	}

	private ISapGuiPopup Popup => session.GetPopup() ?? throw session.Failed(new SapGuiException("The value help is not open."));

	private string UserArea => SapGuiContextMenu.UserAreaOf(Popup.Id);

	/// <inheritdoc />
	public IReadOnlyList<IReadOnlyList<string>> ReadRows()
	{
		ISapGuiGridView? grid = FindGrid();
		if (grid is null)
		{
			return [.. ReadLines().Select(static line => (IReadOnlyList<string>)[.. line.Select(static label => label.Text)])];
		}

		IReadOnlyList<string> columns = grid.ColumnNames;
		return [.. grid.ReadRows(columns).Select(row => (IReadOnlyList<string>)[.. columns.Select(column => row[column])])];
	}

	/// <inheritdoc />
	public void SelectRow(int row)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(row);

		ISapGuiGridView? grid = FindGrid();
		if (grid is not null)
		{
			ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, grid.RowCount);
			grid.SetCurrentCell(row, grid.ColumnNames[0]);
			grid.SelectRows([row]);
			session.PressEnter();
			return;
		}

		List<List<ISapGuiLabel>> lines = ReadLines();
		ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, lines.Count);
		lines[row][0].SetFocus();
		// F2 is "Choose" in a list, as a double click is.
		session.SendVKey(SapGuiVKey.F2);
	}

	/// <inheritdoc />
	public void Cancel() => Popup.Cancel();

	private ISapGuiGridView? FindGrid() => session.FindAll<ISapGuiGridView>(rootId: UserArea) is [var grid, ..] ? grid : null;

	// A list shows each cell as a label; the labels of one row share their character row.
	private List<List<ISapGuiLabel>> ReadLines() =>
	[
		.. session.FindAll<ISapGuiLabel>(rootId: UserArea)
			.Select(label => (Label: label, Com: ((SapGuiComponent)label).ComObject))
			.Select(item => (item.Label, Row: session.Dispatcher.GetInt32(item.Com, SapGuiMembers.CHAR_TOP), Column: session.Dispatcher.GetInt32(item.Com, SapGuiMembers.CHAR_LEFT)))
			.GroupBy(static item => item.Row)
			.OrderBy(static line => line.Key)
			.Select(static line => line.OrderBy(static item => item.Column).Select(static item => item.Label).ToList()),
	];
}
