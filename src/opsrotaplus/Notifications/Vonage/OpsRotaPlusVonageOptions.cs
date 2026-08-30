// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Provides configuration options for Vonage integration in the OpsRotaPlus system.
/// </summary>
/// <remarks>
/// <para>
/// Vonage's SMS and Voice APIs authenticate differently, and this options class holds both credential sets:
/// the classic SMS API uses HTTP Basic auth built from <see cref="ApiKey"/>/<see cref="ApiSecret"/>, while the
/// Voice API requires a signed JWT built from <see cref="ApplicationId"/>/<see cref="ApplicationPrivateKey"/> (a
/// Vonage Application, not the account-level API key). The Vonage .NET SDK's own <c>Credentials</c> type prefers
/// Bearer over Basic whenever both are present on one instance, so the DI extension constructs two separate
/// <c>VonageClient</c> instances from this one options class - one per auth type - rather than sharing a single
/// client between <c>SmsClient</c> and <c>VoiceClient</c>.
/// </para>
/// <para>
/// <list type="bullet">
///   <item>All required properties are validated using data annotations.</item>
///   <item>Credentials should be stored securely using environment variables or secret management.</item>
///   <item>Phone numbers must be in E.164 format.</item>
/// </list>
/// </para>
/// </remarks>
/// <seealso href="https://developer.vonage.com/en/messaging/sms/overview"/>
/// <seealso href="https://developer.vonage.com/en/voice/voice-api/overview"/>
public sealed class OpsRotaPlusVonageOptions
{
	/// <summary>
	/// Gets or sets the Vonage account API key, used for SMS Basic authentication.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the API key, or <see langword="null"/> if not configured.
	/// </value>
	/// <remarks>
	/// <b>Security:</b> Treat as a secret; retrieve from secure configuration sources.
	/// </remarks>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/> or empty during validation.</exception>
	[Required]
	public string? ApiKey { get; set; }

	/// <summary>
	/// Gets or sets the Vonage account API secret, used for SMS Basic authentication.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the API secret, or <see langword="null"/> if not configured.
	/// </value>
	/// <remarks>
	/// <b>Security:</b> Store securely and rotate regularly. Never log or expose this value.
	/// </remarks>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/> or empty during validation.</exception>
	[Required]
	public string? ApiSecret { get; set; }

	/// <summary>
	/// Gets or sets the Vonage Application ID used for Voice API JWT authentication.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the application's GUID, or <see langword="null"/> if not configured.
	/// </value>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/> or empty during validation.</exception>
	/// <seealso href="https://developer.vonage.com/en/application/overview"/>
	[Required]
	public string? ApplicationId { get; set; }

	/// <summary>
	/// Gets or sets the Vonage Application's private key contents, used to sign Voice API JWTs.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> containing the PEM-encoded private key, or <see langword="null"/> if not configured.
	/// </value>
	/// <remarks>
	/// This is the actual key file contents, not a path to the key file.
	/// <para>
	/// <b>Security:</b> Store securely and rotate regularly. Never log or expose this value.
	/// </para>
	/// </remarks>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/> or empty during validation.</exception>
	[Required]
	public string? ApplicationPrivateKey { get; set; }

	/// <summary>
	/// Gets or sets the Vonage-registered phone number used as the sender for outbound SMS and voice communications.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the phone number in E.164 format, or <see langword="null"/> if not configured.
	/// </value>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/>, empty, or not a valid E.164 phone number during validation.</exception>
	[Required]
	public string? FromPhoneNumber { get; set; }
}
