// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// Tests of the search below a container, and of the grid cell, tree item, text editor, and tab strip members.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SapGuiControlsTests
{
	private static FakeComNode Node(string id, SapGuiComponentType type, string name, bool container = false) =>
		FakeComNode.Component(id, type).WithValue("Name", name).WithValue("ContainerType", container);

	private static FakeComNode Shell(FakeSessionHarness harness, string subType) => harness.Add("shell", FakeComNode.Component("shell", SapGuiComponentType.Shell, subType));

	private static void Record(FakeComNode node, List<string> calls, params string[] methods)
	{
		foreach (string method in methods)
		{
			node.WithMethod(
				method,
				args =>
				{
					calls.Add($"{method}({string.Join(',', args)})");
					return true;
				});
		}
	}

	/// <summary>
	/// Verifies that every matching descendant is returned in order, filtered by type and name, and that the others are released.
	/// </summary>
	[Fact]
	public void FindAll_FiltersDescendantsByTypeAndName()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		FakeComNode inner = Node("wnd[0]/usr/sub/txtA", SapGuiComponentType.TextField, "A");
		FakeComNode subscreen = Node("wnd[0]/usr/sub", SapGuiComponentType.SimpleContainer, "SUB", container: true).WithChildren(inner);
		FakeComNode other = Node("wnd[0]/usr/txtB", SapGuiComponentType.TextField, "B");
		harness.Add("wnd[0]", FakeComNode.Component("wnd[0]", SapGuiComponentType.MainWindow).WithChildren(subscreen, other));

		// Act
		IReadOnlyList<ISapGuiTextField> fields = harness.Session.FindAll<ISapGuiTextField>();
		IReadOnlyList<ISapGuiComponent> named = harness.Session.FindAll<ISapGuiComponent>("a");

		// Assert
		Assert.Equal(["wnd[0]/usr/sub/txtA", "wnd[0]/usr/txtB"], fields.Select(static field => field.Id));
		Assert.Equal("wnd[0]/usr/sub/txtA", Assert.Single(named).Id);
		Assert.Equal(2, harness.Dispatcher.ReleaseCount(subscreen));
		Assert.Equal(1, harness.Dispatcher.ReleaseCount(other));
	}

	/// <summary>
	/// Verifies the grid cell members.
	/// </summary>
	[Fact]
	public void GridView_CellMembers_CallSap()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		List<string> calls = [];
		Record(Shell(harness, "GridView"), calls, "GetCellChangeable", "GetCellCheckBoxChecked", "ModifyCheckBox", "TriggerModified", "PressButton", "SelectAll");
		ISapGuiGridView grid = harness.Session.FindById<ISapGuiGridView>("shell");

		// Act
		Assert.True(grid.IsCellChangeable(1, "C"));
		Assert.True(grid.IsCheckBoxChecked(2, "C"));
		grid.SetCheckBox(3, "C", isChecked: true);
		grid.PressCellButton(4, "C");
		grid.SelectAll();

		// Assert
		Assert.Equal(["GetCellChangeable(1,C)", "GetCellCheckBoxChecked(2,C)", "ModifyCheckBox(3,C,True)", "TriggerModified()", "PressButton(4,C)", "SelectAll()"], calls);
	}

	/// <summary>
	/// Verifies the tree item members.
	/// </summary>
	[Fact]
	public void Tree_ItemMembers_CallSap()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		List<string> calls = [];
		FakeComNode shell = Shell(harness, "Tree");
		Record(shell, calls, "SelectItem", "DoubleClickItem", "PressButton", "ClickLink", "GetCheckBoxState", "ChangeCheckbox");
		shell.WithMethod("GetColumnNames", _ => FakeComNode.Collection(["C1", "C2"]));
		ISapGuiTree tree = harness.Session.FindById<ISapGuiTree>("shell");

		// Act
		IReadOnlyList<string> columns = tree.GetColumnNames();
		tree.SelectItem("n", "C1");
		tree.DoubleClickItem("n", "C1");
		tree.PressItemButton("n", "C1");
		tree.ClickItemLink("n", "C1");
		Assert.True(tree.IsItemChecked("n", "C1"));
		tree.SetItemChecked("n", "C1", isChecked: false);

		// Assert
		Assert.Equal(["C1", "C2"], columns);
		Assert.Equal(["SelectItem(n,C1)", "DoubleClickItem(n,C1)", "PressButton(n,C1)", "ClickLink(n,C1)", "GetCheckBoxState(n,C1)", "ChangeCheckbox(n,C1,False)"], calls);
	}

	/// <summary>
	/// Verifies that a text editor shell reads lines and places a selection.
	/// </summary>
	[Fact]
	public void TextEdit_ReadsLinesAndSelects()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		List<string> calls = [];
		FakeComNode shell = Shell(harness, "TextEdit").WithValue("LineCount", 3).WithMethod("GetLineText", args => $"line {args[0]}");
		Record(shell, calls, "SetSelectionIndexes");
		ISapGuiTextEdit editor = harness.Session.FindById<ISapGuiTextEdit>("shell");

		// Act
		editor.SetSelection(1, 4);

		// Assert
		Assert.Equal(3, editor.LineCount);
		Assert.Equal("line 2", editor.GetLineText(2));
		Assert.Equal(["SetSelectionIndexes(1,4)"], calls);
		Assert.Throws<ArgumentOutOfRangeException>(() => editor.SetSelection(4, 1));
	}

	/// <summary>
	/// Verifies that a tab strip lists its tabs, reports the selected one, and selects a tab by title.
	/// </summary>
	[Fact]
	public void TabStrip_ListsAndSelectsTabsByTitle()
	{
		// Arrange
		using FakeSessionHarness harness = new();
		List<string> calls = [];
		FakeComNode head = new FakeComNode("head").WithValue("Text", "Header ");
		FakeComNode items = new FakeComNode("items").WithValue("Text", "Items");
		Record(items, calls, "Select");
		harness.Add("tabs", FakeComNode.Component("tabs", SapGuiComponentType.TabStrip).WithChildren(head, items).WithValue("SelectedTab", head));
		ISapGuiTabStrip strip = harness.Session.FindById<ISapGuiTabStrip>("tabs");

		// Act
		strip.SelectTab("items");

		// Assert
		Assert.Equal(["Header", "Items"], strip.TabTitles);
		Assert.Equal("Header", strip.SelectedTab);
		Assert.Equal(["Select()"], calls);
		Assert.Throws<SapGuiComponentNotFoundException>(() => strip.SelectTab("Missing"));
	}
}
