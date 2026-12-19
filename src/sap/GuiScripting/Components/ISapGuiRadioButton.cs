// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Components;

/// <summary>
/// A radio button.
/// </summary>
/// <remarks>
/// <para>
/// A radio button can be selected but not cleared: selecting another button of the group clears it.
/// </para>
/// </remarks>
public interface ISapGuiRadioButton : ISapGuiComponent
{
	/// <summary>
	/// Gets a value indicating whether the button is selected.
	/// </summary>
	/// <value><see langword="true"/> when selected; otherwise, <see langword="false"/>.</value>
	bool IsSelected { get; }

	/// <summary>
	/// Selects the button.
	/// </summary>
	[SuppressMessage("Naming", "CA1716:Identifiers should not match keywords", Justification = "Mirrors the SAP GUI member name.")]
	void Select();
}
