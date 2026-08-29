// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Provides configuration options for Microsoft Outlook (Microsoft Graph) integration in the OpsRotaPlus system.
/// </summary>
/// <remarks>
/// <para>
/// Authenticates app-only via <see cref="ClientSecretCredential"/> (the client credentials flow, scoped to
/// <c>https://graph.microsoft.com/.default</c>) rather than a signed-in user - there is no interactive user in an
/// OpsRotaPlus notification-dispatch path. App-only mail sending requires the <c>Mail.Send</c> Graph application
/// permission, admin-consented in the tenant, and is scoped to <see cref="SenderUserPrincipalName"/>'s mailbox
/// specifically via Exchange Online application access policy - <c>Mail.Send</c> is otherwise tenant-wide.
/// </para>
/// <list type="bullet">
///   <item>All required properties are validated using data annotations.</item>
///   <item><see cref="ClientSecret"/> should be stored securely using environment variables or secret management.</item>
/// </list>
/// </remarks>
/// <seealso href="https://learn.microsoft.com/en-us/graph/api/user-sendmail">Microsoft Graph: user: sendMail</seealso>
/// <seealso href="https://learn.microsoft.com/en-us/graph/auth-v2-service">Microsoft identity platform app-only access</seealso>
public sealed class OpsRotaPlusOutlookOptions
{
	/// <summary>
	/// Gets or sets the Microsoft Entra ID (Azure AD) tenant identifier the app registration belongs to.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the tenant's GUID or verified domain name, or <see langword="null"/> if not configured.
	/// </value>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/> or empty during validation.</exception>
	[Required]
	public string? TenantId { get; set; }

	/// <summary>
	/// Gets or sets the application (client) identifier of the app registration used for app-only authentication.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the application's GUID, or <see langword="null"/> if not configured.
	/// </value>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/> or empty during validation.</exception>
	[Required]
	public string? ClientId { get; set; }

	/// <summary>
	/// Gets or sets the client secret used to authenticate the app registration.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the client secret value, or <see langword="null"/> if not configured.
	/// </value>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/> or empty during validation.</exception>
	/// <remarks>
	/// <b>Security:</b> Store securely and rotate regularly. Never log or expose this value.
	/// </remarks>
	[Required]
	public string? ClientSecret { get; set; }

	/// <summary>
	/// Gets or sets the user principal name (mailbox) that outbound mail is sent as, via app-only <c>Mail.Send</c>.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing an RFC 5322-compliant address, or <see langword="null"/> if not configured.
	/// </value>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/>, empty, or not a valid email address during validation.</exception>
	[Required]
	[EmailAddress]
	public string? SenderUserPrincipalName { get; set; }
}
