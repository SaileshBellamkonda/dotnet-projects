// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Http.Models;

/// <summary>
/// Represents a strongly-typed model for OAuth2 token endpoint responses, including access, refresh, and expiration data.
/// </summary>
/// <remarks>
/// <para>
/// This class is designed to map directly to OAuth2 token endpoint responses as defined in RFC 6749 and OpenID Connect Core 1.0, supporting secure authentication and authorization flows for modern APIs.
/// </para>
/// <para>
/// <b>Key Capabilities:</b>
/// <list type="bullet">
///   <item>Deserializes standard OAuth2 token responses (access_token, token_type, expires_in, refresh_token).</item>
///   <item>Provides computed properties for expiration and validity checks to simplify token management.</item>
///   <item>Supports integration with HTTP clients, token renewal workflows, and secure storage patterns.</item>
/// </list>
/// </para>
/// <para>
/// <b>Usage Scenarios:</b>
/// <list type="bullet">
///   <item>Store and validate tokens for API requests, including automatic renewal before expiration.</item>
///   <item>Integrate with DI-based HTTP client factories for seamless authentication header injection.</item>
///   <item>Support for confidential and public client flows, including device code and authorization code grants.</item>
/// </list>
/// </para>
/// <para>
/// <b>Security Considerations:</b>
/// <list type="bullet">
///   <item>Access and refresh tokens are sensitive credentials; store them securely (e.g., encrypted at rest).</item>
///   <item>Never log or expose token values in diagnostics, telemetry, or error messages.</item>
///   <item>Follow principle of least privilege and rotate tokens regularly.</item>
/// </list>
/// </para>
/// <para>
/// <b>Integration Notes:</b>
/// <list type="bullet">
///   <item>Compatible with most OAuth2-compliant identity providers (Azure AD, Auth0, Okta, Google, etc.).</item>
///   <item>Supports extension for custom token fields via partial classes if needed.</item>
///   <item>Designed for use in distributed systems, microservices, and background services.</item>
/// </list>
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Deserialize from JSON response
/// var tokenResponse = JsonSerializer.Deserialize&lt;OAuth2TokenResponse&gt;(json);
/// // Use token for authenticated requests
/// if (!tokenResponse.IsExpired) {
///     httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(tokenResponse.TokenType, tokenResponse.AccessToken);
/// }
/// // Check expiration and renew if needed
/// if (tokenResponse.IsExpired) {
///     // Trigger token refresh logic
/// }
/// </code>
/// </example>
internal sealed class OAuth2TokenResponse
{
	private static readonly TimeSpan _expirySkew = TimeSpan.FromSeconds(30);

	/// <summary>
	/// Gets or sets the access token for authenticating API requests.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the access token.
	/// </value>
	/// <remarks>
	/// <para>
	/// This property is mapped from the JSON "access_token" field.
	/// </para>
	/// <para>
	/// <b>Security:</b> Do not log or expose this value in diagnostics.
	/// </para>
	/// </remarks>
	[JsonPropertyName("access_token")]
	public string AccessToken { get; set; } = string.Empty;

	/// <summary>
	/// Gets or sets the type of token.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the token type, typically "Bearer".
	/// </value>
	/// <remarks>
	/// <para>
	/// This property is mapped from the JSON "token_type" field.
	/// </para>
	/// <para>
	/// Used to construct the proper Authorization header format for API requests.
	/// </para>
	/// </remarks>
	[JsonPropertyName("token_type")]
	public string TokenType { get; set; } = string.Empty;

	/// <summary>
	/// Gets or sets the token lifetime in seconds from the time of issuance.
	/// </summary>
	/// <value>
	/// The number of seconds until token expiration, or <see langword="null"/> when the server sent no <c>expires_in</c>.
	/// </value>
	/// <remarks>
	/// <para>
	/// This property is mapped from the JSON "expires_in" field.
	/// Used by <see cref="StampIssuedAt"/> to calculate the exact expiration timestamp.
	/// </para>
	/// </remarks>
	[JsonPropertyName("expires_in")]
	public int? ExpiresInSeconds { get; set; }

	/// <summary>
	/// Gets or sets the refresh token for obtaining new access tokens.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the refresh token.
	/// </value>
	/// <remarks>
	/// <para>
	/// This property is mapped from the JSON "refresh_token" field.
	/// </para>
	/// <para>
	/// <b>Security:</b> Store securely and do not expose in logs or diagnostics.
	/// </para>
	/// </remarks>
	[JsonPropertyName("refresh_token")]
	public string RefreshToken { get; set; } = string.Empty;

	/// <summary>
	/// Gets the moment the access token expires, fixed when the token was issued.
	/// </summary>
	/// <value>
	/// A <see cref="DateTimeOffset"/> representing when the token expires, or <see langword="null"/> when the token has no known lifetime.
	/// </value>
	/// <remarks>
	/// Set once by <see cref="StampIssuedAt"/> as the issue time plus <see cref="ExpiresInSeconds"/>; reading it never moves it.
	/// </remarks>
	/// <seealso cref="IsExpired"/>
	[JsonIgnore]
	public DateTimeOffset? ExpiresAt { get; private set; }

	/// <summary>
	/// Fixes <see cref="ExpiresAt"/> from the moment the token was requested.
	/// </summary>
	/// <param name="issuedAt">The time just before the token request was sent; the token cannot have been issued earlier.</param>
	/// <remarks>
	/// A token without <see cref="ExpiresInSeconds"/> has no known expiry and stays usable until the server rejects it; a lifetime of zero
	/// or less expires immediately.
	/// </remarks>
	public void StampIssuedAt(DateTimeOffset issuedAt)
	{
		ExpiresAt = ExpiresInSeconds is { } seconds ? issuedAt.AddSeconds(Math.Max(seconds, 0)) : null;
	}

	/// <summary>
	/// Determines whether the access token has expired, or will within the safety margin.
	/// </summary>
	/// <param name="now">The current UTC time.</param>
	/// <returns>
	/// <see langword="true"/> if <paramref name="now"/> is within 30 seconds of <see cref="ExpiresAt"/> or later; otherwise, <see langword="false"/>.
	/// A token with no known expiry is never expired.
	/// </returns>
	/// <remarks>
	/// The margin keeps a token from expiring in flight between the check and the server receiving the request.
	/// </remarks>
	/// <seealso cref="ExpiresAt"/>
	public bool IsExpired(DateTimeOffset now) => ExpiresAt is { } expiresAt && now >= expiresAt - _expirySkew;
}
