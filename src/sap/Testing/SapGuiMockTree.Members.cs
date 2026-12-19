// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Sap.GuiScripting.Testing.Internal;

namespace GoldBull.Sap.GuiScripting.Testing;

public sealed partial class SapGuiMockTree
{
	internal override object? Get(MockElementCall call) => call.Member == "SelectedNode" ? SelectedNodeKey : base.Get(call);

	internal override void CheckContextMenu(MockElementCall call)
	{
		// A node menu needs a node that exists.
		if (call.Member is "NodeContextMenu" or "ItemContextMenu")
		{
			_ = Node(call);
		}
	}

	internal override object? Call(MockElementCall call) => call.Member switch
	{
		"GetAllNodeKeys" => new MockCollection([.. _nodes.Select(static node => node.Key)]),
		"GetColumnNames" => new MockCollection([.. _columns]),
		"GetNodeTextByKey" => Node(call).Text,
		"GetItemText" => _items.TryGetValue(Item(call), out string? text) ? text : throw call.InvalidArgument("there is no such item."),
		"FindNodeKeyByPath" => KeyAtPath(call),
		"GetCheckBoxState" => _checked.Contains(Item(call)),
		_ => Act(call),
	};

	private object? Act(MockElementCall call)
	{
		switch (call.Member)
		{
			case "ExpandNode":
				_expanded.Add(Node(call).Key);
				break;
			case "CollapseNode":
				_expanded.Remove(Node(call).Key);
				break;
			case "SelectNode":
				SelectedNodeKey = Node(call).Key;
				call.RoundTrip(SapGuiMockAction.Select(call.FullId, SelectedNodeKey), hasDefault: true);
				break;
			case "DoubleClickNode":
				SelectedNodeKey = Node(call).Key;
				call.RoundTrip(SapGuiMockAction.DoubleClick(call.FullId, SelectedNodeKey));
				break;
			case "SelectItem":
				call.RoundTrip(SapGuiMockAction.Select(call.FullId, ItemName(call)), hasDefault: true);
				break;
			case "DoubleClickItem":
				call.RoundTrip(SapGuiMockAction.DoubleClick(call.FullId, ItemName(call)));
				break;
			case "PressButton":
				call.RoundTrip(SapGuiMockAction.Press(call.FullId, ItemName(call)));
				break;
			case "ClickLink":
				call.RoundTrip(SapGuiMockAction.Click(call.FullId, ItemName(call)));
				break;
			case "ChangeCheckbox":
				if (MockComObject.Flag(call.Args[2]))
				{
					_checked.Add(Item(call));
				}
				else
				{
					_checked.Remove(Item(call));
				}

				call.Input($"{ItemName(call)}={(MockComObject.Flag(call.Args[2]) ? "X" : string.Empty)}");
				break;
			default:
				return base.Call(call);
		}

		return null;
	}

	private (string Key, string Text, string? Parent) Node(MockElementCall call)
	{
		string key = call.TextArgument(0);
		int index = _nodes.FindIndex(node => string.Equals(node.Key, key, StringComparison.Ordinal));
		return index >= 0 ? _nodes[index] : throw call.InvalidArgument($"the tree has no node '{key}'.");
	}

	private (string Node, string Item) Item(MockElementCall call) => (Node(call).Key, call.TextArgument(1));

	private string ItemName(MockElementCall call) => $"{Node(call).Key},{call.TextArgument(1)}";

	// SAP writes a path as the one-based position at each level, for example 2\1.
	private string KeyAtPath(MockElementCall call)
	{
		string? parent = null;
		foreach (string step in call.TextArgument(0).Split('\\', StringSplitOptions.RemoveEmptyEntries))
		{
			List<string> siblings = [.. _nodes.Where(node => node.Parent == parent).Select(static node => node.Key)];
			if (!int.TryParse(step, NumberStyles.None, CultureInfo.InvariantCulture, out int position) || position < 1 || position > siblings.Count)
			{
				throw call.InvalidArgument("there is no node at this path.");
			}

			parent = siblings[position - 1];
		}

		return parent ?? throw call.InvalidArgument("the path is empty.");
	}
}
