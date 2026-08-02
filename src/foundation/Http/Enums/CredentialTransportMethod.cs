// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Http.Enums;

/// <summary>
/// Specifies how client credentials are sent to OAuth2 token endpoints.
/// </summary>
/// <remarks>
/// <para>
/// Defines the transport mechanism for sending client credentials during OAuth2 token requests.
/// Most OAuth2 servers prefer HTTP Basic authentication per RFC 6749 Section 2.3.1 for enhanced security.
/// </para>
/// <para>
/// Use <see cref="RequestBody"/> only when the authorization server explicitly does not support
/// Basic authentication headers.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var options = new OAuth2ClientOptions
/// {
///     CredentialTransport = CredentialTransportMethod.BasicAuthHeader,
///     ClientId = "my-client-id",
///     ClientSecret = "my-client-secret"
/// };
/// </code>
/// </example>
/// <seealso href="https://tools.ietf.org/html/rfc6749#section-2.3.1"/>
/// <seealso cref="OAuth2GrantType"/>
public enum CredentialTransportMethod
{
	/// <summary>Credentials sent via HTTP Basic authentication in the Authorization header (recommended per RFC 6749).</summary>
	BasicAuthHeader,

	/// <summary>Credentials sent as form parameters in the request body (use only when server doesn't support Basic auth).</summary>
	RequestBody
}
