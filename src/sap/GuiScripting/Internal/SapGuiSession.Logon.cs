// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting.Internal;

internal sealed partial class SapGuiSession
{
	private const string LOGON_CLIENT_ID = "wnd[0]/usr/txtRSYST-MANDT";
	private const string LOGON_USER_ID = "wnd[0]/usr/txtRSYST-BNAME";
	private const string LOGON_PASSWORD_ID = "wnd[0]/usr/pwdRSYST-BCODE";
	private const string LOGON_LANGUAGE_ID = "wnd[0]/usr/txtRSYST-LANGU";
	private const string NEW_PASSWORD_ID = "wnd[1]/usr/pwdRSYST-NCODE";
	private const string NEW_PASSWORD_REPEAT_ID = "wnd[1]/usr/pwdRSYST-NCOD2";
	private const string MULTI_LOGON_END_OTHERS_ID = "wnd[1]/usr/radMULTI_LOGON_OPT1";
	private const string MULTI_LOGON_KEEP_OTHERS_ID = "wnd[1]/usr/radMULTI_LOGON_OPT2";
	private const string MULTI_LOGON_TERMINATE_ID = "wnd[1]/usr/radMULTI_LOGON_OPT3";

	// A logon shows at most a few dialogs one after the other; the limit keeps a dialog that does not close from looping.
	private const int MAX_LOGON_DIALOGS = 5;

	/// <inheritdoc />
	public SapGuiLogonResult Logon(SapGuiLogonRequest request)
	{
		ArgumentNullException.ThrowIfNull(request);
		ThrowIfDisposed();

		return TraceLogon(() => PerformLogon(request), request.Client, singleSignOn: false);
	}

	private SapGuiLogonResult TraceLogon(Func<SapGuiLogonResult> logon, string? client, bool singleSignOn)
	{
		SapGuiLog.LogonStarted(Context.Logger);
		using Activity? activity = StartActivity(SapGuiTracing.LOGON);
		activity?.SetTag(SapGuiTracing.CLIENT_TAG, client).SetTag(SapGuiTracing.SINGLE_SIGN_ON_TAG, singleSignOn);
		try
		{
			SapGuiLogonResult result = logon();
			SapGuiLog.LogonFinished(Context.Logger, result.Status);
			activity?.SetTag(SapGuiTracing.LOGON_STATUS_TAG, result.Status.ToString());
			if (!result.Succeeded)
			{
				activity?.SetStatus(ActivityStatusCode.Error, result.Status.ToString());
				if (Context.Options.FailureCapture.Enabled)
				{
					result.ScreenCapture = Record();
				}
			}

			return result;
		}
		catch (Exception ex) when (SapGuiTracing.Fail(activity, ex))
		{
			throw;
		}
	}

	private static SapGuiLogonResult Refused(SapGuiLogonStatus status, string message, SapGuiStatusMessage? statusMessage = null) =>
		new() { Status = status, Message = message, StatusMessage = statusMessage };

	// The numbers of message class 00 are the same in every logon language.
	private static SapGuiLogonStatus Classify(SapGuiStatusMessage status) =>
		!string.Equals(status.MessageId.Trim(), "00", StringComparison.Ordinal)
			? SapGuiLogonStatus.Failed
			: status.MessageNumber.Trim() switch
			{
				"152" => SapGuiLogonStatus.InvalidLogon,
				"158" or "200" => SapGuiLogonStatus.UserLocked,
				"153" => SapGuiLogonStatus.PasswordChangeNeeded,
				"183" or "186" or "187" or "194" => SapGuiLogonStatus.NewPasswordRejected,
				"163" or "166" => SapGuiLogonStatus.InvalidClient,
				"055" or "278" => SapGuiLogonStatus.MissingInput,
				_ => SapGuiLogonStatus.Failed,
			};

