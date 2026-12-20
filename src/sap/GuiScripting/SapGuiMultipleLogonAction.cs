// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// Selects how <see cref="ISapGuiSession.Logon"/> answers SAP's multiple-logon dialog.
/// </summary>
/// <remarks>
/// <para>
/// SAP shows the dialog when the same user is already logged on to the same system and client.
/// </para>
/// </remarks>
/// <seealso cref="SapGuiLogonRequest"/>
public enum SapGuiMultipleLogonAction
{
	/// <summary>Terminates the logon and raises a <see cref="SapGuiLogonException"/>.</summary>
	Fail = 0,

	/// <summary>Ends the other logons of the user and continues with this one.</summary>
	EndOtherLogons = 1,

	/// <summary>Continues with this logon and keeps the other logons.</summary>
	ContinueWithoutEnding = 2,
}
