// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// An entry of a context menu.
/// </summary>
/// <param name="FunctionCode">The function code, which is the same in every logon language.</param>
/// <param name="Text">The text in the logon language.</param>
/// <param name="Items">The entries of its submenu; empty when it has none.</param>
public sealed record SapGuiContextMenuItem(string FunctionCode, string Text, IReadOnlyList<SapGuiContextMenuItem> Items);
