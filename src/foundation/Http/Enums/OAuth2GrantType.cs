// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Http.Enums;

/// <summary>
/// Specifies OAuth2 grant types as defined in RFC 6749.
/// </summary>
/// <remarks>
/// <para>
/// Defines the standard OAuth2 grant types for various authentication scenarios. The grant type determines
/// how the application obtains access tokens from the authorization server.
/// </para>
/// <para>
/// Choose the grant type based on application trust level and security requirements. Prefer <see cref="ClientCredentials"/>
/// for service-to-service scenarios or <see cref="AuthorizationCode"/> for user-facing applications.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// var options = new OAuth2ClientOptions
/// {
///     GrantType = OAuth2GrantType.ClientCredentials,
///     ClientId = "my-client-id",
///     ClientSecret = "my-client-secret",
///     TokenEndpoint = new Uri("https://auth.example.com/oauth/token")
/// };
/// </code>
/// </example>
/// <seealso href="https://tools.ietf.org/html/rfc6749#section-1.3"/>
/// <seealso cref="CredentialTransportMethod"/>
public enum OAuth2GrantType
{
	/// <summary>Client credentials grant for service-to-service authentication without user involvement.</summary>
	ClientCredentials,

	/// <summary>Authorization code grant for web and mobile applications requiring user consent and secure token exchange.</summary>
	AuthorizationCode,

	/// <summary>Resource owner password credentials grant (legacy, not recommended for new applications).</summary>
	Password,

	/// <summary>Refresh token grant for renewing access tokens without re-authentication.</summary>
	RefreshToken
}
