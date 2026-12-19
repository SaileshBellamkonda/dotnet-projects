// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Testing.Internal;

internal sealed partial class MockSession
{
	private const string CLIENT_ID = "usr/txtRSYST-MANDT";
	private const string USER_ID = "usr/txtRSYST-BNAME";
	private const string PASSWORD_ID = "usr/pwdRSYST-BCODE";
	private const string LANGUAGE_ID = "usr/txtRSYST-LANGU";
	private const string NEW_PASSWORD_ID = "usr/pwdRSYST-NCODE";
	private const string REPEATED_PASSWORD_ID = "usr/pwdRSYST-NCOD2";
	private const string END_OTHERS_ID = "usr/radMULTI_LOGON_OPT1";
	private const string KEEP_OTHERS_ID = "usr/radMULTI_LOGON_OPT2";
	private const string TERMINATE_ID = "usr/radMULTI_LOGON_OPT3";

	private SapGuiMockScreen? _logonScreen;
	private SapGuiMockScreen? _passwordPopup;
	private SapGuiMockScreen? _multipleLogonPopup;
	private SapGuiMockScreen? _noticePopup;
	private (SapGuiMockUser? Account, string UserName, string Client, string Language) _pending;

	// What SAP does for a connection with single sign-on: no logon screen, only the dialogs that still have to be answered.
	internal void SignInWithSingleSignOn(string userName)
	{
		SapGuiMockUser? account = Mock.FindUser(userName);
		if (account is { IsLocked: true })
		{
			ShowLogonScreen();
			Refuse("158", "User is locked. Please notify the person responsible");
			return;
		}

		_pending = (account, userName, Mock.Client ?? "100", "EN");
		Show(new SapGuiMockScreen("SAPMSYST", isPopup: false) { Title = "SAP", Program = "SAPMSYST", ScreenNumber = 20 });
		AskAboutOtherLogons();
	}

	internal void ShowLogonScreen()
	{
		SapGuiMockScreen screen = new("SAPMSYST", isPopup: false) { Title = "SAP", Program = "SAPMSYST", ScreenNumber = 20 };
		screen.TextField(CLIENT_ID, label: "Client");
		screen.TextField(USER_ID, label: "User");
		screen.PasswordField(PASSWORD_ID, label: "Password");
		screen.TextField(LANGUAGE_ID, label: "Logon Language");
		_logonScreen = screen;
		Show(screen);
	}

	internal void SignIn(string userName, string client, string language)
	{
		User = userName.ToUpperInvariant();
		Client = client;
		Language = language.ToUpperInvariant();
		Status = MockStatus.None;
		Show(Mock.Home);
	}

	private bool HandleLogonKey(SapGuiMockScreen screen, SapGuiVKey key)
	{
		if (screen == _logonScreen && key is SapGuiVKey.Enter or SapGuiVKey.F5)
		{
			Submit(changePassword: key == SapGuiVKey.F5);
			return true;
		}

		if (screen != _passwordPopup && screen != _multipleLogonPopup && screen != _noticePopup)
		{
			return false;
		}

		if (key == SapGuiVKey.F12)
		{
			ClosePopup(screen);
		}
		else if (key == SapGuiVKey.Enter)
		{
			Confirm(screen);
		}

		return true;
	}

	private void Submit(bool changePassword)
	{
		Status = MockStatus.None;
		string client = _logonScreen!.Element(CLIENT_ID).Text;
		string userName = _logonScreen.Element(USER_ID).Text;
		string password = _logonScreen.Element(PASSWORD_ID).Text;
		string language = _logonScreen.Element(LANGUAGE_ID).Text;
		SapGuiMockUser? account = Mock.FindUser(userName);

		if (client.Length == 0 || userName.Length == 0 || password.Length == 0)
		{
			Refuse("055", "Fill out all required entry fields");
		}
		else if (Mock.Client is not null && !string.Equals(client, Mock.Client, StringComparison.Ordinal))
		{
			Refuse("163", $"Client {client} is not available on this system");
		}
		else if (Mock.HasUsers && !string.Equals(account?.Password, password, StringComparison.Ordinal))
		{
			Refuse("152", "Name or password is incorrect (repeat logon)");
		}
		else if (account is { IsLocked: true })
		{
			Refuse("158", "User is locked. Please notify the person responsible");
		}
		else
		{
			_pending = (account, userName, client, language.Length == 0 ? "EN" : language);
			AskAboutPassword(changePassword);
		}
	}

