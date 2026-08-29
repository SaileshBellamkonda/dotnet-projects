// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Provides configuration options for Gmail (Google Workspace) integration in the OpsRotaPlus system.
/// </summary>
/// <remarks>
/// <para>
/// A bare Google service account cannot send Gmail on its own - Gmail send requires domain-wide delegation: a
/// Google Workspace administrator authorizes the service account's client ID for the <c>gmail.send</c> scope in
/// the Admin console, after which the service account may impersonate <see cref="SenderEmail"/> specifically (not
/// any account) via <see cref="ServiceAccountCredential.Initializer.User"/>. This is a Workspace-only capability -
/// it does not work against a plain, non-Workspace Gmail account.
/// </para>
/// <list type="bullet">
///   <item>All required properties are validated using data annotations.</item>
///   <item><see cref="PrivateKey"/> should be stored securely using environment variables or secret management.</item>
/// </list>
/// </remarks>
/// <seealso href="https://developers.google.com/workspace/gmail/api/guides/sending">Gmail API: sending email</seealso>
/// <seealso href="https://developers.google.com/identity/protocols/oauth2/service-account#delegatingauthority">Google Workspace domain-wide delegation</seealso>
public sealed class OpsRotaPlusGmailOptions
{
	/// <summary>
	/// Gets or sets the service account's client email address (the <c>client_email</c> field of its JSON key,
	/// ending in <c>.iam.gserviceaccount.com</c>).
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the service account's client email, or <see langword="null"/> if not configured.
	/// </value>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/> or empty during validation.</exception>
	[Required]
	public string? ServiceAccountEmail { get; set; }

	/// <summary>
	/// Gets or sets the service account's PKCS8 private key (the <c>private_key</c> field of its JSON key).
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the PEM-encoded private key, or <see langword="null"/> if not configured.
	/// </value>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/> or empty during validation.</exception>
	/// <remarks>
	/// <b>Security:</b> Store securely and rotate regularly. Never log or expose this value.
	/// </remarks>
	[Required]
	public string? PrivateKey { get; set; }

	/// <summary>
	/// Gets or sets the Google Workspace user mail is sent as, via domain-wide delegation.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing an RFC 5322-compliant address, or <see langword="null"/> if not configured.
	/// </value>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/>, empty, or not a valid email address during validation.</exception>
	[Required]
	[EmailAddress]
	public string? SenderEmail { get; set; }
}
