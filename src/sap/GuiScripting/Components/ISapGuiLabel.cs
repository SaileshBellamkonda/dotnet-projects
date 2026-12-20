// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Components;

/// <summary>
/// A static text label.
/// </summary>
/// <remarks>
/// <para>
/// Reads go through <see cref="ISapGuiComponent.Text"/>. Assigning the text raises a <see cref="SapGuiException"/>, because SAP GUI does not allow labels to be changed.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1040:Avoid empty interfaces", Justification = "Type marker: distinguishes read-only labels in FindById<T> and the component factory.")]
public interface ISapGuiLabel : ISapGuiComponent
{
}
