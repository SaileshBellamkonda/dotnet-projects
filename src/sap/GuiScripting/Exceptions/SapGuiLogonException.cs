// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Exceptions;

/// <summary>
/// The error raised when opening a connection or logging on fails.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ISapGuiApplication.OpenConnection"/> supplies <see cref="ConnectionErrorText"/> when SAP GUI cannot open the connection.
/// <see cref="SapGuiLogonResult.EnsureLoggedOn"/> supplies <see cref="Status"/> and <see cref="StatusMessage"/>. Neither the message nor the properties ever contain the
/// password.
/// </para>
/// </remarks>
public class SapGuiLogonException : SapGuiException
{
	/// <summary>Initializes a new instance of the <see cref="SapGuiLogonException"/> class.</summary>
	public SapGuiLogonException()
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SapGuiLogonException"/> class.</summary>
	/// <param name="message">The error message.</param>
	public SapGuiLogonException(string message)
		: base(message)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="SapGuiLogonException"/> class.</summary>
	/// <param name="message">The error message.</param>
	/// <param name="innerException">The underlying exception.</param>
	public SapGuiLogonException(string message, Exception innerException)
		: base(message, innerException)
	{
	}

	/// <summary>
	/// Gets why the logon failed.
	/// </summary>
	/// <value>The status, or <see langword="null"/> when the exception was not raised by <see cref="SapGuiLogonResult.EnsureLoggedOn"/>.</value>
	public SapGuiLogonStatus? Status { get; init; }

	/// <summary>
	/// Gets the status message of the logon screen.
	/// </summary>
	/// <value>The snapshot, or <see langword="null"/> when the failure did not come from the status bar.</value>
	public SapGuiStatusMessage? StatusMessage { get; init; }

	/// <summary>
	/// Gets the connection error text that SAP GUI reported when it could not open a connection.
	/// </summary>
	/// <value>The text, or <see langword="null"/> when the failure did not come from opening a connection.</value>
	public string? ConnectionErrorText { get; init; }
}
