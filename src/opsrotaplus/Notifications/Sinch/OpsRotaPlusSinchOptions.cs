// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Provides configuration options for Sinch integration in the OpsRotaPlus system.
/// </summary>
/// <remarks>
/// <para>
/// Contains essential credentials and settings required for Sinch's SMS and Voice APIs.
/// </para>
/// <para>
/// Sinch's account-level credentials (<see cref="ProjectId"/>/<see cref="KeyId"/>/<see cref="KeySecret"/>)
/// authenticate the SMS API via OAuth, while the Voice API authenticates separately with a Voice-application-scoped
/// key pair (<see cref="ApplicationKey"/>/<see cref="ApplicationSecret"/>) signing each request. Unlike Vonage -
/// the only other vendor in this family with two distinct credential types - a single <c>SinchClient</c> instance
/// serves both: <c>SinchClient.Sms</c> uses the account-level OAuth credentials captured at construction, while
/// <c>SinchClient.Voice(applicationKey, applicationSecret)</c> builds a signed-auth wrapper around the same
/// underlying <see cref="System.Net.Http.HttpClient"/>, which the phone call service does once - no second client construction needed.
/// </para>
/// <para>
/// <list type="bullet">
///   <item>All properties are validated using data annotations.</item>
///   <item>Credentials should be stored securely using environment variables or secret management.</item>
///   <item>Phone numbers must be in E.164 format.</item>
/// </list>
/// </para>
/// </remarks>
/// <seealso href="https://developers.sinch.com/docs/sms/getting-started/"/>
/// <seealso href="https://developers.sinch.com/docs/voice/api-reference/"/>
public sealed class OpsRotaPlusSinchOptions
{
	/// <summary>
	/// Gets or sets the Sinch project ID used to authenticate SMS API requests.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the project ID, or <see langword="null"/> if not configured.
	/// </value>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/> or empty during validation.</exception>
	[Required]
	public string? ProjectId { get; set; }

	/// <summary>
	/// Gets or sets the Sinch account access key ID used to authenticate SMS API requests.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the access key ID, or <see langword="null"/> if not configured.
	/// </value>
	/// <remarks>
	/// <b>Security:</b> Store securely and rotate regularly. Never log or expose this value.
	/// </remarks>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/> or empty during validation.</exception>
	[Required]
	public string? KeyId { get; set; }

	/// <summary>
	/// Gets or sets the Sinch account access key secret used to authenticate SMS API requests.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the access key secret, or <see langword="null"/> if not configured.
	/// </value>
	/// <remarks>
	/// <b>Security:</b> Store securely and rotate regularly. Never log or expose this value.
	/// </remarks>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/> or empty during validation.</exception>
	[Required]
	public string? KeySecret { get; set; }

	/// <summary>
	/// Gets or sets the Sinch Voice application key used to authenticate Voice API requests.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the Voice application key, or <see langword="null"/> if not configured.
	/// </value>
	/// <remarks>
	/// A Voice application is a separate resource from the account-level project used for SMS - see the class
	/// remarks for why both credential types are needed.
	/// </remarks>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/> or empty during validation.</exception>
	[Required]
	public string? ApplicationKey { get; set; }

	/// <summary>
	/// Gets or sets the Sinch Voice application secret used to authenticate Voice API requests.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the Voice application secret, or <see langword="null"/> if not configured.
	/// </value>
	/// <remarks>
	/// <b>Security:</b> Store securely and rotate regularly. Never log or expose this value.
	/// </remarks>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/> or empty during validation.</exception>
	[Required]
	public string? ApplicationSecret { get; set; }

	/// <summary>
	/// Gets or sets the Sinch-registered phone number used as the sender for outbound SMS.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the phone number in E.164 format, or <see langword="null"/> if not configured.
	/// </value>
	/// <exception cref="ValidationException">Thrown if the value is <see langword="null"/>, empty, or not a valid E.164 phone number during validation.</exception>
	[Required]
	public string? FromPhoneNumber { get; set; }
}
