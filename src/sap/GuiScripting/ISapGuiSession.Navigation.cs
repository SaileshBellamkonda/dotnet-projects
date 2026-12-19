// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

public partial interface ISapGuiSession : IDisposable
{
	/// <summary>
	/// Starts a transaction.
	/// </summary>
	/// <param name="transactionCode">The transaction code. A leading <c>/n</c> or <c>/N</c> is removed before the code is sent in the form that replaces the current transaction.</param>
	/// <remarks>
	/// <para>
	/// When SAP answers with a system message popup, such as "Cannot start transaction", a <see cref="SapGuiPopupException"/> is raised and the popup stays open. The
	/// helper does not inspect the status bar; call <see cref="ThrowIfStatusError"/> to detect an unknown or unauthorized transaction.
	/// </para>
	/// </remarks>
	void StartTransaction(string transactionCode);

	/// <summary>
	/// Ends the current transaction and returns to the SAP Easy Access screen.
	/// </summary>
	void EndTransaction();

	/// <summary>
	/// Sends a command to the command field, such as <c>/nSE16</c> or <c>/o</c>.
	/// </summary>
	/// <param name="command">The command text.</param>
	/// <remarks>
	/// <para>
	/// A system message popup raises a <see cref="SapGuiPopupException"/>, as for <see cref="StartTransaction"/>.
	/// </para>
	/// </remarks>
	void SendCommand(string command);

	/// <summary>
	/// Presses a virtual key on the active window.
	/// </summary>
	/// <param name="key">The key to press.</param>
	/// <remarks>
	/// <para>
	/// A key that the active screen does not allow raises a <see cref="SapGuiException"/> instead of being ignored.
	/// </para>
	/// </remarks>
	void SendVKey(SapGuiVKey key);

	/// <summary>
	/// Presses Enter.
	/// </summary>
	void PressEnter();

	/// <summary>
	/// Presses the Back function (F3).
	/// </summary>
	void PressBack();

	/// <summary>
	/// Presses the Execute function (F8).
	/// </summary>
	void PressExecute();

	/// <summary>
	/// Presses the Save function (Ctrl+S).
	/// </summary>
	void PressSave();

	/// <summary>
	/// Presses the Cancel function (F12).
	/// </summary>
	void PressCancel();

	/// <summary>
	/// Determines whether the active window currently allows a standard command.
	/// </summary>
	/// <param name="command">The command to test.</param>
	/// <returns><see langword="true"/> when the command is allowed; otherwise, <see langword="false"/>.</returns>
	bool CanExecute(SapGuiCommand command);

	/// <summary>
	/// Runs a standard toolbar command, such as find or next page, on the active window.
	/// </summary>
	/// <param name="command">The command to run.</param>
	/// <remarks>
	/// <para>
	/// A command that the active screen does not allow raises a <see cref="SapGuiException"/>. Some commands open a popup, for example
	/// <see cref="SapGuiCommand.Print"/> and <see cref="SapGuiCommand.Find"/>; see <see cref="GetPopup"/>.
	/// </para>
	/// </remarks>
	void Execute(SapGuiCommand command);
}
