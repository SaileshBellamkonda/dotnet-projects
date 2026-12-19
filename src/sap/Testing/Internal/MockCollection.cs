// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Testing.Internal;

/// <summary>
/// A <c>GuiComponentCollection</c> or <c>GuiCollection</c>.
/// </summary>
internal sealed class MockCollection(IReadOnlyList<object?> items) : MockComObject
{
	internal override object? Get(string member, object?[] args) => member is "Count" or "Length" ? items.Count : base.Get(member, args);

	internal override object? Call(string member, object?[] args) => member == "ElementAt" ? items[Number(args[0])] : base.Call(member, args);
}
