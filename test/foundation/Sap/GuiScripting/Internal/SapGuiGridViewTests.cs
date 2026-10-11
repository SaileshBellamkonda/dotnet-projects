// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// Tests of <see cref="SapGuiGridView"/> over a fake grid: paging through <c>FirstVisibleRow</c>, restoring the scroll position, and leaving the selection untouched.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The harness owns the session and disposes it.")]
public sealed class SapGuiGridViewTests
{
	private static readonly string[] _columns = ["A", "B"];

	private static SapGuiGridView NewGrid(FakeSessionHarness harness, GridProbe probe) => new(harness.Session, probe.Node, SapGuiComponentType.Shell);

	/// <summary>
	/// Verifies that all rows are read page by page, that each row is read while it is on the visible page, that the scroll position is restored, and that the selection is
	/// not touched.
	/// </summary>
	[Fact]
	public void ReadRows_ScrollsByPagesAndRestoresTheScrollPosition()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		GridProbe probe = new(rowCount: 25, visibleRows: 10, firstRow: 7);
		SapGuiGridView grid = NewGrid(harness, probe);

		// Act
		IReadOnlyList<IReadOnlyDictionary<string, string>> rows = grid.ReadRows();

		// Assert
		Assert.Equal(25, rows.Count);
		Assert.Equal("A0", rows[0]["A"]);
		Assert.Equal("B24", rows[24]["B"]);
		Assert.Equal([0, 10, 20, 7], probe.Scrolls);
		Assert.Equal(7, probe.FirstRow);
		Assert.All(probe.Reads, static read => Assert.InRange(read.Row, read.FirstRow, read.FirstRow + 9));
		Assert.Equal(0, harness.Dispatcher.CallCount("set SelectedRows"));
	}

	/// <summary>
	/// Verifies that an empty grid is read without scrolling.
	/// </summary>
	[Fact]
	public void ReadRows_EmptyGrid_ReturnsNothingAndDoesNotScroll()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		GridProbe probe = new(rowCount: 0, visibleRows: 10, firstRow: 0);

		// Act
		IReadOnlyList<IReadOnlyDictionary<string, string>> rows = NewGrid(harness, probe).ReadRows();

		// Assert
		Assert.Empty(rows);
		Assert.Empty(probe.Scrolls);
	}

	/// <summary>
	/// Verifies that only the requested columns are read and that the column order is not queried.
	/// </summary>
	[Fact]
	public void ReadRows_ColumnSubset_ReadsOnlyThoseColumns()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		GridProbe probe = new(rowCount: 3, visibleRows: 10, firstRow: 0);

		// Act
		IReadOnlyList<IReadOnlyDictionary<string, string>> rows = NewGrid(harness, probe).ReadRows(["B"]);

		// Assert
		Assert.Equal(3, rows.Count);
		Assert.All(rows, static row => Assert.Equal(["B"], row.Keys));
		Assert.Equal(0, harness.Dispatcher.CallCount("get ColumnOrder"));
	}

	/// <summary>
	/// Verifies that a grid that reports no visible rows is paged one row at a time.
	/// </summary>
	[Fact]
	public void ReadRows_NoVisibleRowsReported_PagesOneRowAtATime()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		GridProbe probe = new(rowCount: 3, visibleRows: 0, firstRow: 4);

		// Act
		IReadOnlyList<IReadOnlyDictionary<string, string>> rows = NewGrid(harness, probe).ReadRows();

		// Assert
		Assert.Equal(3, rows.Count);
		Assert.Equal([0, 1, 2, 4], probe.Scrolls);
	}

	/// <summary>
	/// Verifies that the scroll position is restored when a read fails half way.
	/// </summary>
	[Fact]
	public void ReadRows_ReadFails_StillRestoresTheScrollPosition()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		GridProbe probe = new(rowCount: 25, visibleRows: 10, firstRow: 3) { FailAtRow = 12 };

		// Act
		Assert.Throws<SapGuiException>(() => NewGrid(harness, probe).ReadRows());

		// Assert
		Assert.Equal(3, probe.FirstRow);
	}

	/// <summary>
	/// Verifies that a row is found by the value of a column, that the search stops at the first match, and that a missing value gives -1.
	/// </summary>
	[Fact]
	public void FindRow_ReturnsTheFirstMatchingRowAndStopsThere()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		GridProbe probe = new(rowCount: 25, visibleRows: 10, firstRow: 0);
		SapGuiGridView grid = NewGrid(harness, probe);

		// Act
		int found = grid.FindRow("B", "B12");
		int readsAtMatch = probe.Reads.Count;
		int missing = grid.FindRow("B", "nope");

		// Assert
		Assert.Equal(12, found);
		Assert.Equal(13, readsAtMatch);
		Assert.Equal(-1, missing);
		Assert.Equal(0, probe.FirstRow);
	}

	/// <summary>
	/// Verifies that the selection is written as a sorted, de-duplicated list.
	/// </summary>
	[Fact]
	public void SelectRows_WritesASortedDistinctList()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		GridProbe probe = new(rowCount: 10, visibleRows: 10, firstRow: 0);

		// Act
		NewGrid(harness, probe).SelectRows([5, 1, 3, 1]);

		// Assert
		Assert.Equal("1,3,5", probe.Selection);
	}

	/// <summary>
	/// Verifies that modifying a cell notifies SAP GUI of the change after it writes the value.
	/// </summary>
	[Fact]
	public void ModifyCell_WritesTheValueThenTriggersModified()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		GridProbe probe = new(rowCount: 10, visibleRows: 10, firstRow: 0);

		// Act
		NewGrid(harness, probe).ModifyCell(2, "A", "new");

		// Assert
		Assert.True(harness.Dispatcher.Calls.IndexOf("invoke ModifyCell") < harness.Dispatcher.Calls.IndexOf("invoke TriggerModified"));
		Assert.Equal((2, "A", "new"), probe.Modified);
	}

	/// <summary>
	/// Verifies that the cell and toolbar actions reach SAP GUI.
	/// </summary>
	[Fact]
	public void CellAndToolbarActions_CallSapGui()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		GridProbe probe = new(rowCount: 10, visibleRows: 10, firstRow: 0);
		SapGuiGridView grid = NewGrid(harness, probe);

		// Act
		grid.SetCurrentCell(1, "A");
		grid.Click(1, "A");
		grid.DoubleClick(1, "A");
		grid.PressToolbarButton("&NAVIGATE");
		grid.SelectContextMenuItem("&FILTER");

		// Assert
		Assert.Equal(1, harness.Dispatcher.CallCount("invoke SetCurrentCell"));
		Assert.Equal(1, harness.Dispatcher.CallCount("invoke Click"));
		Assert.Equal(1, harness.Dispatcher.CallCount("invoke DoubleClick"));
		Assert.Equal(1, harness.Dispatcher.CallCount("invoke PressToolbarButton"));
		Assert.Equal(1, harness.Dispatcher.CallCount("invoke SelectContextMenuItem"));
	}

	/// <summary>
	/// Verifies the argument checks.
	/// </summary>
	[Fact]
	public void Members_InvalidArguments_Throw()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		SapGuiGridView grid = NewGrid(harness, new GridProbe(rowCount: 1, visibleRows: 1, firstRow: 0));

		// Act & Assert
		Assert.Throws<ArgumentOutOfRangeException>(() => grid.GetCellValue(-1, "A"));
		Assert.Throws<ArgumentException>(() => grid.GetCellValue(0, " "));
		Assert.Throws<ArgumentNullException>(() => grid.SelectRows(null!));
		Assert.Throws<ArgumentNullException>(() => grid.FindRow("A", null!));
	}

	/// <summary>
	/// Verifies that the column names and titles are read.
	/// </summary>
	[Fact]
	public void ColumnNames_And_GetColumnTitle_ReadTheGrid()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		SapGuiGridView grid = NewGrid(harness, new GridProbe(rowCount: 1, visibleRows: 1, firstRow: 0));

		// Act & Assert
		Assert.Equal(_columns, grid.ColumnNames);
		Assert.Equal("Title of A", grid.GetColumnTitle("A"));
		Assert.Equal(1, grid.RowCount);
	}

	/// <summary>A fake grid that records how it is scrolled and read.</summary>
	private sealed class GridProbe
	{
		private readonly int _rowCount;

		internal GridProbe(int rowCount, int visibleRows, int firstRow)
		{
			_rowCount = rowCount;
			FirstRow = firstRow;
			Node = FakeComNode.Component("grid", SapGuiComponentType.Shell, "GridView")
				.WithValue("RowCount", rowCount)
				.WithValue("VisibleRowCount", visibleRows)
				.WithGetter("FirstVisibleRow", _ => FirstRow)
				.WithSetter(
					"FirstVisibleRow",
					value =>
					{
						FirstRow = Convert.ToInt32(value, CultureInfo.InvariantCulture);
						Scrolls.Add(FirstRow);
					})
				.WithGetter("ColumnOrder", _ => FakeComNode.Collection([.. _columns]))
				.WithMethod("GetCellValue", ReadCell)
				.WithMethod("GetDisplayedColumnTitle", args => $"Title of {args[0]}")
				.WithSetter("SelectedRows", value => Selection = (string?)value)
				.WithMethod("SetCurrentCell", _ => null)
				.WithMethod("Click", _ => null)
				.WithMethod("DoubleClick", _ => null)
				.WithMethod("PressToolbarButton", _ => null)
				.WithMethod("SelectContextMenuItem", _ => null)
				.WithMethod(
					"ModifyCell",
					args =>
					{
						Modified = ((int)args[0]!, (string)args[1]!, (string)args[2]!);
						return null;
					})
				.WithMethod("TriggerModified", _ => null);
		}

		internal FakeComNode Node { get; }

		internal int FirstRow { get; private set; }

		internal int? FailAtRow { get; init; }

		internal List<int> Scrolls { get; } = [];

		internal List<(int Row, int FirstRow)> Reads { get; } = [];

		internal string? Selection { get; private set; }

		internal (int Row, string Column, string Value)? Modified { get; private set; }

		private string ReadCell(object?[] args)
		{
			int row = (int)args[0]!;
			if (row >= _rowCount)
			{
				throw new SapGuiException("No such row.");
			}

			if (FailAtRow == row)
			{
				throw new SapGuiException("The grid failed.");
			}

			Reads.Add((row, FirstRow));
			return $"{args[1]}{row}";
		}
	}
}
