// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Sap.GuiScripting.Testing.Internal;

namespace GoldBull.Sap.GuiScripting.Testing;

/// <summary>
/// The session in which an action happened, as a <see cref="SapGuiMockSetup.Callback"/> sees it.
/// </summary>
public sealed class SapGuiMockContext
{
	private readonly MockSession _session;

	internal SapGuiMockContext(MockSession session, SapGuiMockAction action)
	{
		_session = session;
		Action = action;
	}

	/// <summary>Gets the action that happened.</summary>
	/// <value>The action.</value>
	public SapGuiMockAction Action { get; }

	/// <summary>Gets the logged-on user.</summary>
	/// <value>The user name, or an empty string before the logon.</value>
	public string UserName => _session.User;

	/// <summary>Gets the screen of the active window.</summary>
	/// <value>The popup on top, or the screen of the main window.</value>
	public SapGuiMockScreen Screen => _session.ActiveScreen;

	/// <summary>Shows a screen, or opens it on top when it is a popup.</summary>
	/// <param name="screen">The screen or popup.</param>
	public void Show(SapGuiMockScreen screen)
	{
		ArgumentNullException.ThrowIfNull(screen);
		_session.Show(screen);
	}

	/// <summary>Closes the popup on top, if there is one.</summary>
	public void ClosePopup() => _session.ClosePopup();

	/// <summary>Writes a message into the status bar.</summary>
	/// <param name="type">The message type.</param>
	/// <param name="text">The message text.</param>
	/// <param name="messageId">The message class.</param>
	/// <param name="messageNumber">The message number.</param>
	public void ReportStatus(SapGuiMessageType type, string text, string messageId = "", string messageNumber = "")
	{
		ArgumentNullException.ThrowIfNull(text);
		ArgumentNullException.ThrowIfNull(messageId);
		ArgumentNullException.ThrowIfNull(messageNumber);
		_session.ReportStatus(type, text, messageId, messageNumber);
	}

	/// <summary>Opens a system message popup.</summary>
	/// <param name="text">The message text.</param>
	public void ReportSystemMessage(string text)
	{
		ArgumentNullException.ThrowIfNull(text);
		_session.ReportSystemMessage(text);
	}

	/// <summary>Ends every session of the connection, as a server-side logoff or a lost connection does.</summary>
	public void Disconnect() => _session.Connection.Close();
}
