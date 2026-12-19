// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Components;

/// <summary>
/// A check box.
/// </summary>
/// <remarks>
/// <para>
/// The state is read and written through <see cref="IsSelected"/>.
/// </para>
/// </remarks>
public interface ISapGuiCheckBox : ISapGuiComponent
{
	/// <summary>
	/// Gets or sets a value indicating whether the box is checked.
	/// </summary>
	/// <value><see langword="true"/> when checked; otherwise, <see langword="false"/>.</value>
	bool IsSelected { get; set; }
}
