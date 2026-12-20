// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Sap.GuiScripting.Internal;

namespace GoldBull.Sap.GuiScripting.Testing.Internal;

/// <summary>
/// The running object table with a mocked SAP GUI in it.
/// </summary>
internal sealed class MockRotAccessor(MockApplication application) : MockComObject, ISapGuiRotAccessor
{
	public object? TryGetObject(string displayName) => this;

	internal override object? Call(string member, object?[] args) => member == "GetScriptingEngine" ? application : base.Call(member, args);
}
