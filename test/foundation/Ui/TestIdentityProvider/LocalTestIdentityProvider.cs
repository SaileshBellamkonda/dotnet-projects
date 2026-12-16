// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Ui.TestIdentityProvider;

/// <summary>
/// A minimal, real, in-process stand-in for an OIDC identity provider: authorization, token, refresh, revocation and
/// end-session endpoints on a real, dynamically assigned Kestrel port, so that a client's whole challenge, redirect and
/// code-exchange round trip runs against something real rather than being mocked away.
/// </summary>
/// <remarks>
/// <para>
/// Every authorization request is approved at once and signs in <see cref="Subject"/> — there is no login to fill in,
/// because the point is the client's own handling, not the experience of the identity provider. Where a test needs a
/// browser to stay signed out, <see cref="ShowsLoginPage"/> stops the approvals.
/// </para>
/// <para>
/// A refresh token is issued when the <c>offline_access</c> scope is requested, and it is rotated on every use. Using a
/// rotated one again is treated as theft, as a careful identity provider does: the whole chain of tokens that came from
/// the same sign-in stops working.
/// </para>
/// <para>
/// <strong>Discovery and the key set depend on the type of the signing key.</strong> A client that is told the endpoints
/// and the validating key directly can be given a symmetric key, which is then never published: that would leak the
/// shared secret. A client that reads discovery needs an <see cref="RsaSecurityKey"/>, which switches the tokens to
/// <c>RS256</c> and publishes <c>/.well-known/openid-configuration</c>, the public key parameters and the user
/// information endpoint.
/// </para>
/// </remarks>
public sealed partial class LocalTestIdentityProvider : IAsyncDisposable
{
	private const string DEFAULT_SUBJECT = "test-user";
	private const string OFFLINE_ACCESS_SCOPE = "offline_access";
	private const string LOGIN_PAGE = "<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>Sign in</title></head><body><main><h1>Sign in to the test identity provider</h1></main></body></html>";

	private static readonly TimeSpan _idTokenLifetime = TimeSpan.FromMinutes(5);
	private static readonly string[] _responseTypesSupported = ["code"];
	private static readonly string[] _subjectTypesSupported = ["public"];
	private static readonly string[] _idTokenSigningAlgValuesSupported = [SecurityAlgorithms.RsaSha256];
	private static readonly string[] _scopesSupported = ["openid", "profile", OFFLINE_ACCESS_SCOPE];
	private static readonly string[] _tokenEndpointAuthMethodsSupported = ["none", "client_secret_post", "client_secret_basic"];
	private static readonly string[] _codeChallengeMethodsSupported = ["S256"];
	private static readonly string[] _grantTypesSupported = ["authorization_code", "refresh_token"];

	private readonly ConcurrentDictionary<string, AuthorizationCode> _issuedCodes = new(StringComparer.Ordinal);
	private readonly ConcurrentDictionary<string, TestUser> _users = new(StringComparer.Ordinal);
	private readonly ConcurrentQueue<string> _endSessionHints = new();
	private readonly Lock _grantsLock = new();
	private readonly Dictionary<string, RefreshGrant> _activeRefreshTokens = new(StringComparer.Ordinal);
	private readonly Dictionary<string, Guid> _rotatedRefreshTokens = new(StringComparer.Ordinal);
	private readonly HashSet<Guid> _revokedChains = [];
	private int _refreshCount;
	private int _revocationCount;
	private WebApplication? _app;

	/// <summary>Gets or sets who the next authorization request signs in.</summary>
	/// <value>The <c>sub</c> claim of the tokens; <c>test-user</c> by default.</value>
	public string Subject { get; set; } = DEFAULT_SUBJECT;

	/// <summary>Gets or sets the display name of the next user that signs in.</summary>
	/// <value>The <c>name</c> claim, or <see langword="null"/> (the default) to issue none.</value>
	public string? DisplayName { get; set; }

	/// <summary>Gets or sets the roles of the next user that signs in.</summary>
	/// <value>One <c>role</c> claim per entry; none by default.</value>
	public IReadOnlyList<string> Roles { get; set; } = [];

	/// <summary>Gets or sets what the provider calls its session of the next user that signs in.</summary>
	/// <value>The <c>sid</c> claim of the <c>id_token</c>, or <see langword="null"/> (the default) to issue none.</value>
	/// <remarks>A front-channel sign-out names the session by this claim.</remarks>
	public string? SessionId { get; set; }

	/// <summary>Gets or sets claims that every access token carries besides its subject and scope.</summary>
	/// <value>One claim per entry, name and value as given; none by default.</value>
	/// <remarks>
	/// Read when a token is minted, so the tokens of a refresh carry them too, and a refresh after a change carries the new ones.
	/// They go into access tokens only, never into the <c>id_token</c> or the user info.
	/// </remarks>
	public IReadOnlyList<KeyValuePair<string, string>> AccessTokenClaims { get; set; } = [];

