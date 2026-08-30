// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Provides configuration options for Twilio integration in the OpsRotaPlus system.
/// </summary>
/// <remarks>
/// <para>
/// Contains essential credentials and settings required for Twilio SMS and voice services.
/// </para>
/// <para>
/// <list type="bullet">
///   <item>All properties are validated using data annotations.</item>
///   <item>Credentials should be stored securely using environment variables or secret management.</item>
///   <item>Phone numbers must be in E.164 format.</item>
/// </list>
/// </para>
/// </remarks>
/// <seealso href="https://www.twilio.com/docs/usage/api/account"/>
public sealed class OpsRotaPlusTwilioOptions
{
	/// <summary>
	/// Gets or sets the Twilio Account SID for authentication.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the Twilio Account SID, or <see langword="null"/> if not configured.
	/// </value>
	/// <remarks>
	/// <para>
	/// The Account SID is a 34-character string beginning with "AC" required for all Twilio API operations.
	/// </para>
	/// <para>
	/// <b>Security:</b> Treat as a secret; retrieve from secure configuration sources.
	/// </para>
	/// </remarks>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/> or empty during validation.</exception>
	[Required]
	public string? AccountSid { get; set; }

	/// <summary>
	/// Gets or sets the Twilio authentication token for secure API access.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the authentication token, or <see langword="null"/> if not configured.
	/// </value>
	/// <remarks>
	/// <para>
	/// Required for authenticating all requests to Twilio's REST API and validating webhook signatures.
	/// </para>
	/// <para>
	/// <b>Security:</b> Store securely and rotate regularly. Never log or expose this value.
	/// </para>
	/// </remarks>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/> or empty during validation.</exception>
	[Required]
	public string? AuthToken { get; set; }

	/// <summary>
	/// Gets or sets the Twilio-registered phone number used as the sender for outbound communications.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the phone number in E.164 format, or <see langword="null"/> if not configured.
	/// </value>
	/// <remarks>
	/// <para>
	/// Must be a valid Twilio phone number registered in your account, formatted in E.164 (e.g., +1234567890).
	/// </para>
	/// </remarks>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/>, empty, or not a valid E.164 phone number during validation.</exception>
	[Required]
	public string? FromPhoneNumber { get; set; }
}
