// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Testing.Internal;

/// <summary>
/// A control as it was found in one session and window.
/// </summary>
internal sealed class MockNode(MockSession session, SapGuiMockScreen screen, int window, SapGuiMockElement element) : MockComObject
{
	private string FullId => string.Create(CultureInfo.InvariantCulture, $"wnd[{window}]/{element.Id}");

	internal override object? Get(string member, object?[] args) => member switch
	{
		"Id" => $"{session.Id}/{FullId}",
		"Name" => element.Name,
		"Type" => $"Gui{element.Type}",
		"TypeAsNumber" => (int)element.Type,
		"SubType" => element.SubType ?? base.Get(member, args),
		"Text" => element.Text,
		"Tooltip" => element.Tooltip,
		"Changeable" => element.IsChangeable,
		"CharTop" => element.Row,
		"CharLeft" => element.Column,
		"ContainerType" => screen.ChildrenOf(element.Id).Any(),
		"Children" => new MockCollection([.. Children()]),
		"SelectedTab" when element.Type == SapGuiComponentType.TabStrip => Children().FirstOrDefault(static child => child.IsSelected) ?? Children().FirstOrDefault(),
		"CurrentContextMenu" => session.CurrentMenu(element, FullId),
		_ => element.Get(Access(member, args)),
	};

	internal override void Set(string member, object? value) => element.Set(Access(member, []), value);

	internal override object? Call(string member, object?[] args)
	{
		switch (member)
		{
			case "Visualize":
				return null;
			case "SetFocus":
				session.Focus(element, screen, FullId);
				return null;
			case "FindById":
				return session.Resolve($"{FullId}/{Text(args[0])}");
			case "ShowContextMenu" or "ContextMenu" or "DefaultContextMenu" or "NodeContextMenu" or "ItemContextMenu":
				element.CheckContextMenu(Access(member, args));
				session.OpenMenu(element, FullId);
				return null;
			case "SelectContextMenuItem" or "SelectContextMenuItemByText" when session.HoldsMenu(element, FullId):
				session.SelectMenuItem(screen, member, Text(args[0]));
				return null;
			default:
				return element.Call(Access(member, args));
		}
	}

	private bool IsSelected => element.IsSelected;

	private IEnumerable<MockNode> Children() => screen.ChildrenOf(element.Id).Select(child => new MockNode(session, screen, window, child));

	private MockElementCall Access(string member, object?[] args) => new(session, screen, FullId, member, args);
}
