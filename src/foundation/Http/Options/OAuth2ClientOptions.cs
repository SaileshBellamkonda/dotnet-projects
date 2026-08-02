// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Http.Enums;

namespace GoldBull.Http.Options;

/// <summary>
/// Provides configuration for OAuth2 client authentication, supporting all major grant types and credential transport methods as defined in RFC 6749.
/// </summary>
/// <remarks>
/// <para>
/// Supports ClientCredentials, AuthorizationCode, Password, and RefreshToken grant types. Configure using the options pattern and validate with <see cref="Validators.OAuth2ClientOptionsValidator"/>.
/// </para>
/// <para>
/// Always store client secrets, passwords, and tokens securely using environment variables or secret management systems.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// // Client Credentials Grant
/// var options = new OAuth2ClientOptions
/// {
///     GrantType = OAuth2GrantType.ClientCredentials,
///     ClientId = "my-client-id",
///     ClientSecret = "my-client-secret",
///     TokenEndpoint = new Uri("https://auth.example.com/oauth/token"),
///     Scope = "api.read api.write"
/// };
/// </code>
/// </example>
/// <seealso cref="OAuth2GrantType"/>
/// <seealso cref="CredentialTransportMethod"/>
/// <seealso cref="Validators.OAuth2ClientOptionsValidator"/>
/// <seealso href="https://tools.ietf.org/html/rfc6749"/>
public sealed class OAuth2ClientOptions
{
	/// <summary>
	/// The name of the HTTP client that sends token requests when <see cref="HttpClientName"/> is not set.
	/// </summary>
	/// <remarks>
	/// <see cref="CoreHttpServiceCollectionExtensions.AddOAuth2TokenHandler"/> registers a client under this name, with
	/// <see cref="CoreHttpServiceCollectionExtensions.UseCredentialSafeLogging"/> applied. A host that needs a proxy or certificates
	/// for token requests configures this name, or names its own client in <see cref="HttpClientName"/>.
	/// </remarks>
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
	public const string DEFAULT_HTTP_CLIENT_NAME = "GoldBull.Http.OAuth2Token";

	/// <summary>
	/// Gets or sets the named <see cref="HttpClient"/> to use for OAuth2 token requests.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the named HTTP client, or <see langword="null"/> to use the client named
	/// <see cref="DEFAULT_HTTP_CLIENT_NAME"/>.
	/// </value>
	/// <remarks>
	/// <para>
	/// Use a named client when you need specific HTTP client configuration (e.g., custom handlers, timeouts).
	/// </para>
	/// <para>
	/// The token request carries the client secret in its body or, with <see cref="CredentialTransportMethod.BasicAuthHeader"/>, in its
	/// <c>Authorization</c> header, and the factory's default loggers write header values into their records. The client named
	/// <see cref="DEFAULT_HTTP_CLIENT_NAME"/> has <see cref="CoreHttpServiceCollectionExtensions.UseCredentialSafeLogging"/> applied; a client
	/// you name here is known only at run time, so call <c>UseCredentialSafeLogging()</c> on it yourself.
	/// </para>
	/// </remarks>
	public string? HttpClientName { get; set; }

	/// <summary>
	/// Gets or sets the OAuth2 client identifier.
	/// </summary>
	/// <value>A <see cref="string"/> representing the client identifier registered with the OAuth2 server.</value>
	/// <remarks>
	/// The client ID is a public identifier issued by the authorization server during client registration.
	/// </remarks>
	public string ClientId { get; set; } = default!;

	/// <summary>
	/// Gets or sets the OAuth2 client secret for authenticating confidential clients.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the client secret, or <see langword="null"/> for public clients.
	/// </value>
	/// <remarks>
	/// <para>Required for confidential clients. Store securely and never expose in client-side code or logs.</para>
	/// <para>
	/// A value that starts with <c>B64:</c> is Base64-decoded before it is sent. Base64 is obfuscation, not encryption: it gives no
	/// protection to the stored value.
	/// </para>
	/// </remarks>
	public string? ClientSecret { get; set; }

	/// <summary>
	/// Gets the decoded client secret if it is Base64-encoded, otherwise returns the original value.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the decoded client secret, or <see langword="null"/> if the original client secret is <see langword="null"/>.
	/// </value>
	/// <remarks>
	/// Decodes a <c>B64:</c> value and returns any other value, or one that is not valid Base64, unchanged.
	/// </remarks>
	internal string? ClientSecretDecoded => Deobfuscate(ClientSecret);

	/// <summary>
	/// Gets or sets the OAuth2 grant type.
	/// </summary>
	/// <value>An <see cref="OAuth2GrantType"/> enumeration value. Defaults to <see cref="OAuth2GrantType.ClientCredentials"/>.</value>
	/// <remarks>
	/// The grant type determines the authentication flow used to obtain access tokens.
	/// </remarks>
	public OAuth2GrantType GrantType { get; set; } = OAuth2GrantType.ClientCredentials;