	/// <summary>Gets or sets whether an authorization request is answered with a page of the provider instead of an approval.</summary>
	/// <value><see langword="false"/> by default.</value>
	/// <remarks>
	/// Stands for the login page a real provider shows once its session has ended, so that nobody is signed in again
	/// unasked. The page's heading reads <c>Sign in to the test identity provider</c>.
	/// </remarks>
	public bool ShowsLoginPage { get; set; }

	/// <summary>Gets or sets whether an authorization request without a proof key for code exchange is refused.</summary>
	/// <value><see langword="false"/> by default.</value>
	/// <remarks>
	/// A request that sends a <c>code_challenge</c> is always held to it (method <c>S256</c> only, as discovery says): the code is
	/// exchanged only with the verifier it was made from. This makes a request that sends none an <c>invalid_request</c> too, so
	/// that a test of a client catches a client that stops using the proof key.
	/// </remarks>
	public bool RequireProofKey { get; set; }

	/// <summary>Gets or sets how long an access token is valid.</summary>
	/// <value>A positive duration of whole seconds; five minutes by default.</value>
	/// <exception cref="ArgumentOutOfRangeException">The value set is not positive, or is not a whole number of seconds.</exception>
	/// <remarks>A short lifetime makes a client refresh, as it does shortly before a token expires.</remarks>
	public TimeSpan AccessTokenLifetime
	{
		get;
		set
		{
			ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero);
			ArgumentOutOfRangeException.ThrowIfNotEqual(value.Ticks % TimeSpan.TicksPerSecond, 0L, nameof(value));
			field = value;
		}
	} = TimeSpan.FromMinutes(5);

	/// <summary>Gets how often a refresh token was exchanged successfully.</summary>
	/// <value>A count that only grows.</value>
	public int RefreshCount => Volatile.Read(ref _refreshCount);

	/// <summary>Gets how many revocation requests arrived.</summary>
	/// <value>A count that only grows.</value>
	public int RevocationCount => Volatile.Read(ref _revocationCount);

	/// <summary>Gets the <c>id_token_hint</c> of every end-session request, in order of arrival.</summary>
	/// <value>An empty text stands for a request without a hint.</value>
	public IReadOnlyList<string> EndSessionHints => [.. _endSessionHints];

	/// <summary>
	/// Makes every refresh token issued so far worthless, as when an administrator ends the sessions of a user.
	/// </summary>
	public void RevokeAllRefreshTokens()
	{
		lock (_grantsLock)
		{
			_activeRefreshTokens.Clear();
		}
	}

	/// <summary>Starts the identity provider on a real, dynamically assigned Kestrel port.</summary>
	/// <param name="signingKey">The key both <c>access_token</c> and <c>id_token</c> are signed with.</param>
	/// <param name="issuer">The <c>iss</c> claim every issued token carries.</param>
	/// <param name="accessTokenAudience">The <c>aud</c> claim of an <c>access_token</c> that was not asked for a resource of its own.</param>
	/// <param name="enableCorsForBrowserTests">
	/// Enables a permissive, test-only CORS policy - see this parameter's remarks.
	/// </param>
	/// <returns>The base address the provider is listening on.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="signingKey"/>, <paramref name="issuer"/>, or <paramref name="accessTokenAudience"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <paramref name="enableCorsForBrowserTests"/> defaults to <see langword="false"/> because a client that exchanges
	/// its code on a server talks to this fixture server to server, where no browser enforces CORS. A client that runs in
	/// the browser fetches discovery, the key set, <c>/connect/token</c> and <c>/connect/userinfo</c> cross-origin and
	/// needs the policy. Allowing any origin is acceptable only because this is a test fixture.
	/// </remarks>
	public Uri StartOnRealKestrelServer(SecurityKey signingKey, string issuer, string accessTokenAudience, bool enableCorsForBrowserTests = false)
	{
		ArgumentNullException.ThrowIfNull(signingKey);
		ArgumentNullException.ThrowIfNull(issuer);
		ArgumentNullException.ThrowIfNull(accessTokenAudience);

		WebApplicationBuilder builder = WebApplication.CreateBuilder();
		builder.WebHost.UseUrls("http://127.0.0.1:0");
		builder.Logging.ClearProviders();

		WebApplication app = builder.Build();

		if (enableCorsForBrowserTests)
		{
			app.Use(async (context, next) =>
			{
				context.Response.Headers.AccessControlAllowOrigin = "*";
				context.Response.Headers.AccessControlAllowHeaders = "*";
				context.Response.Headers.AccessControlAllowMethods = "*";
				if (HttpMethods.IsOptions(context.Request.Method))
				{
					context.Response.StatusCode = StatusCodes.Status204NoContent;
					return;
				}

				await next(context).ConfigureAwait(false);
			});
		}

		app.MapGet("/connect/authorize", Authorize);

		app.MapPost("/connect/token", async (HttpContext context) =>
		{
			IFormCollection form = await context.Request.ReadFormAsync(context.RequestAborted).ConfigureAwait(false);

			return string.Equals(form["grant_type"].ToString(), "refresh_token", StringComparison.Ordinal)
				? Refresh(form, signingKey, issuer, accessTokenAudience)
				: ExchangeCode(form, signingKey, issuer, accessTokenAudience);
		});

		app.MapPost("/connect/revocation", async (HttpContext context) =>
		{
			IFormCollection form = await context.Request.ReadFormAsync(context.RequestAborted).ConfigureAwait(false);
			Revoke(form["token"].ToString());
			return Results.Ok();
		});

		app.MapGet("/connect/endsession", EndSession);

		// Only a client that reads discovery needs these - see this type's remarks for why a symmetric key never serves them.
		if (signingKey is RsaSecurityKey rsaSigningKey)
		{
			// A browser-hosted client's runtime rejects the whole sign-in unless discovery publishes a userinfo endpoint,
			// and then fetches it, whatever scopes were requested. The answer carries the subject of the id_token.
			app.MapGet("/connect/userinfo", UserInfo);

			app.MapGet("/.well-known/openid-configuration", (HttpContext context) =>
			{
				string baseAddress = $"{context.Request.Scheme}://{context.Request.Host}";
				return Results.Json(new
				{
					issuer,
					authorization_endpoint = $"{baseAddress}/connect/authorize",
					token_endpoint = $"{baseAddress}/connect/token",
					userinfo_endpoint = $"{baseAddress}/connect/userinfo",
					revocation_endpoint = $"{baseAddress}/connect/revocation",
					end_session_endpoint = $"{baseAddress}/connect/endsession",
					jwks_uri = $"{baseAddress}/.well-known/jwks.json",
					response_types_supported = _responseTypesSupported,
					grant_types_supported = _grantTypesSupported,
					subject_types_supported = _subjectTypesSupported,
					id_token_signing_alg_values_supported = _idTokenSigningAlgValuesSupported,
					scopes_supported = _scopesSupported,
					token_endpoint_auth_methods_supported = _tokenEndpointAuthMethodsSupported,
					code_challenge_methods_supported = _codeChallengeMethodsSupported,
				});
			});

			app.MapGet("/.well-known/jwks.json", () =>
			{
				// Re-derives a public-only key rather than trusting rsaSigningKey not to carry private parameters -
				// RsaSecurityKey can be constructed from either an RSA instance or a bare RSAParameters struct, and
				// only one of its two backing fields is populated depending on which; ExportParameters(false) on a
				// freshly materialized RSA instance is the one path that is correct regardless of which was used.
				// Only an instance made here is disposed; the one of the key belongs to the caller.
				using RSA? created = rsaSigningKey.Rsa is null ? RSA.Create(rsaSigningKey.Parameters) : null;
				RSA rsa = created ?? rsaSigningKey.Rsa!;
				RsaSecurityKey publicOnlyKey = new(rsa.ExportParameters(includePrivateParameters: false))
				{
					KeyId = rsaSigningKey.KeyId,
				};
				JsonWebKey jwk = JsonWebKeyConverter.ConvertFromRSASecurityKey(publicOnlyKey);
				jwk.Use = "sig";
				jwk.Alg = SecurityAlgorithms.RsaSha256;

				return Results.Json(new { keys = new[] { jwk } });
			});
		}

		app.Start();
		_app = app;

		return new Uri(app.Urls.First());
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (_app is not null)
		{
			await _app.DisposeAsync().ConfigureAwait(false);
		}
	}

	private static string MintToken(SecurityKey signingKey, string issuer, string audience, DateTime now, TimeSpan lifetime, IEnumerable<Claim> claims)
	{
		// RS256 for an RSA key (what a client that reads discovery validates through the key set - see this type's
		// remarks), HS256 for a symmetric key.
		string algorithm = signingKey is RsaSecurityKey ? SecurityAlgorithms.RsaSha256 : SecurityAlgorithms.HmacSha256;
		SigningCredentials credentials = new(signingKey, algorithm);

		// The OIDC protocol validator requires an 'iat' claim on the id_token (IDX21314) - the JwtSecurityToken
		// constructor sets nbf/exp from the notBefore/expires parameters but never adds iat itself.
		List<Claim> claimsWithIssuedAt = [.. claims, new Claim(JwtRegisteredClaimNames.Iat, EpochTime.GetIntDate(now).ToString(CultureInfo.InvariantCulture), ClaimValueTypes.Integer64)];

		JwtSecurityToken token = new(issuer, audience, claimsWithIssuedAt, now, now.Add(lifetime), credentials);
		return new JwtSecurityTokenHandler().WriteToken(token);
	}

	/// <summary>Who signed in, and what the tokens say about the user.</summary>
	private sealed record TestUser(string Subject, string? DisplayName, string[] Roles, string? SessionId);

	/// <summary>The client, nonce, requested scope and user a single-use authorization code was issued for.</summary>
	private sealed record AuthorizationCode(string ClientId, string Nonce, string Scope, TestUser User, string CodeChallenge, string RedirectUri);

	/// <summary>What a refresh token stands for, and the chain of tokens it belongs to.</summary>
	private sealed record RefreshGrant(string Subject, string[] Scopes, Guid Chain);
}
