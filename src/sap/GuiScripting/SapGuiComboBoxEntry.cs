// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// One entry of an SAP GUI combo box.
/// </summary>
/// <param name="Key">The technical key that SAP stores when the entry is selected.</param>
/// <param name="Value">The text that SAP displays for the entry.</param>
/// <remarks>
/// <para>
/// Selecting by <paramref name="Key"/> is independent of the logon language; <paramref name="Value"/> is displayed text and can change with it.
/// </para>
/// </remarks>
/// <seealso cref="ISapGuiComboBox"/>
public readonly record struct SapGuiComboBoxEntry(string Key, string Value);
