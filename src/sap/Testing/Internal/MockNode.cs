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
		_ => element.Get(Access(member, args)),
	};

	internal override void Set(string member, object? value) => element.Set(Access(member, []), value);

	internal override object? Call(string member, object?[] args) => member switch
	{
		"SetFocus" or "Visualize" => null,
		"FindById" => session.Resolve($"{FullId}/{Text(args[0])}"),
		_ => element.Call(Access(member, args)),
	};

	private bool IsSelected => element.IsSelected;

	private IEnumerable<MockNode> Children() => screen.ChildrenOf(element.Id).Select(child => new MockNode(session, screen, window, child));

	private MockElementCall Access(string member, object?[] args) => new(session, screen, FullId, member, args);
}