	private void Refuse(string messageNumber, string text) => ReportStatus(SapGuiMessageType.Error, text, "00", messageNumber);

	private void AskAboutPassword(bool changePassword)
	{
		if (changePassword && _pending.Account is { HasChangedPasswordToday: true })
		{
			_noticePopup = new SapGuiMockScreen("Information", isPopup: true) { Program = "SAPMSDYP", Message = "You can change your password only once a day" };
			Show(_noticePopup);
		}
		else if (changePassword || _pending.Account is { MustChangePassword: true })
		{
			_passwordPopup = new SapGuiMockScreen("Change password", isPopup: true) { Program = "SAPMSYST", Message = "Enter a new password" };
			_passwordPopup.PasswordField(NEW_PASSWORD_ID);
			_passwordPopup.PasswordField(REPEATED_PASSWORD_ID);
			Show(_passwordPopup);
		}
		else
		{
			AskAboutOtherLogons();
		}
	}

	private void Confirm(SapGuiMockScreen popup)
	{
		Status = MockStatus.None;
		if (popup == _passwordPopup)
		{
			ChangePassword(popup);
		}
		else if (popup == _noticePopup)
		{
			ClosePopup(popup);
			AskAboutOtherLogons();
		}
		else
		{
			bool endOthers = popup.Element(END_OTHERS_ID).IsSelected;
			bool keepOthers = popup.Find(KEEP_OTHERS_ID) is { IsSelected: true };
			ClosePopup(popup);
			if (endOthers)
			{
				EndOtherLogons();
			}

			if (endOthers || keepOthers)
			{
				Complete();
			}
		}
	}

	private void ChangePassword(SapGuiMockScreen popup)
	{
		string newPassword = popup.Element(NEW_PASSWORD_ID).Text;
		SapGuiMockUser? account = _pending.Account;

		if (account is { RejectsNewPasswords: true } || newPassword.Length == 0 || newPassword != popup.Element(REPEATED_PASSWORD_ID).Text || newPassword == account?.Password)
		{
			Refuse("194", "Choose a password that you have not used before");
			return;
		}

		if (account is not null)
		{
			account.Password = newPassword;
			account.MustChangePassword = false;
		}

		ClosePopup(popup);
		AskAboutOtherLogons();
	}

	private void AskAboutOtherLogons()
	{
		if (_pending.Account is not { IsLoggedOnElsewhere: true } account)
		{
			Complete();
			return;
		}

		_multipleLogonPopup = new SapGuiMockScreen("License information for multiple logons", isPopup: true) { Program = "SAPMSYST" };
		_multipleLogonPopup.RadioButton(END_OTHERS_ID, "Continue with this logon and end any other logons");
		if (account.AllowsMultipleLogons)
		{
			_multipleLogonPopup.RadioButton(KEEP_OTHERS_ID, "Continue with this logon without ending any other logons");
		}

		_multipleLogonPopup.RadioButton(TERMINATE_ID, "Terminate this logon", isSelected: true);
		Show(_multipleLogonPopup);
	}

	private void EndOtherLogons()
	{
		foreach (MockConnection other in Connection.Application.Connections.Where(other => other != Connection).ToArray())
		{
			if (other.Sessions.Any(session => string.Equals(session.User, _pending.UserName, StringComparison.OrdinalIgnoreCase)))
			{
				other.Close();
			}
		}
	}

	private void Complete()
	{
		SignIn(_pending.UserName, _pending.Client, _pending.Language);
		Perform(SapGuiMockAction.Logon(User), ActiveScreen, hasDefault: true);
	}
}
