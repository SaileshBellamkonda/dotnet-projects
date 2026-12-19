// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Sap.GuiScripting;

/// <summary>
/// The credentials and options that <see cref="ISapGuiSession.Logon"/> uses to log on to an SAP system.
/// </summary>
/// <remarks>
/// <para>
/// The library never writes the password to a log, echoes it, or passes it on a command line, and <see cref="ToString"/> replaces it with a placeholder. Callers should treat
/// instances as sensitive and avoid keeping them longer than the logon requires.
/// </para>
/// </remarks>
/// <seealso cref="SapGuiMultipleLogonAction"/>
public sealed class SapGuiLogonRequest
{
	/// <summary>
	/// Gets the client to log on to.
	/// </summary>
	/// <value>The client number, for example <c>100</c>.</value>
	public required string Client { get; init; }

	/// <summary>
	/// Gets the user name.
	/// </summary>
	/// <value>The SAP user name.</value>
	public required string User { get; init; }

	/// <summary>
	/// Gets the password.
	/// </summary>
	/// <value>The SAP password.</value>
	public required string Password { get; init; }

	/// <summary>
	/// Gets the new password, when the password is to be changed during the logon.
	/// </summary>
	/// <value>
	/// The new password, or <see langword="null"/> to keep the password. It is used when SAP asks for a new password, and it also requests a change that SAP does not ask
	/// for. SAP allows such a change only once a day.
	/// </value>
	public string? NewPassword { get; init; }

	/// <summary>
	/// Gets the logon language.
	/// </summary>
	/// <value>The language key, for example <c>EN</c>, or <see langword="null"/> to keep the default of the SAP system.</value>
	public string? Language { get; init; }

	/// <summary>
	/// Gets how the multiple-logon dialog is answered.
	/// </summary>
	/// <value>The action to take. The default is <see cref="SapGuiMultipleLogonAction.Fail"/>.</value>
	public SapGuiMultipleLogonAction MultipleLogon { get; init; } = SapGuiMultipleLogonAction.Fail;

	/// <summary>
	/// Formats the request without the passwords.
	/// </summary>
	/// <returns>A description that contains the client, user, language, and multiple-logon action, and placeholders for the passwords.</returns>
	public override string ToString() => $"{nameof(SapGuiLogonRequest)} {{ {nameof(Client)} = {Client}, {nameof(User)} = {User}, {nameof(Language)} = {Language}, {nameof(MultipleLogon)} = {MultipleLogon}, {nameof(Password)} = ***, {nameof(NewPassword)} = {(NewPassword is null ? "none" : "***")} }}";
}
