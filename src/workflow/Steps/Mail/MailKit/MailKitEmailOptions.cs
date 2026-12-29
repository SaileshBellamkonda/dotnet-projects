// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Mail;

/// <summary>What the MailKit sender of <c>AddMailKitEmailSteps</c> can do beyond <see cref="SmtpSettings"/>.</summary>
/// <remarks>
/// <para>
/// Configure the options under the service key of the registration, as the settings are. Without <see cref="OAuth2Connection"/> they change nothing.
/// </para>
/// </remarks>
public sealed class MailKitEmailOptions
{
	/// <summary>Gets or sets the connection whose OAuth2 access token signs in with <c>XOAUTH2</c>.</summary>
	/// <value>
	/// The name of a connection with <c>Auth:Kind</c> <c>OAuth2</c>, or <see langword="null"/>. Each send step asks for the connection under its own step name. With
	/// a connection, <see cref="SmtpSettings.UseSSL"/> has to be <see langword="true"/>, <see cref="UserName"/> has to be set, <see cref="SmtpSettings.Credential"/>
	/// has to be left out, and the host registers the connection services with <c>AddConnections</c>.
	/// </value>
	public string? OAuth2Connection { get; set; }

	/// <summary>Gets or sets the account that signs in with the token, which is usually the address of the mailbox.</summary>
	/// <value>The user name of <c>XOAUTH2</c>. It is used with <see cref="OAuth2Connection"/> only.</value>
	public string? UserName { get; set; }
}
