// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Testing;

/// <summary>
/// Tests of context menus and value helps through the library.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SapGuiMockMenuAndValueHelpTests
{
	/// <summary>
	/// Verifies that the menu of a field, a grid cell and a tree node is listed and that an entry can be selected by code or by text.
	/// </summary>
	[Fact]
	public void ContextMenu_IsListedAndSelected()
	{
		// Arrange
		using SapGuiMock sap = new();
		sap.Home.TextField("usr/ctxtMATNR").AddContextMenuItem("OPT", "Options");
		SapGuiMockGrid grid = sap.Home.Grid("usr/cntlGRID1/shellcont/shell", "MATNR");
		grid.AddRow("A").AddContextMenuItem("&FILTER", "Set filter");
		SapGuiMockTree tree = sap.Home.Tree("usr/cntlTREE/shellcont/shell");
		tree.AddNode("N1", "Root");
		tree.AddContextMenuItem("EREF", "Refresh");
		ISapGuiSession session = sap.OpenSession();

		// Act
		ISapGuiContextMenu field = session.FindById("wnd[0]/usr/ctxtMATNR").ShowContextMenu();
		field.SelectItemByText("Options");
		ISapGuiContextMenu cell = session.FindById<ISapGuiGridView>("wnd[0]/usr/cntlGRID1/shellcont/shell").ShowCellContextMenu(0, "MATNR");
		cell.SelectItem("&FILTER");
		session.FindById<ISapGuiTree>("wnd[0]/usr/cntlTREE/shellcont/shell").ShowNodeContextMenu("N1").SelectItem("EREF");

		// Assert
		Assert.Equal(["Options"], field.Items.Select(static item => item.Text));
		Assert.Equal("&FILTER", Assert.Single(cell.Items).FunctionCode);
		sap.Verify(SapGuiMockAction.Select("usr/ctxtMATNR", "OPT"), SapGuiMockTimes.Once);
		sap.Verify(SapGuiMockAction.Select("usr/cntlGRID1/shellcont/shell", "&FILTER"), SapGuiMockTimes.Once);
		sap.Verify(SapGuiMockAction.Select("usr/cntlTREE/shellcont/shell", "EREF"), SapGuiMockTimes.Once);
	}

	/// <summary>
	/// Verifies that an unknown entry and an unknown tree node are refused.
	/// </summary>
	[Fact]
	public void ContextMenu_RefusesWhatDoesNotExist()
	{
		// Arrange
		using SapGuiMock sap = new();
		sap.Home.TextField("usr/ctxtMATNR").AddContextMenuItem("OPT", "Options");
		sap.Home.Tree("usr/cntlTREE/shellcont/shell").AddNode("N1", "Root");
		ISapGuiSession session = sap.OpenSession();

		// Act and assert
		ISapGuiContextMenu menu = session.FindById("wnd[0]/usr/ctxtMATNR").ShowContextMenu();
		Assert.Throws<SapGuiException>(() => menu.SelectItem("NONE"));
		Assert.ThrowsAny<SapGuiException>(() => session.FindById<ISapGuiTree>("wnd[0]/usr/cntlTREE/shellcont/shell").ShowNodeContextMenu("N9"));
	}

	/// <summary>
	/// Verifies that a value help is read and that choosing a row fills the field.
	/// </summary>
	[Fact]
	public void ValueHelp_IsReadAndChosen()
	{
		// Arrange
		using SapGuiMock sap = new();
		SapGuiMockElement printer = sap.Home.TextField("usr/ctxtPRINTER");
		printer.ValueHelp("LNAME", "KNAME").Title("LNAME", "Device").AddRow("LP01", "lp1").AddRow("LP02", "lp2");
		ISapGuiSession session = sap.OpenSession();

		// Act
		ISapGuiValueHelp help = session.FindById<ISapGuiTextField>("wnd[0]/usr/ctxtPRINTER").OpenValueHelp();
		IReadOnlyList<string> titles = help.ColumnTitles;
		IReadOnlyList<IReadOnlyList<string>> rows = help.ReadRows();
		help.SelectRow(1);

		// Assert
		Assert.Equal(["Device", "KNAME"], titles);
		Assert.Equal(["LP01", "LP02"], rows.Select(static row => row[0]));
		Assert.Equal("LP02", printer.Text);
		Assert.Null(session.GetPopup());
		sap.Verify(SapGuiMockAction.Input("usr/ctxtPRINTER", "LP02"), SapGuiMockTimes.Once);
	}

	/// <summary>
	/// Verifies that cancelling a value help leaves the field alone, and that a field without one raises.
	/// </summary>
	[Fact]
	public void ValueHelp_CanBeCancelledAndIsNotEverywhere()
	{
		// Arrange
		using SapGuiMock sap = new();
		SapGuiMockElement printer = sap.Home.TextField("usr/ctxtPRINTER", "KEEP");
		printer.ValueHelp("LNAME").AddRow("LP01");
		sap.Home.TextField("usr/txtPLAIN");
		ISapGuiSession session = sap.OpenSession();

		// Act
		session.FindById<ISapGuiTextField>("wnd[0]/usr/ctxtPRINTER").OpenValueHelp().Cancel();

		// Assert
		Assert.Equal("KEEP", printer.Text);
		Assert.Null(session.GetPopup());
		Assert.Throws<SapGuiException>(() => session.FindById<ISapGuiTextField>("wnd[0]/usr/txtPLAIN").OpenValueHelp());
	}
}
