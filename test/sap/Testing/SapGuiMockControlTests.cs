// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Testing;

/// <summary>
/// Tests of the controls of a <see cref="SapGuiMockScreen"/> through the typed components of the library.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SapGuiMockControlTests
{
	private const string GRID_ID = "wnd[0]/usr/cntlGRID1/shellcont/shell";

	/// <summary>
	/// Verifies that a grid is read and searched across pages, edited, selected and driven by its toolbar.
	/// </summary>
	[Fact]
	public void Grid_IsReadEditedAndDriven()
	{
		// Arrange
		using SapGuiMock sap = new();
		SapGuiMockGrid grid = sap.Home.Grid("usr/cntlGRID1/shellcont/shell", "MATNR", "MENGE", "DONE").Title("MATNR", "Material").ReadOnly("MATNR");
		grid.VisibleRowCount = 2;
		grid.AddRow("A", "1").AddRow("B", "2").AddRow("C", "3");
		ISapGuiGridView view = sap.OpenSession().FindById<ISapGuiGridView>(GRID_ID);

		// Act
		IReadOnlyList<IReadOnlyDictionary<string, string>> rows = view.ReadRows();
		int found = view.FindRow("MATNR", "C");
		view.ModifyCell(1, "MENGE", "20");
		view.SetCheckBox(1, "DONE", isChecked: true);
		view.SelectRows([2, 0]);
		view.PressToolbarButton("&SAVE");
		view.DoubleClick(found, "MATNR");

		// Assert
		Assert.Equal(["A", "B", "C"], rows.Select(static row => row["MATNR"]));
		Assert.Equal("Material", view.GetColumnTitle("MATNR"));
		Assert.Equal("20", grid.Cell(1, "MENGE"));
		Assert.True(view.IsCheckBoxChecked(1, "DONE"));
		Assert.Equal([0, 2], grid.SelectedRows);
		Assert.False(view.IsCellChangeable(0, "MATNR"));
		Assert.Throws<SapGuiException>(() => view.ModifyCell(0, "MATNR", "Z"));
		sap.Verify(SapGuiMockAction.Press(GRID_ID, "&SAVE"), SapGuiMockTimes.Once);
		sap.Verify(SapGuiMockAction.DoubleClick(GRID_ID, "2,MATNR"), SapGuiMockTimes.Once);
	}

	/// <summary>
	/// Verifies that a table control is read over several pages and that a row can be selected.
	/// </summary>
	[Fact]
	public void Table_IsReadAcrossPages()
	{
		// Arrange
		using SapGuiMock sap = new();
		SapGuiMockTable table = sap.Home.Table("usr/tblITEMS", "Item", "Text");
		for (int item = 0; item < 25; item++)
		{
			table.AddRow(item.ToString(CultureInfo.InvariantCulture), "x");
		}

		ISapGuiTableControl control = sap.OpenSession().FindById<ISapGuiTableControl>("wnd[0]/usr/tblITEMS");

		// Act
		IReadOnlyList<IReadOnlyList<string>> rows = control.ReadRows();
		control.SelectRow(22);

		// Assert
		Assert.Equal(25, rows.Count);
		Assert.Equal("24", rows[24][0]);
		Assert.Equal(["Item", "Text"], control.ColumnTitles);
		Assert.Equal([22], table.SelectedRows);
	}

	/// <summary>
	/// Verifies that fields, check boxes, radio buttons and combo boxes keep what is written into them.
	/// </summary>
	[Fact]
	public void InputControls_KeepTheirValues()
	{
		// Arrange
		using SapGuiMock sap = new();
		SapGuiMockElement check = sap.Home.CheckBox("usr/chkTEST", "Test run");
		SapGuiMockElement first = sap.Home.RadioButton("usr/radA", "A", isSelected: true);
		SapGuiMockElement second = sap.Home.RadioButton("usr/radB", "B");
		SapGuiMockComboBox combo = sap.Home.ComboBox("usr/cmbUNIT", "Unit").AddEntry("KG", "Kilogram").AddEntry("G", "Gram");
		sap.Home.TextField("usr/txtLOCKED", "fixed").IsChangeable = false;
		ISapGuiSession session = sap.OpenSession();

		// Act
		session.FindByLabel<ISapGuiCheckBox>("Test run").IsSelected = true;
		session.FindById<ISapGuiRadioButton>("wnd[0]/usr/radB").Select();
		ISapGuiComboBox unit = session.FindByLabel<ISapGuiComboBox>("Unit");
		unit.Value = "Gram";

		// Assert
		Assert.True(check.IsSelected);
		Assert.False(first.IsSelected);
		Assert.True(second.IsSelected);
		Assert.Equal("G", combo.SelectedKey);
		Assert.Equal([new SapGuiComboBoxEntry("KG", "Kilogram"), new SapGuiComboBoxEntry("G", "Gram")], unit.Entries);
		Assert.Throws<SapGuiException>(() => unit.Key = "LB");
		Assert.Throws<SapGuiException>(() => session.FindById<ISapGuiTextField>("wnd[0]/usr/txtLOCKED").Text = "other");
		Assert.Equal(2, session.FindAll<ISapGuiRadioButton>().Count);
	}

	/// <summary>
	/// Verifies that trees, tabs, toolbars, menus and text editors answer the library.
	/// </summary>
	[Fact]
	public void TreeTabsToolbarMenuAndEditor_AreDriven()
	{
		// Arrange
		using SapGuiMock sap = new();
		SapGuiMockTree tree = sap.Home.Tree("usr/cntlTREE/shellcont/shell").AddNode("1", "Root").AddNode("2", "Child", "1").SetItem("2", "COL", "value");
		sap.Home.Tab("usr/tabsMAIN/tabpONE", "One").IsSelected = true;
		sap.Home.Tab("usr/tabsMAIN/tabpTWO", "Two");
		sap.Home.Toolbar("usr/cntlBAR/shellcont/shell", "REFRESH", "PRINT");
		sap.Home.Menu("mbar/menu[0]", "System");
		sap.Home.TextEditor("usr/cntlEDIT/shellcont/shell", "first\nsecond");
		ISapGuiSession session = sap.OpenSession();
		ISapGuiTree shown = session.FindById<ISapGuiTree>("wnd[0]/usr/cntlTREE/shellcont/shell");
		ISapGuiTabStrip tabs = session.FindById<ISapGuiTabStrip>("wnd[0]/usr/tabsMAIN");
		ISapGuiToolbarControl toolbar = session.FindById<ISapGuiToolbarControl>("wnd[0]/usr/cntlBAR/shellcont/shell");
		ISapGuiTextEdit editor = session.FindById<ISapGuiTextEdit>("wnd[0]/usr/cntlEDIT/shellcont/shell");

		// Act
		string key = shown.FindNodeKeyByPath(@"1\1");
		shown.ExpandNode("1");
		shown.DoubleClickNode(key);
		shown.SetItemChecked(key, "COL", isChecked: true);
		tabs.SelectTab("Two");
		toolbar.PressButton("REFRESH");
		session.FindById<ISapGuiMenu>("wnd[0]/mbar/menu[0]").Select();

		// Assert
		Assert.Equal("2", key);
		Assert.Equal(["1", "2"], shown.GetAllNodeKeys());
		Assert.Equal("value", shown.GetItemText(key, "COL"));
		Assert.True(tree.IsExpanded("1"));
		Assert.True(shown.IsItemChecked(key, "COL"));
		Assert.Equal(key, shown.SelectedNode);
		Assert.Equal(["One", "Two"], tabs.TabTitles);
		Assert.Equal("Two", tabs.SelectedTab);
		Assert.Equal(["REFRESH", "PRINT"], toolbar.ButtonIds);
		Assert.Equal(2, editor.LineCount);
		Assert.Equal("second", editor.GetLineText(1));
		sap.Verify(SapGuiMockAction.DoubleClick("usr/cntlTREE/shellcont/shell", "2"));
		sap.Verify(SapGuiMockAction.Press("usr/cntlBAR/shellcont/shell", "REFRESH"));
		sap.Verify(SapGuiMockAction.Select("mbar/menu[0]"));
	}
}
