// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// One control of a <see cref="SapGuiScreenCapture"/>.
/// </summary>
/// <param name="Id">The component ID as SAP GUI reports it.</param>
/// <param name="Type">The component type.</param>
/// <param name="Name">The component name.</param>
/// <param name="Text">The text; empty for password fields and, when field values are left out, for input controls.</param>
/// <param name="IsChangeable">Whether the control accepted input.</param>
public sealed record SapGuiScreenComponent(string Id, SapGuiComponentType Type, string Name, string Text, bool IsChangeable);
