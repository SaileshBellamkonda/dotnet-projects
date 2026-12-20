// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

internal sealed partial class SapGuiSession : SapGuiComObject, ISapGuiSession
{
	private const string STATUS_BAR_ID = "wnd[0]/sbar";
	private const int MAX_MESSAGE_PARAMETERS = 4;

	/// <inheritdoc />
	public SapGuiStatusMessage StatusBar
	{
		get
		{
			ThrowIfDisposed();
			IComDispatcher dispatcher = Context.Dispatcher;
			object? bar = dispatcher.Invoke(ComObject, SapGuiMembers.FIND_BY_ID, STATUS_BAR_ID, false);
			if (bar is null)
			{
				return ReadStatusMessage(dispatcher, null);
			}

			try
			{
				return ReadStatusMessage(dispatcher, bar);
			}
			finally
			{
				dispatcher.Release(bar);
			}
		}
	}

	/// <inheritdoc />
	public void ThrowIfStatusError()
	{
		SapGuiStatusMessage status = StatusBar;
		if (status.IsError)
		{
			throw Failed(new SapGuiStatusMessageException(string.Create(CultureInfo.InvariantCulture, $"SAP reported a {status.Type} message {status.MessageId} {status.MessageNumber}: {status.Text}"))
			{
				StatusMessage = status,
			});
		}
	}

	private static SapGuiStatusMessage ReadStatusMessage(IComDispatcher dispatcher, object? bar)
	{
		if (bar is null)
		{
			return new SapGuiStatusMessage
			{
				Type = SapGuiMessageType.None,
				Text = string.Empty,
				MessageId = string.Empty,
				MessageNumber = string.Empty,
				Parameters = [],
				IsPopup = false,
			};
		}

		List<string> parameters = [];
		for (int index = 0; index < MAX_MESSAGE_PARAMETERS; index++)
		{
			try
			{
				parameters.Add(dispatcher.GetString(bar, SapGuiMembers.MESSAGE_PARAMETER, index));
			}
			catch (SapGuiException)
			{
				break;
			}
		}

		while (parameters.Count > 0 && parameters[^1].Length == 0)
		{
			parameters.RemoveAt(parameters.Count - 1);
		}

		return new SapGuiStatusMessage
		{
			Type = MapMessageType(dispatcher.GetString(bar, SapGuiMembers.MESSAGE_TYPE)),
			Text = dispatcher.GetString(bar, SapGuiMembers.TEXT),
			// SAP pads the message class to the width of its database field.
			MessageId = dispatcher.GetString(bar, SapGuiMembers.MESSAGE_ID).Trim(),
			MessageNumber = dispatcher.GetString(bar, SapGuiMembers.MESSAGE_NUMBER).Trim(),
			Parameters = parameters,
			IsPopup = dispatcher.GetBoolean(bar, SapGuiMembers.MESSAGE_AS_POPUP),
		};
	}

	private static SapGuiMessageType MapMessageType(string messageType) => messageType.Trim().ToUpperInvariant() switch
	{
		"S" => SapGuiMessageType.Success,
		"W" => SapGuiMessageType.Warning,
		"E" => SapGuiMessageType.Error,
		"I" => SapGuiMessageType.Information,
		"A" => SapGuiMessageType.Abort,
		_ => SapGuiMessageType.None,
	};
}
