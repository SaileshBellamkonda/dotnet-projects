// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Components;

/// <summary>
/// A tree control.
/// </summary>
/// <remarks>
/// <para>
/// Nodes are addressed by key, the identifier that SAP assigns to each node. Keys are stable for the lifetime of the tree; node texts depend on the logon language.
/// </para>
/// </remarks>
public interface ISapGuiTree : ISapGuiComponent
{
	/// <summary>
	/// Gets the key of the selected node.
	/// </summary>
	/// <value>The node key, or an empty string when no node is selected.</value>
	string SelectedNode { get; }

	/// <summary>
	/// Gets the keys of all nodes.
	/// </summary>
	/// <returns>The node keys in tree order.</returns>
	IReadOnlyList<string> GetAllNodeKeys();

	/// <summary>
	/// Gets the text of a node.
	/// </summary>
	/// <param name="nodeKey">The node key.</param>
	/// <returns>The node text.</returns>
	string GetNodeText(string nodeKey);

	/// <summary>
	/// Gets the text of an item of a node.
	/// </summary>
	/// <param name="nodeKey">The node key.</param>
	/// <param name="itemName">The name of the item, that is, the column.</param>
	/// <returns>The item text.</returns>
	string GetItemText(string nodeKey, string itemName);

	/// <summary>
	/// Finds the key of a node by its path.
	/// </summary>
	/// <param name="path">The node path as SAP defines it.</param>
	/// <returns>The node key.</returns>
	string FindNodeKeyByPath(string path);

	/// <summary>
	/// Expands a node.
	/// </summary>
	/// <param name="nodeKey">The node key.</param>
	void ExpandNode(string nodeKey);

	/// <summary>
	/// Collapses a node.
	/// </summary>
	/// <param name="nodeKey">The node key.</param>
	void CollapseNode(string nodeKey);

	/// <summary>
	/// Selects a node.
	/// </summary>
	/// <param name="nodeKey">The node key.</param>
	void SelectNode(string nodeKey);

	/// <summary>
	/// Double-clicks a node.
	/// </summary>
	/// <param name="nodeKey">The node key.</param>
	void DoubleClickNode(string nodeKey);

	/// <summary>
	/// Gets the names of the columns of a column tree.
	/// </summary>
	/// <returns>The names, which are the item names that the item members take.</returns>
	IReadOnlyList<string> GetColumnNames();

	/// <summary>
	/// Selects one item of a node.
	/// </summary>
	/// <param name="nodeKey">The node key.</param>
	/// <param name="itemName">The item (column) name.</param>
	void SelectItem(string nodeKey, string itemName);

	/// <summary>
	/// Double-clicks one item of a node.
	/// </summary>
	/// <param name="nodeKey">The node key.</param>
	/// <param name="itemName">The item (column) name.</param>
	void DoubleClickItem(string nodeKey, string itemName);

	/// <summary>
	/// Presses the button of an item.
	/// </summary>
	/// <param name="nodeKey">The node key.</param>
	/// <param name="itemName">The item (column) name.</param>
	void PressItemButton(string nodeKey, string itemName);

	/// <summary>
	/// Clicks the link of an item.
	/// </summary>
	/// <param name="nodeKey">The node key.</param>
	/// <param name="itemName">The item (column) name.</param>
	void ClickItemLink(string nodeKey, string itemName);

	/// <summary>
	/// Determines whether the check box of an item is checked.
	/// </summary>
	/// <param name="nodeKey">The node key.</param>
	/// <param name="itemName">The item (column) name.</param>
	/// <returns><see langword="true"/> when it is checked; otherwise, <see langword="false"/>.</returns>
	bool IsItemChecked(string nodeKey, string itemName);

	/// <summary>
	/// Checks or clears the check box of an item.
	/// </summary>
	/// <param name="nodeKey">The node key.</param>
	/// <param name="itemName">The item (column) name.</param>
	/// <param name="isChecked"><see langword="true"/> to check the box.</param>
	void SetItemChecked(string nodeKey, string itemName, bool isChecked);

	/// <summary>
	/// Opens the context menu of a node.
	/// </summary>
	/// <param name="nodeKey">The node key.</param>
	/// <returns>The menu.</returns>
	ISapGuiContextMenu ShowNodeContextMenu(string nodeKey);

	/// <summary>
	/// Opens the context menu of an item of a node in a column tree.
	/// </summary>
	/// <param name="nodeKey">The node key.</param>
	/// <param name="itemName">The column or item name.</param>
	/// <returns>The menu.</returns>
	ISapGuiContextMenu ShowItemContextMenu(string nodeKey, string itemName);
}