	/// <summary>
	/// Gets or sets the token endpoint URL.
	/// </summary>
	/// <value>A <see cref="Uri"/> representing the OAuth2 token endpoint.</value>
	/// <remarks>
	/// This is the authorization server endpoint where token requests are sent.
	/// </remarks>
	public Uri TokenEndpoint { get; set; } = default!;

	/// <summary>
	/// Gets or sets the credential transport method.
	/// </summary>
	/// <value>
	/// A <see cref="CredentialTransportMethod"/> enumeration value. 
	/// Defaults to <see cref="CredentialTransportMethod.RequestBody"/>.
	/// </value>
	/// <remarks>
	/// Determines how client credentials are sent to the token endpoint. Most servers prefer Basic auth header.
	/// </remarks>
	public CredentialTransportMethod CredentialTransport { get; set; } = CredentialTransportMethod.RequestBody;

	/// <summary>
	/// Gets or sets the redirect URI for authorization code flow.
	/// </summary>
	/// <value>
	/// A <see cref="Uri"/> representing the redirect URI, or <see langword="null"/> if not applicable.
	/// </value>
	/// <remarks>
	/// Required for <see cref="OAuth2GrantType.AuthorizationCode"/> grant type. Must match the URI registered with the authorization server.
	/// </remarks>
	public Uri? RedirectUri { get; set; }

	/// <summary>
	/// Gets or sets the authorization code for authorization code flow.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the authorization code, or <see langword="null"/> if not applicable.
	/// </value>
	/// <remarks>
	/// Required for <see cref="OAuth2GrantType.AuthorizationCode"/> grant type. Obtained from the authorization endpoint.
	/// </remarks>
	public string? Code { get; set; }

	/// <summary>
	/// Gets or sets the username for password grant flow.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the username, or <see langword="null"/> if not applicable.
	/// </value>
	/// <remarks>
	/// Required for <see cref="OAuth2GrantType.Password"/> grant type. Use only when other flows are not feasible.
	/// </remarks>
	public string? Username { get; set; }

	/// <summary>
	/// Gets or sets the password for password grant flow.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the password, or <see langword="null"/> if not applicable.
	/// </value>
	/// <remarks>
	/// <para>Required for <see cref="OAuth2GrantType.Password"/> grant type. Store securely and never log.</para>
	/// <para>
	/// A value that starts with <c>B64:</c> is Base64-decoded before it is sent. Base64 is obfuscation, not encryption: it gives no
	/// protection to the stored value.
	/// </para>
	/// </remarks>
	public string? Password { get; set; }

	/// <summary>
	/// Gets the decoded password if it is Base64-encoded, otherwise returns the original value.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the decoded password, or <see langword="null"/> if the original password is <see langword="null"/>.
	/// </value>
	/// <remarks>
	/// Decodes a <c>B64:</c> value and returns any other value, or one that is not valid Base64, unchanged.
	/// </remarks>
	internal string? PasswordDecoded => Deobfuscate(Password);

	/// <summary>
	/// Gets or sets the refresh token for refresh token grant flow.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the refresh token, or <see langword="null"/> if not available.
	/// </value>
	/// <remarks>
	/// <para>
	/// Required for <see cref="OAuth2GrantType.RefreshToken"/> grant type. Used to obtain new access tokens without re-authentication.
	/// </para>
	/// <para>
	/// A refresh token that the server rotates is kept by the token handler that received it, and is neither written to these
	/// options nor stored. A new handler starts from the configured value. The handler is transient, so
	/// <c>IHttpClientFactory</c> creates a new one each time it renews the handlers of the client.
	/// </para>
	/// </remarks>
	public string? RefreshToken { get; set; }

	/// <summary>
	/// Gets or sets the scope(s) for the token request.
	/// </summary>
	/// <value>
	/// A <see cref="string"/> representing the requested scope(s), or <see langword="null"/> if not specified.
	/// </value>
	/// <remarks>
	/// Space-separated list of scopes to request. The authorization server may grant all, some, or none of the requested scopes.
	/// </remarks>
	public string? Scope { get; set; }

	/// <summary>
	/// Decodes a value that carries the <c>B64:</c> prefix. Base64 only obfuscates the stored value; it protects nothing.
	/// </summary>
	/// <param name="value">The configured value.</param>
	/// <returns>The decoded value; <paramref name="value"/> itself when it has no prefix or what follows is not valid Base64.</returns>
	private static string? Deobfuscate(string? value)
	{
		if (value is null || !value.StartsWith("B64:", StringComparison.OrdinalIgnoreCase))
		{
			return value;
		}

		try
		{
			return Encoding.UTF8.GetString(Convert.FromBase64String(value[4..]));
		}
		catch (FormatException)
		{
			return value;
		}
	}
}