	private SapGuiLogonResult PerformLogon(SapGuiLogonRequest request)
	{
		// Probed rather than caught, so that a session without a logon screen is a result and not a captured failure.
		if (!TryFindById(LOGON_CLIENT_ID, out ISapGuiTextField? client)
			|| !TryFindById(LOGON_USER_ID, out ISapGuiTextField? user)
			|| !TryFindById(LOGON_PASSWORD_ID, out ISapGuiTextField? password))
		{
			return Refused(SapGuiLogonStatus.LogonScreenNotDisplayed, "The logon screen is not displayed.");
		}

		client.Text = request.Client;
		user.Text = request.User;
		password.Text = request.Password;
		if (!string.IsNullOrEmpty(request.Language))
		{
			FindById<ISapGuiTextField>(LOGON_LANGUAGE_ID).Text = request.Language;
		}

		bool changing = !string.IsNullOrEmpty(request.NewPassword);
		if (changing)
		{
			// F5 is "New password" on the logon screen.
			SendVKey(SapGuiVKey.F5);
		}
		else
		{
			PressEnter();
		}

		bool submitted = false;
		bool multipleLogonAnswered = false;
		string notice = string.Empty;
		for (int dialog = 0; dialog < MAX_LOGON_DIALOGS; dialog++)
		{
			if (TryFindById(NEW_PASSWORD_ID, out ISapGuiTextField? newPassword))
			{
				if (!changing || submitted)
				{
					return RefuseNewPasswordDialog(submitted);
				}

				newPassword.Text = request.NewPassword!;
				FindById<ISapGuiTextField>(NEW_PASSWORD_REPEAT_ID).Text = request.NewPassword!;
				PressEnter();
				submitted = true;
			}
			else if (!multipleLogonAnswered && TryFindById(MULTI_LOGON_END_OTHERS_ID, out ISapGuiRadioButton? _))
			{
				multipleLogonAnswered = true;
				string? refusal = AnswerMultipleLogonDialog(request.MultipleLogon);
				if (refusal is not null)
				{
					return Refused(SapGuiLogonStatus.AlreadyLoggedOn, refusal);
				}
			}
			else if (ReadSystemMessageBeforeLogon() is { } text)
			{
				// Messages such as "You can change your password only once a day" hold the logon until they are confirmed.
				notice = text;
				PressEnter();
			}
			else
			{
				break;
			}
		}

		SapGuiStatusMessage status = StatusBar;
		// The absence of the logon fields proves nothing, because a popup hides them; the session has a user only after the logon.
		if (string.IsNullOrWhiteSpace(Info.User))
		{
			string message = GetPopup()?.Message ?? status.Text;
			SapGuiLogonStatus outcome = Classify(status);
			return Refused(submitted && outcome == SapGuiLogonStatus.Failed ? SapGuiLogonStatus.NewPasswordRejected : outcome, message, status);
		}

		return new SapGuiLogonResult
		{
			Status = changing && !submitted ? SapGuiLogonStatus.LoggedOnPasswordNotChanged : SapGuiLogonStatus.LoggedOn,
			Message = notice.Length > 0 ? notice : status.Text,
			StatusMessage = status,
			PasswordChanged = submitted,
			Session = this,
		};
	}

	private string? ReadSystemMessageBeforeLogon()
	{
		ISapGuiPopup? popup = GetPopup();
		if (popup is null)
		{
			return null;
		}

		SapGuiSessionInfo info = Info;
		return string.IsNullOrWhiteSpace(info.User) && string.Equals(info.Program, SYSTEM_MESSAGE_PROGRAM, StringComparison.OrdinalIgnoreCase) ? popup.Message : null;
	}

	private SapGuiLogonResult RefuseNewPasswordDialog(bool submitted)
	{
		SapGuiStatusMessage status = StatusBar;
		string message = status.Text.Length > 0 ? status.Text : GetPopup()?.Message ?? string.Empty;

		// Cancelling the dialogs returns to the logon screen, so that the caller can log on again.
		try
		{
			for (int dialog = 0; dialog < MAX_LOGON_DIALOGS && GetPopup() is { } popup; dialog++)
			{
				popup.Cancel();
			}
		}
		catch (SapGuiException ex)
		{
			SapGuiLog.LogonDialogNotCancelled(Context.Logger, ex);
		}

		return Refused(submitted ? SapGuiLogonStatus.NewPasswordRejected : SapGuiLogonStatus.PasswordChangeNeeded, message, status);
	}

	// Returns why the logon was stopped, or null when it continues.
	private string? AnswerMultipleLogonDialog(SapGuiMultipleLogonAction action)
	{
		SapGuiLog.MultipleLogonAnswered(Context.Logger, action);
		string optionId = action switch
		{
			SapGuiMultipleLogonAction.EndOtherLogons => MULTI_LOGON_END_OTHERS_ID,
			SapGuiMultipleLogonAction.ContinueWithoutEnding => MULTI_LOGON_KEEP_OTHERS_ID,
			_ => MULTI_LOGON_TERMINATE_ID,
		};

		// A system can leave out the option that keeps the other logons; the logon is then stopped rather than answered with another option.
		bool offered = TryFindById(optionId, out ISapGuiRadioButton? option);
		(option ?? FindById<ISapGuiRadioButton>(MULTI_LOGON_TERMINATE_ID)).Select();
		PressEnter();

		if (!offered)
		{
			return "Logon stopped because the system does not offer to continue without ending the other logons.";
		}

		return action == SapGuiMultipleLogonAction.Fail ? "Logon stopped because the user is already logged on to the system." : null;
	}
}
