// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Components;

/// <summary>
/// A popup window: a modal window or a message window.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ISapGuiSession.GetPopup"/> returns it when the active window is a popup. Handling is by component type and button position, not by title text, which changes
/// with the logon language.
/// </para>
/// </remarks>
public interface ISapGuiPopup : ISapGuiWindow
{
	/// <summary>
	/// Gets the message of the popup.
	/// </summary>
	/// <value>The dialog text when SAP GUI provides one; otherwise, the text of the message fields of the popup.</value>
	string Message { get; }

	/// <summary>
	/// Gets the texts of the buttons of the popup.
	/// </summary>
	/// <value>The button texts in order; empty when the popup has none.</value>
	IReadOnlyList<string> ButtonTexts { get; }

	/// <summary>
	/// Confirms the popup by pressing Enter.
	/// </summary>
	void Confirm();

	/// <summary>
	/// Cancels the popup: presses F12 or, for a confirmation that does not allow it, its Cancel or No button.
	/// </summary>
	void Cancel();

	/// <summary>
	/// Presses the button that has the given text.
	/// </summary>
	/// <param name="text">The button text, in the logon language.</param>
	void PressButton(string text);
}
