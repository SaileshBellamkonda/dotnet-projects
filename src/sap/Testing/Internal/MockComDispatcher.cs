// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Sap.GuiScripting.Internal;

namespace GoldBull.Sap.GuiScripting.Testing.Internal;

/// <summary>
/// The library's late binding, answered by the mocked object model.
/// </summary>
internal sealed class MockComDispatcher : IComDispatcher
{
	public object? GetProperty(object target, string member, params object?[] args) => Resolve(target).Get(member, args);

	public void SetProperty(object target, string member, object? value) => Resolve(target).Set(member, value);

	public object? Invoke(object target, string member, params object?[] args) => Resolve(target).Call(member, args);

	public void Release(object? comObject)
	{
		// The mocked objects hold no native references.
	}

	private static MockComObject Resolve(object target) =>
		target as MockComObject ?? throw new SapGuiException($"'{target}' is not an object of the SAP GUI mock.");
}
