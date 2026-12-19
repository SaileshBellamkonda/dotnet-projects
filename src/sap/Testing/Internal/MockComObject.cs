// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Testing.Internal;

/// <summary>
/// An object of the mocked scripting object model, addressed by the member names of SAP GUI.
/// </summary>
internal abstract class MockComObject
{
	internal virtual object? Get(string member, object?[] args) => throw Unsupported(member);

	internal virtual void Set(string member, object? value) => throw Unsupported(member);

	internal virtual object? Call(string member, object?[] args) => throw Unsupported(member);

	protected SapGuiException Unsupported(string member) =>
		new($"The SAP GUI mock does not have '{member}' on {GetType().Name}.") { MemberName = member };

	internal static string Text(object? value) => Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;

	internal static int Number(object? value) => Convert.ToInt32(value, CultureInfo.InvariantCulture);

	internal static bool Flag(object? value) => Convert.ToBoolean(value, CultureInfo.InvariantCulture);
}
