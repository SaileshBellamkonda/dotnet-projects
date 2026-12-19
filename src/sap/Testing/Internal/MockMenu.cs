// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Testing.Internal;

/// <summary>
/// An open <c>GuiContextMenu</c>, or one of its entries.
/// </summary>
internal sealed class MockMenu(SapGuiContextMenuItem? item, IReadOnlyList<SapGuiContextMenuItem> items) : MockComObject
{
	internal override object? Get(string member, object?[] args) => member switch
	{
		"Name" => item?.FunctionCode ?? string.Empty,
		"Text" => item?.Text ?? string.Empty,
		"Children" => new MockCollection([.. items.Select(static child => new MockMenu(child, child.Items))]),
		_ => base.Get(member, args),
	};
}
