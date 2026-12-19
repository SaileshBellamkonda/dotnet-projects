// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

internal sealed partial class SapGuiSession
{
	/// <summary>
	/// Finishes a logon that the SAP server does from the Windows or certificate identity of the caller, answering the dialogs on the way.
	/// </summary>
	/// <param name="multipleLogon">How to answer the multiple-logon dialog.</param>
	/// <returns>The outcome.</returns>
	internal SapGuiLogonResult LogonWithSingleSignOn(SapGuiMultipleLogonAction multipleLogon)
	{
		ThrowIfDisposed();
		return TraceLogon(() => CompleteSingleSignOn(multipleLogon), client: null, singleSignOn: true);
	}

	private SapGuiLogonResult CompleteSingleSignOn(SapGuiMultipleLogonAction multipleLogon)
	{
		bool multipleLogonAnswered = false;
		string notice = string.Empty;
		for (int dialog = 0; dialog < MAX_LOGON_DIALOGS; dialog++)
		{
			if (!multipleLogonAnswered && TryFindById(MULTI_LOGON_END_OTHERS_ID, out ISapGuiRadioButton? _))
			{
				multipleLogonAnswered = true;
				string? refusal = AnswerMultipleLogonDialog(multipleLogon);
				if (refusal is not null)
				{
					return Refused(SapGuiLogonStatus.AlreadyLoggedOn, refusal);
				}
			}
			else if (ReadSystemMessageBeforeLogon() is { } text)
			{
				notice = text;
				PressEnter();
			}
			else
			{
				break;
			}
		}

		SapGuiStatusMessage status = StatusBar;
		if (string.IsNullOrWhiteSpace(Info.User))
		{
			string message = status.Text.Length > 0 ? status.Text : "SAP did not sign the user on; it may show its logon screen because single sign-on is not set up.";
			return Refused(SapGuiLogonStatus.SingleSignOnNotPerformed, message, status);
		}

		return new SapGuiLogonResult
		{
			Status = SapGuiLogonStatus.LoggedOn,
			Message = notice.Length > 0 ? notice : status.Text,
			StatusMessage = status,
			Session = this,
		};
	}
}
