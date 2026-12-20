// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Testing.Internal;

internal sealed partial class MockSession
{
	// A round-trip to the server: the status bar empties, and the set-up of the action, if any, answers.
	internal void Perform(SapGuiMockAction action, SapGuiMockScreen origin, bool hasDefault = false)
	{
		CloseMenu();
		Status = MockStatus.None;
		if (!Answer(action, origin) && !hasDefault)
		{
			ThrowIfStrict(action);
		}
	}

	internal void SendKey(SapGuiMockScreen screen, SapGuiVKey key)
	{
		ThrowIfClosed();
		if (User.Length == 0 && HandleLogonKey(screen, key))
		{
			return;
		}

		if (!screen.IsPopup && key == SapGuiVKey.Enter && _commandField.Text.Length > 0)
		{
			string command = _commandField.Text;
			_commandField.Text = string.Empty;
			ExecuteCommand(command);
			return;
		}

		if (HandleValueHelpKey(screen, key))
		{
			return;
		}

		bool closes = key is SapGuiVKey.Enter or SapGuiVKey.F12 && ClosePopup(screen);
		Perform(SapGuiMockAction.Key(key), screen, closes);
	}

	private bool Answer(SapGuiMockAction action, SapGuiMockScreen origin)
	{
		Record(action);
		SapGuiMockSetup? setup = origin.FindSetup(action) ?? Mock.FindSetup(action);
		setup?.Run(new SapGuiMockContext(this, action));
		return setup is not null;
	}

	private void ThrowIfStrict(SapGuiMockAction action)
	{
		if (Mock.Behavior == SapGuiMockBehavior.Strict)
		{
			throw Mock.Failure($"The strict mock has no set-up for '{action}'.");
		}
	}

	private void StartTransaction(string transactionCode)
	{
		string code = transactionCode.Trim().ToUpperInvariant();
		SapGuiMockScreen before = _screen;
		SapGuiMockScreen origin = ActiveScreen;
		_popups.Clear();
		Status = MockStatus.None;

		if (Answer(SapGuiMockAction.Transaction(code), origin))
		{
			// A set-up may show a screen that no transaction is bound to; it still belongs to this one.
			if (_screen != before && _screen.TransactionCode is null)
			{
				_transaction = code;
			}
		}
		else if (Mock.FindTransaction(code) is { } screen)
		{
			Show(screen);
		}
		else
		{
			ReportStatus(SapGuiMessageType.Error, $"Transaction {code} does not exist", "00", "343");
		}
	}

	private void ExecuteCommand(string command)
	{
		SapGuiMockAction action = SapGuiMockAction.Command(command);
		Status = MockStatus.None;
		if (Answer(action, ActiveScreen))
		{
			return;
		}

		string text = command.Trim();
		if (string.Equals(text, "/nex", StringComparison.OrdinalIgnoreCase))
		{
			Connection.Close();
		}
		else if (string.Equals(text, "/n", StringComparison.OrdinalIgnoreCase))
		{
			Show(Mock.Home);
		}
		else if (text.StartsWith("/n", StringComparison.OrdinalIgnoreCase))
		{
			StartTransaction(text[2..]);
		}
		else if (string.Equals(text, "/i", StringComparison.OrdinalIgnoreCase))
		{
			Connection.CloseSession(this);
		}
		else if (!text.StartsWith('/'))
		{
			StartTransaction(text);
		}
		else
		{
			ThrowIfStrict(action);
		}
	}
}
