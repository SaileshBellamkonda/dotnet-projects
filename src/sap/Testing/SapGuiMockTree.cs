// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Sap.GuiScripting.Testing.Internal;

namespace GoldBull.Sap.GuiScripting.Testing;

/// <summary>
/// A tree of a mocked screen.
/// </summary>
/// <remarks>
/// <para>
/// Actions name a node by its key and an item as <c>node,item</c>.
/// </para>
/// </remarks>
public sealed partial class SapGuiMockTree : SapGuiMockElement
{
	private readonly List<(string Key, string Text, string? Parent)> _nodes = [];
	private readonly Dictionary<(string Node, string Item), string> _items = [];
	private readonly HashSet<(string Node, string Item)> _checked = [];
	private readonly HashSet<string> _expanded = new(StringComparer.Ordinal);
	private readonly List<string> _columns = [];

	internal SapGuiMockTree(string id)
		: base(id, SapGuiComponentType.Shell)
	{
		SubType = "Tree";
	}

	/// <summary>Gets the key of the selected node.</summary>
	/// <value>The key, or an empty string without a selection.</value>
	public string SelectedNodeKey { get; private set; } = string.Empty;

	/// <summary>Adds a node.</summary>
	/// <param name="key">The node key.</param>
	/// <param name="text">The node text.</param>
	/// <param name="parentKey">The key of the parent, or <see langword="null"/> for a top node.</param>
	/// <returns>This tree.</returns>
	public SapGuiMockTree AddNode(string key, string text, string? parentKey = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(key);
		ArgumentNullException.ThrowIfNull(text);
		_nodes.Add((key, text, parentKey));
		return this;
	}

	/// <summary>Sets an item of a node in a column tree.</summary>
	/// <param name="nodeKey">The node key.</param>
	/// <param name="itemName">The column or item name.</param>
	/// <param name="text">The item text.</param>
	/// <returns>This tree.</returns>
	public SapGuiMockTree SetItem(string nodeKey, string itemName, string text)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(nodeKey);
		ArgumentException.ThrowIfNullOrWhiteSpace(itemName);
		ArgumentNullException.ThrowIfNull(text);

		_items[(nodeKey, itemName)] = text;
		if (!_columns.Contains(itemName))
		{
			_columns.Add(itemName);
		}

		return this;
	}

	/// <summary>Returns whether a node is expanded.</summary>
	/// <param name="nodeKey">The node key.</param>
	/// <returns><see langword="true"/> when the node was expanded and not collapsed since.</returns>
	public bool IsExpanded(string nodeKey) => _expanded.Contains(nodeKey);

	/// <summary>Returns whether the check box of an item is checked.</summary>
	/// <param name="nodeKey">The node key.</param>
	/// <param name="itemName">The item name.</param>
	/// <returns><see langword="true"/> when checked.</returns>
	public bool IsChecked(string nodeKey, string itemName) => _checked.Contains((nodeKey, itemName));
}
