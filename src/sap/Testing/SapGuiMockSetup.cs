// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Testing;

/// <summary>
/// What the mocked SAP system does when an action happens. The effects run in the order in which they are added.
/// </summary>
/// <remarks>
/// <para>
/// A set-up replaces the default behaviour of its action. Of two set-ups that match, the later one applies, and a set-up of the active screen wins over one of the mock.
/// </para>
/// </remarks>
public sealed class SapGuiMockSetup
{
	private readonly List<Action<SapGuiMockContext>> _effects = [];

	internal SapGuiMockSetup(SapGuiMockAction action) => Action = action;

	internal SapGuiMockAction Action { get; }

	/// <summary>Shows a screen, or opens it on top when it is a popup.</summary>
	/// <param name="screen">The screen or popup.</param>
	/// <returns>This set-up.</returns>
	public SapGuiMockSetup Shows(SapGuiMockScreen screen)
	{
		ArgumentNullException.ThrowIfNull(screen);
		return Callback(context => context.Show(screen));
	}

	/// <summary>Writes a message into the status bar.</summary>
	/// <param name="type">The message type.</param>
	/// <param name="text">The message text.</param>
	/// <param name="messageId">The message class, for example <c>V1</c>.</param>
	/// <param name="messageNumber">The message number.</param>
	/// <returns>This set-up.</returns>
	public SapGuiMockSetup ReportsStatus(SapGuiMessageType type, string text, string messageId = "", string messageNumber = "")
	{
		ArgumentNullException.ThrowIfNull(text);
		return Callback(context => context.ReportStatus(type, text, messageId, messageNumber));
	}

	/// <summary>Answers with a system message popup, as SAP does for a missing authorization or a locked transaction.</summary>
	/// <param name="text">The message text.</param>
	/// <returns>This set-up.</returns>
	public SapGuiMockSetup ReportsSystemMessage(string text)
	{
		ArgumentNullException.ThrowIfNull(text);
		return Callback(context => context.ReportSystemMessage(text));
	}

	/// <summary>Closes the popup on top, if there is one.</summary>
	/// <returns>This set-up.</returns>
	public SapGuiMockSetup ClosesPopup() => Callback(static context => context.ClosePopup());

	/// <summary>Runs custom code.</summary>
	/// <param name="effect">The code; it receives the state of the session.</param>
	/// <returns>This set-up.</returns>
	public SapGuiMockSetup Callback(Action<SapGuiMockContext> effect)
	{
		ArgumentNullException.ThrowIfNull(effect);
		_effects.Add(effect);
		return this;
	}

	/// <summary>Raises an exception from the call that caused the action.</summary>
	/// <param name="exception">The exception.</param>
	/// <returns>This set-up.</returns>
	public SapGuiMockSetup Throws(Exception exception)
	{
		ArgumentNullException.ThrowIfNull(exception);
		return Callback(_ => throw exception);
	}

	internal void Run(SapGuiMockContext context)
	{
		foreach (Action<SapGuiMockContext> effect in _effects)
		{
			effect(context);
		}
	}
}
