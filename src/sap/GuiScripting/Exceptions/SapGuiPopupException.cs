// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Exceptions;

/// <summary>
/// The error raised when SAP answers a transaction or command with a system message popup instead of carrying it out.
/// </summary>
/// <remarks>
/// <para>
/// The popup stays open; answer it through <see cref="ISapGuiSession.GetPopup"/> before the session is used again. <see cref="PopupMessage"/> is localized screen text.
/// </para>
/// </remarks>
public class SapGuiPopupException : SapGuiException
{
	/// <summary>Initializes a new instance of the <see cref="SapGuiPopupException"/> class.</summary>
	public SapGuiPopupException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SapGuiPopupException"/> class.</summary>
	/// <param name="message">The error message.</param>
	public SapGuiPopupException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SapGuiPopupException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The underlying exception.</param>
	public SapGuiPopupException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	/// <summary>
	/// Gets the title of the popup.
	/// </summary>
	/// <value>The title, or <see langword="null"/> when the exception was created without one.</value>
	public string? Title { get; init; }

	/// <summary>
	/// Gets the text of the popup.
	/// </summary>
	/// <value>The text, or <see langword="null"/> when the exception was created without one.</value>
	public string? PopupMessage { get; init; }
}
