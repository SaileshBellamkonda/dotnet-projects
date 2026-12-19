// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// The outcome of a logon.
/// </summary>
/// <remarks>
/// <para>
/// The outcome is taken from the dialogs that SAP shows and from the number of its logon message, so it does not depend on the logon language.
/// </para>
/// </remarks>
public enum SapGuiLogonStatus
{
	/// <summary>The user is logged on; a requested password change was made.</summary>
	LoggedOn = 0,

	/// <summary>The user is logged on, but SAP did not offer the requested password change, for example because a password can be changed only once a day.</summary>
	LoggedOnPasswordNotChanged = 1,

	/// <summary>The user name or password is incorrect.</summary>
	InvalidLogon = 2,

	/// <summary>The user is locked, or password logon is no longer possible after too many failed attempts.</summary>
	UserLocked = 3,

	/// <summary>SAP asks for a new password; log on again with <see cref="SapGuiLogonRequest.NewPassword"/>.</summary>
	PasswordChangeNeeded = 4,

	/// <summary>SAP did not accept the new password, for example because it breaks a password rule.</summary>
	NewPasswordRejected = 5,

	/// <summary>The client does not exist or is locked against logon.</summary>
	InvalidClient = 6,

	/// <summary>A required logon field is empty.</summary>
	MissingInput = 7,

	/// <summary>The user is already logged on, and the logon was stopped as <see cref="SapGuiLogonRequest.MultipleLogon"/> states.</summary>
	AlreadyLoggedOn = 8,

	/// <summary>The session does not show the logon screen.</summary>
	LogonScreenNotDisplayed = 9,

	/// <summary>The logon failed for another reason; see <see cref="SapGuiLogonResult.Message"/>.</summary>
	Failed = 10,

	/// <summary>A single sign-on logon was asked for, but SAP did not sign the user on.</summary>
	SingleSignOnNotPerformed = 11,
}
