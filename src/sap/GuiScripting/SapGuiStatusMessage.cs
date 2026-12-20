// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// A snapshot of the message that the status bar of an SAP GUI session shows.
/// </summary>
/// <remarks>
/// <para>
/// Classification relies on <see cref="Type"/>, <see cref="MessageId"/>, and <see cref="MessageNumber"/>, which SAP GUI reports independently of the logon language. Matching
/// <see cref="Text"/> against literals breaks when the user language changes and should be avoided.
/// </para>
/// </remarks>
/// <seealso cref="ISapGuiSession.StatusBar"/>
/// <seealso cref="SapGuiMessageType"/>
public sealed record SapGuiStatusMessage
{
	/// <summary>
	/// Gets the message type.
	/// </summary>
	/// <value>The type, or <see cref="SapGuiMessageType.None"/> when the status bar is empty.</value>
	public required SapGuiMessageType Type { get; init; }

	/// <summary>
	/// Gets the message text in the logon language.
	/// </summary>
	/// <value>The text; empty when the status bar is empty.</value>
	public required string Text { get; init; }

	/// <summary>
	/// Gets the message class (message area) of the message.
	/// </summary>
	/// <value>The message ID, for example <c>V1</c>; empty when the message has none.</value>
	public required string MessageId { get; init; }

	/// <summary>
	/// Gets the number of the message within its message class.
	/// </summary>
	/// <value>The message number as a string, for example <c>311</c>; empty when the message has none.</value>
	public required string MessageNumber { get; init; }

	/// <summary>
	/// Gets the message parameters that SAP substituted into the text.
	/// </summary>
	/// <value>The parameters in order; empty when there are none.</value>
	public required IReadOnlyList<string> Parameters { get; init; }

	/// <summary>
	/// Gets a value indicating whether SAP shows the message as a popup.
	/// </summary>
	/// <value><see langword="true"/> when the message is shown as a popup; otherwise, <see langword="false"/>.</value>
	public required bool IsPopup { get; init; }

	/// <summary>
	/// Gets a value indicating whether the message reports an error or an abort.
	/// </summary>
	/// <value><see langword="true"/> when <see cref="Type"/> is <see cref="SapGuiMessageType.Error"/> or <see cref="SapGuiMessageType.Abort"/>; otherwise, <see langword="false"/>.</value>
	public bool IsError => Type is SapGuiMessageType.Error or SapGuiMessageType.Abort;
}
