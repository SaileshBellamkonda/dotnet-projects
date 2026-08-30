// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Provides configuration options for Telnyx integration in the OpsRotaPlus system.
/// </summary>
/// <remarks>
/// <para>
/// Contains essential credentials and settings required for Telnyx SMS and Call Control voice services.
/// </para>
/// <para>
/// <list type="bullet">
///   <item>All properties are validated using data annotations.</item>
///   <item>Credentials should be stored securely using environment variables or secret management.</item>
///   <item>Phone numbers must be in E.164 format.</item>
/// </list>
/// </para>
/// </remarks>
/// <seealso href="https://developers.telnyx.com/api/messaging/send-message"/>
/// <seealso href="https://developers.telnyx.com/docs/voice/programmable-voice/call-control"/>
public sealed class OpsRotaPlusTelnyxOptions
{
	/// <summary>
	/// Gets or sets the Telnyx API key (v2) for authentication.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the API key, or <see langword="null"/> if not configured.
	/// </value>
	/// <remarks>
	/// <b>Security:</b> Store securely and rotate regularly. Never log or expose this value.
	/// </remarks>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/> or empty during validation.</exception>
	[Required]
	public string? ApiKey { get; set; }

	/// <summary>
	/// Gets or sets the Telnyx-registered phone number used as the sender for outbound communications.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the phone number in E.164 format, or <see langword="null"/> if not configured.
	/// </value>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/>, empty, or not a valid E.164 phone number during validation.</exception>
	[Required]
	public string? FromPhoneNumber { get; set; }

	/// <summary>
	/// Gets or sets the ID of the Telnyx Call Control Connection outbound calls are dialed through.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the Call Control Connection ID, or <see langword="null"/> if not configured.
	/// </value>
	/// <remarks>
	/// Unlike Twilio/Plivo, every Telnyx Call Control dial must be bound to a caller-provisioned Connection resource
	/// (Mission Control Portal &gt; Voice &gt; Programmable Voice); there is no bare from/to call shape.
	/// </remarks>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/> or empty during validation.</exception>
	/// <seealso href="https://developers.telnyx.com/docs/voice/programmable-voice/quickstart"/>
	[Required]
	public string? ConnectionId { get; set; }

	/// <summary>
	/// Gets or sets the URL Telnyx sends Call Control webhooks to for outbound calls (e.g. <c>call.answered</c>).
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the webhook URL, or <see langword="null"/> if not configured.
	/// </value>
	/// <remarks>
	/// <para>
	/// Telnyx's Call Control API is asynchronous and webhook-driven: dialing a number rings it, but speaking a
	/// message requires a separate <c>actions/speak</c> command issued once the call answers - an event this
	/// webhook-receiver-less notification-channel library has no way to observe. <see cref="OpsRotaPlusPhoneCallNotificationService"/>
	/// therefore delegates that step to the caller-hosted endpoint at this URL, passing the outbound message
	/// through as the call's <c>client_state</c> (Telnyx's mechanism for round-tripping opaque, Base64-encoded data
	/// to every subsequent webhook for a call) so the endpoint knows what to speak once <c>call.answered</c> fires.
	/// </para>
	/// </remarks>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/> or empty during validation.</exception>
	/// <seealso href="https://developers.telnyx.com/docs/voice/programmable-voice/receiving-webhooks"/>
	[Required]
	[SuppressMessage("Design", "CA1056:URI-like properties should not be strings",
		Justification = "Bound directly to CallControlDialOptions.WebhookUrl (also a string) and never navigated by this class itself.")]
	public string? WebhookUrl { get; set; }
}
