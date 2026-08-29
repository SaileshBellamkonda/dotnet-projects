// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Provides configuration options for Plivo integration in the OpsRotaPlus system.
/// </summary>
/// <remarks>
/// <para>
/// Contains essential credentials and settings required for Plivo SMS and voice services.
/// </para>
/// <para>
/// <list type="bullet">
///   <item>All properties are validated using data annotations.</item>
///   <item>Credentials should be stored securely using environment variables or secret management.</item>
///   <item>Phone numbers must be in E.164 format.</item>
/// </list>
/// </para>
/// </remarks>
/// <seealso href="https://www.plivo.com/docs/sms/api/message#introduction"/>
public sealed class OpsRotaPlusPlivoOptions
{
	/// <summary>
	/// Gets or sets the Plivo Auth ID for authentication.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the Plivo Auth ID, or <see langword="null"/> if not configured.
	/// </value>
	/// <remarks>
	/// <para>
	/// The Auth ID identifies the Plivo account and is required for all Plivo API operations.
	/// </para>
	/// <para>
	/// <b>Security:</b> Treat as a secret; retrieve from secure configuration sources.
	/// </para>
	/// </remarks>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/> or empty during validation.</exception>
	[Required]
	public string? AuthId { get; set; }

	/// <summary>
	/// Gets or sets the Plivo Auth Token for secure API access.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the Auth Token, or <see langword="null"/> if not configured.
	/// </value>
	/// <remarks>
	/// <para>
	/// Required for authenticating all requests to Plivo's REST API.
	/// </para>
	/// <para>
	/// <b>Security:</b> Store securely and rotate regularly. Never log or expose this value.
	/// </para>
	/// </remarks>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/> or empty during validation.</exception>
	[Required]
	public string? AuthToken { get; set; }

	/// <summary>
	/// Gets or sets the Plivo-registered phone number used as the sender for outbound communications.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the phone number in E.164 format, or <see langword="null"/> if not configured.
	/// </value>
	/// <remarks>
	/// <para>
	/// Must be a valid Plivo phone number registered in your account, formatted in E.164 (e.g., +1234567890).
	/// </para>
	/// </remarks>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/>, empty, or not a valid E.164 phone number during validation.</exception>
	[Required]
	public string? FromPhoneNumber { get; set; }

	/// <summary>
	/// Gets or sets the URL Plivo fetches for call-flow instructions (Plivo XML) once an outbound call is answered.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the answer URL, or <see langword="null"/> if not configured.
	/// </value>
	/// <remarks>
	/// <para>
	/// Unlike Twilio, which accepts inline TwiML markup directly in the call-creation request, Plivo's Voice API
	/// always fetches call-flow instructions from a caller-hosted URL - there is no inline-markup equivalent.
	/// <see cref="OpsRotaPlusPhoneCallNotificationService"/> appends the outbound message as a URL-encoded
	/// <c>text</c> query parameter to this URL; the endpoint it points at is responsible for rendering that value
	/// into Plivo XML (e.g. <c>&lt;Response&gt;&lt;Speak&gt;{text}&lt;/Speak&gt;&lt;/Response&gt;</c>).
	/// </para>
	/// </remarks>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/> or empty during validation.</exception>
	/// <seealso href="https://www.plivo.com/docs/voice/api/call/make-a-call"/>
	[Required]
	[SuppressMessage("Design", "CA1056:URI-like properties should not be strings",
		Justification = "The message is appended to this URL as a query parameter before use, so it is treated as a template, not a navigable Uri.")]
	public string? AnswerUrl { get; set; }
}
