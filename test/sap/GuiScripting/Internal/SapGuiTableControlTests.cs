// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// Tests of <see cref="SapGuiTableControl"/> over a fake table whose component references go stale after every round-trip: paging through the vertical scrollbar, the end
/// of the rows, and the re-resolution of the table by its ID.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The harness owns the session and disposes it.")]
public sealed class SapGuiTableControlTests
{
	private const string TABLE_ID = "wnd[0]/usr/tblSAPLXXX";

	private static SapGuiTableControl NewTable(FakeSessionHarness harness, TableProbe probe)
	{
		harness.Node.WithMethod("FindById", _ => probe.NewTableNode());
		return new SapGuiTableControl(harness.Session, probe.NewTableNode(), SapGuiComponentType.TableControl);
	}

	/// <summary>
	/// Verifies that every row is read exactly once, in order, up to the last row that has cells, although the row count includes the lines behind it, and that the table is
	/// re-resolved after every page.
	/// </summary>
	[Fact]
	public void ReadRows_PagesThroughTheTableAndReResolvesAfterEveryPage()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		TableProbe probe = new(total: 25, visible: 10);
		SapGuiTableControl table = NewTable(harness, probe);

		// Act
		IReadOnlyList<IReadOnlyList<string>> rows = table.ReadRows();

		// Assert
		Assert.Equal(25, rows.Count);
		for (int row = 0; row < rows.Count; row++)
		{
			Assert.Equal([$"{row}:0", $"{row}:1"], rows[row]);
		}

		Assert.Equal([0, 10, 20], probe.ScrollPositions);
		Assert.Equal(3, probe.Resolves);
	}

	/// <summary>
	/// Verifies that an empty table is read without scrolling or re-resolving.
	/// </summary>
	[Fact]
	public void ReadRows_EmptyTable_ReturnsNothing()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		TableProbe probe = new(total: 0, visible: 10);

		// Act
		IReadOnlyList<IReadOnlyList<string>> rows = NewTable(harness, probe).ReadRows();

		// Assert
		Assert.Empty(rows);
		Assert.Equal(0, probe.Resolves);
	}

	/// <summary>
	/// Verifies that a table that shows no rows ends the read instead of looping.
	/// </summary>
	[Fact]
	public void ReadRows_NoVisibleRows_EndsTheRead()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		TableProbe probe = new(total: 5, visible: 0);

		// Act
		IReadOnlyList<IReadOnlyList<string>> rows = NewTable(harness, probe).ReadRows();

		// Assert
		Assert.Empty(rows);
	}

	/// <summary>
	/// Verifies that the column titles are read.
	/// </summary>
	[Fact]
	public void ColumnTitles_ReadsTheColumnHeaders()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		SapGuiTableControl table = NewTable(harness, new TableProbe(total: 1, visible: 1));

		// Act
		IReadOnlyList<string> titles = table.ColumnTitles;

		// Assert
		Assert.Equal(["Column 0", "Column 1"], titles);
	}

	/// <summary>
	/// Verifies that a row is selected by its absolute number after the table is scrolled to it, and that the row object is released.
	/// </summary>
	[Fact]
	public void SelectRow_ScrollsToTheRowAndSelectsIt()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		TableProbe probe = new(total: 25, visible: 10);
		SapGuiTableControl table = NewTable(harness, probe);

		// Act
		table.SelectRow(12);

		// Assert
		Assert.Equal([12], probe.ScrollPositions);
		Assert.Equal(true, probe.Rows[12].Get("Selected", []));
		Assert.Equal(1, harness.Dispatcher.ReleaseCount(probe.Rows[12]));
	}

	/// <summary>
	/// Verifies the argument check and the failure for a row that the table does not have.
	/// </summary>
	[Fact]
	public void SelectRow_InvalidOrMissingRow_Throws()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		TableProbe probe = new(total: 5, visible: 5) { HideRows = true };
		SapGuiTableControl table = NewTable(harness, probe);

		// Act & Assert
		Assert.Throws<ArgumentOutOfRangeException>(() => table.SelectRow(-1));
		Assert.Throws<SapGuiException>(() => table.SelectRow(2));
	}

	/// <summary>A fake table control that invalidates the reference it handed out before when it is resolved again.</summary>
	private sealed class TableProbe(int total, int visible)
	{
		private int _generation;

		internal List<int> ScrollPositions { get; } = [];

		internal Dictionary<int, FakeComNode> Rows { get; } = [];

		internal bool HideRows { get; init; }

		private int Maximum => Math.Max(total - 1, 0);

		[SuppressMessage("Usage", "CA2201:Do not raise reserved exception types", Justification = "Stands in for the error that SAP GUI raises.")]
		private FakeComNode Cell(int visibleRow, int column) =>
			Position + visibleRow < total
				? new FakeComNode("cell").WithValue("Text", $"{Position + visibleRow}:{column}")
				: throw new SapGuiException("The method got an invalid argument.", new COMException("The method got an invalid argument.", 613));

		internal int Resolves => _generation - 1;

		private int Position { get; set; }

		internal FakeComNode NewTableNode()
		{
			int generation = ++_generation;
			FakeComNode scrollbar = new FakeComNode("scrollbar")
				.WithGetter("Position", _ => Position)
				.WithValue("Maximum", Maximum)
				.WithSetter(
					"Position",
					value =>
					{
						int requested = Convert.ToInt32(value, CultureInfo.InvariantCulture);
						Position = requested <= Maximum ? requested : Position;
						ScrollPositions.Add(Position);
					});
			return FakeComNode.Component(TABLE_ID, SapGuiComponentType.TableControl)
				.WithGuard(
					() =>
					{
						if (generation != _generation)
						{
							throw new SapGuiException("The table reference is stale.");
						}
					})
				.WithValue("RowCount", total == 0 ? 0 : Maximum + visible)
				.WithValue("VisibleRowCount", visible)
				.WithGetter("Columns", _ => FakeComNode.Collection([new FakeComNode("c0").WithValue("Title", "Column 0"), new FakeComNode("c1").WithValue("Title", "Column 1")]))
				.WithValue("VerticalScrollbar", scrollbar)
				.WithMethod("GetCell", args => Cell((int)args[0]!, (int)args[1]!))
				.WithMethod("GetAbsoluteRow", args => HideRows ? null : Rows[(int)args[0]!] = new FakeComNode("row").WithProperty("Selected", false));
		}
	}
}
