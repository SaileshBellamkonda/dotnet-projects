// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

/// <summary>
/// The late-bound <see cref="ISapGuiPopup"/> for modal and message windows.
/// </summary>
/// <remarks>
/// <para>
/// Buttons are read from the dialog toolbar and the user area by component type, and matched by their text only when a caller asks for a button by text.
/// </para>
/// </remarks>
internal sealed class SapGuiPopup : SapGuiWindow, ISapGuiPopup
{
	private const int MESSAGE_FIELD_COUNT = 4;
	private static readonly string[] _buttonContainers = ["tbar[0]", "usr"];
	private static readonly string[] _cancelButtons = ["usr/btnSPOP-OPTION_CAN", "usr/btnSPOP-OPTION2"];

	/// <summary>
	/// Initializes a new instance of the <see cref="SapGuiPopup"/> class.
	/// </summary>
	/// <param name="session">The session that tracks the COM object.</param>
	/// <param name="comObject">The component COM object.</param>
	/// <param name="componentType">The component type that SAP GUI reported.</param>
	internal SapGuiPopup(SapGuiSession session, object comObject, SapGuiComponentType componentType)
		: base(session, comObject, componentType)
	{
	}

	/// <inheritdoc />
	public string Message
	{
		get
		{
			string dialogText = ReadDialogText();
			return dialogText.Length > 0 ? dialogText : ReadMessageFields();
		}
	}

	/// <inheritdoc />
	public IReadOnlyList<string> ButtonTexts => [.. ReadButtons().Select(static button => button.Text)];

	/// <inheritdoc />
	public void Confirm() => SendVKey(SapGuiVKey.Enter);

	/// <inheritdoc />
	public void Cancel()
	{
		if (IsVKeyAllowed(SapGuiVKey.F12))
		{
			SendVKey(SapGuiVKey.F12);
			return;
		}

		// SAP's standard confirmation dialog does not allow F12; its buttons have fixed IDs in every language.
		foreach (string path in _cancelButtons)
		{
			object? button = Dispatcher.Invoke(ComObject, SapGuiMembers.FIND_BY_ID, path, false);
			if (button is null)
			{
				continue;
			}

			try
			{
				Dispatcher.Invoke(button, SapGuiMembers.PRESS);
			}
			finally
			{
				Dispatcher.Release(button);
			}

			WaitReady();
			return;
		}

		throw Session.Failed(new SapGuiException($"The popup cannot be cancelled; its buttons are: {string.Join(", ", ButtonTexts)}.") { MemberName = SapGuiMembers.SEND_V_KEY });
	}

	/// <inheritdoc />
	public void PressButton(string text)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(text);

		foreach ((string buttonText, string buttonId) in ReadButtons())
		{
			if (string.Equals(buttonText, text, StringComparison.OrdinalIgnoreCase))
			{
				Session.FindById<ISapGuiButton>(buttonId).Press();
				return;
			}
		}

		throw Session.Failed(new SapGuiComponentNotFoundException($"The popup has no button with the text '{text}'.") { ComponentId = Id });
	}

	private string ReadDialogText()
	{
		try
		{
			// The raw dispatcher: a popup without dialog text is expected, not a failure to capture.
			return Session.Context.Dispatcher.GetString(ComObject, SapGuiMembers.POPUP_DIALOG_TEXT);
		}
		catch (SapGuiException)
		{
			return string.Empty;
		}
	}

	private string ReadMessageFields()
	{
		List<string> lines = [];
		for (int number = 1; number <= MESSAGE_FIELD_COUNT; number++)
		{
			object? field = Dispatcher.Invoke(ComObject, SapGuiMembers.FIND_BY_ID, $"usr/txtMESSTXT{number}", false);
			if (field is null)
			{
				continue;
			}

			try
			{
				lines.Add(Dispatcher.GetString(field, SapGuiMembers.TEXT));
			}
			finally
			{
				Dispatcher.Release(field);
			}
		}

		return string.Join(Environment.NewLine, lines);
	}

	private List<(string Text, string Id)> ReadButtons()
	{
		List<(string Text, string Id)> buttons = [];
		foreach (string path in _buttonContainers)
		{
			object? container = Dispatcher.Invoke(ComObject, SapGuiMembers.FIND_BY_ID, path, false);
			if (container is null)
			{
				continue;
			}

			List<object> children;
			try
			{
				children = Dispatcher.GetChildren(container);
			}
			finally
			{
				Dispatcher.Release(container);
			}

			try
			{
				foreach (object child in children)
				{
					if (Dispatcher.GetInt32(child, SapGuiMembers.TYPE_AS_NUMBER) != (int)SapGuiComponentType.Button)
					{
						continue;
					}

					string text = Dispatcher.GetString(child, SapGuiMembers.TEXT);
					if (text.Length == 0)
					{
						text = Dispatcher.GetString(child, SapGuiMembers.TOOLTIP);
					}

					if (text.Length > 0)
					{
						buttons.Add((text, Dispatcher.GetString(child, SapGuiMembers.ID)));
					}
				}
			}
			finally
			{
				Dispatcher.ReleaseAll(children);
			}
		}

		return buttons;
	}
}
