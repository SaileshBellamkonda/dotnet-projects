// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Exceptions;

/// <summary>
/// The error raised when the status bar reports an error or an abort message.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ISapGuiSession.ThrowIfStatusError"/> raises it for messages of type <see cref="SapGuiMessageType.Error"/> and <see cref="SapGuiMessageType.Abort"/>. The
/// message carries the message class and number, not the localized text; the full snapshot is available through <see cref="StatusMessage"/>, so the decision to record the
/// text stays with the caller.
/// </para>
/// </remarks>
public class SapGuiStatusMessageException : SapGuiException
{
	/// <summary>Initializes a new instance of the <see cref="SapGuiStatusMessageException"/> class.</summary>
	public SapGuiStatusMessageException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SapGuiStatusMessageException"/> class.</summary>
	/// <param name="message">The error message.</param>
	public SapGuiStatusMessageException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SapGuiStatusMessageException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The underlying exception.</param>
	public SapGuiStatusMessageException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	/// <summary>
	/// Gets the status message that was read.
	/// </summary>
	/// <value>The snapshot, or <see langword="null"/> when the exception was created without one.</value>
	public SapGuiStatusMessage? StatusMessage { get; init; }
}
