// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Components;

/// <summary>
/// A push button.
/// </summary>
/// <remarks>
/// <para>
/// Pressing a button usually triggers a server round-trip. The session waits for it through the helpers on <see cref="ISapGuiSession"/>; call
/// <see cref="ISapGuiSession.WaitReady"/> after <see cref="Press"/> when the outcome is needed.
/// </para>
/// </remarks>
public interface ISapGuiButton : ISapGuiComponent
{
	/// <summary>
	/// Presses the button.
	/// </summary>
	void Press();
}
