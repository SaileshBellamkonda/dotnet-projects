// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;

using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Workflow.Api;

/// <summary>
/// Proves <see cref="LocalTestIdentityProvider"/> itself behaves like a real (if minimal) OIDC identity provider,
/// independent of any consuming client — the full authorize → redirect-with-code → token-exchange round trip
/// against real HTTP, before anything in <c>Apps.Workflow.Server</c> ever tries to drive it.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class LocalTestIdentityProviderTests
{
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned client owns the handler; the caller disposes it.")]
	private static HttpClient StartClient(LocalTestIdentityProvider identityProvider)
	{
		Uri address = identityProvider.StartOnRealKestrelServer(JwtTestTokenFactory.CreateSigningKey(), "https://local-test-idp", "workflow-api-tests");
		HttpClientHandler handler = new() { AllowAutoRedirect = false, CheckCertificateRevocationList = true };

		return new HttpClient(handler) { BaseAddress = address };
	}

	// Asks for a code and returns it, or with expectCode false returns where the provider sent the client.
	private static async Task<string> AuthorizeAsync(HttpClient client, string extraParameters, bool expectCode = true)
	{
		using HttpResponseMessage response = await client
			.GetAsync(
				new Uri($"/connect/authorize?client_id=c&redirect_uri={Uri.EscapeDataString(REDIRECT_URI)}&response_type=code&scope=openid&state=s&nonce=n{extraParameters}", UriKind.Relative),
				TestContext.Current.CancellationToken)
			.ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
		Uri location = response.Headers.Location!;

		return expectCode
			? location.Query.TrimStart('?').Split('&').Select(static pair => pair.Split('=', 2)).First(static pair => pair[0] == "code")[1]
			: location.ToString();
	}

	private static async Task<HttpStatusCode> ExchangeAsync(HttpClient client, string code, string? verifier, string redirectUri)
	{
		Dictionary<string, string> form = new(StringComparer.Ordinal)
		{
			["grant_type"] = "authorization_code",
			["code"] = code,
			["client_id"] = "c",
			["redirect_uri"] = redirectUri,
		};

		if (verifier is not null)
		{
			form["code_verifier"] = verifier;
		}

		using FormUrlEncodedContent content = new(form);
		using HttpResponseMessage response = await client.PostAsync(new Uri("/connect/token", UriKind.Relative), content, TestContext.Current.CancellationToken).ConfigureAwait(true);

		return response.StatusCode;
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AuthorizeThenToken_IssuesASignedAccessTokenAndIdTokenForTheRequestingClient()
	{
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();
		const string Issuer = "https://local-test-idp";
		const string AccessTokenAudience = "workflow-api-tests";
		const string ClientId = "blazor-server-test-client";
		const string RedirectUri = "http://localhost/signin-oidc";
		const string Nonce = "test-nonce";

		LocalTestIdentityProvider identityProvider = new();
		await using (identityProvider.ConfigureAwait(true))
		{
			Uri idpBaseAddress = identityProvider.StartOnRealKestrelServer(signingKey, Issuer, AccessTokenAudience);
			using HttpClientHandler handler = new() { AllowAutoRedirect = false, CheckCertificateRevocationList = true };
			using HttpClient client = new(handler) { BaseAddress = idpBaseAddress };

			using HttpResponseMessage authorizeResponse = await client
				.GetAsync(
					new Uri($"/connect/authorize?client_id={ClientId}&redirect_uri={Uri.EscapeDataString(RedirectUri)}&response_type=code&scope=openid&state=abc&nonce={Nonce}", UriKind.Relative),
					TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			Assert.Equal(HttpStatusCode.Redirect, authorizeResponse.StatusCode);
			Uri redirectLocation = authorizeResponse.Headers.Location!;
			Assert.StartsWith(RedirectUri, redirectLocation.ToString(), StringComparison.Ordinal);

			string query = redirectLocation.Query.TrimStart('?');
			Dictionary<string, string> queryParameters = query
				.Split('&')
				.Select(pair => pair.Split('=', 2))
				.ToDictionary(pair => pair[0], pair => Uri.UnescapeDataString(pair[1]), StringComparer.Ordinal);

			Assert.Equal("abc", queryParameters["state"]);
			string code = queryParameters["code"];

			using FormUrlEncodedContent tokenRequestBody = new(new Dictionary<string, string>(StringComparer.Ordinal)
			{
				["grant_type"] = "authorization_code",
				["code"] = code,
				["redirect_uri"] = RedirectUri,
				["client_id"] = ClientId,
				["client_secret"] = "unused-in-tests",
			});

			using HttpResponseMessage tokenResponse = await client
				.PostAsync(new Uri("/connect/token", UriKind.Relative), tokenRequestBody, TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			Assert.Equal(HttpStatusCode.OK, tokenResponse.StatusCode);

			using JsonDocument body = JsonDocument.Parse(
				await tokenResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));

			Assert.Equal("Bearer", body.RootElement.GetProperty("token_type").GetString());

			JwtSecurityTokenHandler tokenHandler = new();
			JwtSecurityToken idToken = tokenHandler.ReadJwtToken(body.RootElement.GetProperty("id_token").GetString());
			Assert.Equal(Issuer, idToken.Issuer);
			Assert.Equal(ClientId, idToken.Audiences.Single());
			Assert.Equal(Nonce, idToken.Claims.Single(claim => claim.Type == JwtRegisteredClaimNames.Nonce).Value);

			JwtSecurityToken accessToken = tokenHandler.ReadJwtToken(body.RootElement.GetProperty("access_token").GetString());
			Assert.Equal(Issuer, accessToken.Issuer);
			Assert.Equal(AccessTokenAudience, accessToken.Audiences.Single());
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AccessTokenClaims_AreInTheAccessTokenOfTheCodeExchange_AndOfEveryRefresh()
	{
		LocalTestIdentityProvider identityProvider = new()
		{
			AccessTokenClaims = [new("workflow_hub", "other"), new("extra", "x")],
		};
		await using (identityProvider.ConfigureAwait(true))
		{
			using HttpClient client = StartClient(identityProvider);

			(JwtSecurityToken first, string refreshToken) = await SignInAsync(client).ConfigureAwait(true);
			Assert.Equal("other", first.Claims.Single(static claim => claim.Type == "workflow_hub").Value);
			Assert.Equal("x", first.Claims.Single(static claim => claim.Type == "extra").Value);

			// The refresh is the path that must not lose them: a token without the hub claim would be allowed every hub.
			(JwtSecurityToken refreshed, string next) = await RefreshAsync(client, refreshToken).ConfigureAwait(true);
			Assert.Equal("other", refreshed.Claims.Single(static claim => claim.Type == "workflow_hub").Value);
			Assert.Equal("x", refreshed.Claims.Single(static claim => claim.Type == "extra").Value);
			Assert.NotEqual(first.RawData, refreshed.RawData);

			(JwtSecurityToken again, _) = await RefreshAsync(client, next).ConfigureAwait(true);
			Assert.Equal("other", again.Claims.Single(static claim => claim.Type == "workflow_hub").Value);
			Assert.Equal(2, identityProvider.RefreshCount);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WithoutAccessTokenClaims_NoTokenCarriesAHubClaim_RefreshIncluded()
	{
		LocalTestIdentityProvider identityProvider = new();
		await using (identityProvider.ConfigureAwait(true))
		{
			Assert.Empty(identityProvider.AccessTokenClaims);
			using HttpClient client = StartClient(identityProvider);

			(JwtSecurityToken first, string refreshToken) = await SignInAsync(client).ConfigureAwait(true);
			(JwtSecurityToken refreshed, _) = await RefreshAsync(client, refreshToken).ConfigureAwait(true);

			Assert.DoesNotContain(first.Claims, static claim => claim.Type == "workflow_hub");
			Assert.DoesNotContain(refreshed.Claims, static claim => claim.Type == "workflow_hub");
			Assert.Equal(["iat", "jti", "scope", "sub"], first.Claims.Select(static claim => claim.Type).Where(static type => type is not ("exp" or "nbf" or "iss" or "aud")).Order(StringComparer.Ordinal));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AccessTokenClaims_AreReadWhenATokenIsMinted_SoARefreshAfterAChangeCarriesTheNewOnes()
	{
		LocalTestIdentityProvider identityProvider = new() { AccessTokenClaims = [new("workflow_hub", "one")] };
		await using (identityProvider.ConfigureAwait(true))
		{
			using HttpClient client = StartClient(identityProvider);
			(_, string refreshToken) = await SignInAsync(client).ConfigureAwait(true);

			identityProvider.AccessTokenClaims = [new("workflow_hub", "two")];
			(JwtSecurityToken refreshed, _) = await RefreshAsync(client, refreshToken).ConfigureAwait(true);

			Assert.Equal("two", refreshed.Claims.Single(static claim => claim.Type == "workflow_hub").Value);
		}
	}

	// Signs in with offline access and returns the access token and the refresh token.
	private static async Task<(JwtSecurityToken AccessToken, string RefreshToken)> SignInAsync(HttpClient client)
	{
		using HttpResponseMessage authorize = await client
			.GetAsync(
				new Uri($"/connect/authorize?client_id=c&redirect_uri={Uri.EscapeDataString(REDIRECT_URI)}&response_type=code&scope=openid%20offline_access&state=s&nonce=n", UriKind.Relative),
				TestContext.Current.CancellationToken)
			.ConfigureAwait(true);
		string code = authorize.Headers.Location!.Query.TrimStart('?').Split('&').Select(static pair => pair.Split('=', 2)).First(static pair => pair[0] == "code")[1];

		using FormUrlEncodedContent form = new(new Dictionary<string, string>(StringComparer.Ordinal)
		{
			["grant_type"] = "authorization_code",
			["code"] = code,
			["client_id"] = "c",
			["redirect_uri"] = REDIRECT_URI,
		});

		return await ReadTokensAsync(client, form).ConfigureAwait(true);
	}

	private static async Task<(JwtSecurityToken AccessToken, string RefreshToken)> RefreshAsync(HttpClient client, string refreshToken)
	{
		using FormUrlEncodedContent form = new(new Dictionary<string, string>(StringComparer.Ordinal)
		{
			["grant_type"] = "refresh_token",
			["refresh_token"] = refreshToken,
			["client_id"] = "c",
		});

		return await ReadTokensAsync(client, form).ConfigureAwait(true);
	}

	private static async Task<(JwtSecurityToken AccessToken, string RefreshToken)> ReadTokensAsync(HttpClient client, FormUrlEncodedContent form)
	{
		using HttpResponseMessage response = await client.PostAsync(new Uri("/connect/token", UriKind.Relative), form, TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));

		return (new JwtSecurityTokenHandler().ReadJwtToken(body.RootElement.GetProperty("access_token").GetString()), body.RootElement.GetProperty("refresh_token").GetString()!);
	}

	// The example of RFC 7636 appendix B.
	private const string CODE_VERIFIER = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
	private const string CODE_CHALLENGE = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";
	private const string REDIRECT_URI = "http://localhost/signin-oidc";

	[Theory]
	[InlineData("another-verifier-that-was-never-hashed-into-the-challenge")]
	[InlineData("")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Token_WhenTheCodeVerifierDoesNotMatchTheChallenge_IsRefused(string verifier)
	{
		// Without the check, a client that sends the wrong verifier, or none, signs in all the same and no test of a client can see it.
		LocalTestIdentityProvider identityProvider = new();
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposer = identityProvider.ConfigureAwait(true);
		using HttpClient client = StartClient(identityProvider);
		string code = await AuthorizeAsync(client, $"&code_challenge={CODE_CHALLENGE}&code_challenge_method=S256").ConfigureAwait(true);

		HttpStatusCode status = await ExchangeAsync(client, code, verifier: verifier, redirectUri: REDIRECT_URI).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Token_WhenTheCodeVerifierMatchesTheChallenge_IssuesTokens()
	{
		LocalTestIdentityProvider identityProvider = new();
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposer = identityProvider.ConfigureAwait(true);
		using HttpClient client = StartClient(identityProvider);
		string code = await AuthorizeAsync(client, $"&code_challenge={CODE_CHALLENGE}&code_challenge_method=S256").ConfigureAwait(true);

		HttpStatusCode status = await ExchangeAsync(client, code, verifier: CODE_VERIFIER, redirectUri: REDIRECT_URI).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, status);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Token_WhenTheRedirectUriIsNotTheOneOfTheAuthorizationRequest_IsRefused()
	{
		LocalTestIdentityProvider identityProvider = new();
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposer = identityProvider.ConfigureAwait(true);
		using HttpClient client = StartClient(identityProvider);
		string code = await AuthorizeAsync(client, string.Empty).ConfigureAwait(true);

		HttpStatusCode status = await ExchangeAsync(client, code, verifier: null, redirectUri: "http://localhost/another-callback").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, status);
	}

	[Theory]
	[InlineData("&code_challenge=" + CODE_CHALLENGE + "&code_challenge_method=plain")]
	[InlineData("&code_challenge=" + CODE_CHALLENGE)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Authorize_WithAChallengeMethodOtherThanS256_IsRefused(string challengeParameters)
	{
		// Discovery advertises S256 only, so a client that asks for another method is told so instead of being signed in.
		LocalTestIdentityProvider identityProvider = new();
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposer = identityProvider.ConfigureAwait(true);
		using HttpClient client = StartClient(identityProvider);

		Uri location = new(await AuthorizeAsync(client, challengeParameters, expectCode: false).ConfigureAwait(true));

		Assert.Contains("error=invalid_request", location.Query, StringComparison.Ordinal);
		Assert.DoesNotContain("code=", location.Query, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Authorize_WithoutAChallenge_WhenTheProviderRequiresAProofKey_IsRefused()
	{
		LocalTestIdentityProvider identityProvider = new() { RequireProofKey = true };
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposer = identityProvider.ConfigureAwait(true);
		using HttpClient client = StartClient(identityProvider);

		Uri location = new(await AuthorizeAsync(client, string.Empty, expectCode: false).ConfigureAwait(true));

		Assert.Contains("error=invalid_request", location.Query, StringComparison.Ordinal);
		Assert.DoesNotContain("code=", location.Query, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Authorize_WithAChallenge_WhenTheProviderRequiresAProofKey_IssuesACode()
	{
		LocalTestIdentityProvider identityProvider = new() { RequireProofKey = true };
		await using System.Runtime.CompilerServices.ConfiguredAsyncDisposable disposer = identityProvider.ConfigureAwait(true);
		using HttpClient client = StartClient(identityProvider);

		string code = await AuthorizeAsync(client, $"&code_challenge={CODE_CHALLENGE}&code_challenge_method=S256").ConfigureAwait(true);

		Assert.NotEmpty(code);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Token_WithAnAlreadyConsumedCode_IsRejected()
	{
		// A code is single-use - proves the fixture actually removes it on first exchange, rather than merely
		// validating its shape, so a test relying on "the code was consumed" (not just "a code exists") is safe.
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();

		LocalTestIdentityProvider identityProvider = new();
		await using (identityProvider.ConfigureAwait(true))
		{
			Uri idpBaseAddress = identityProvider.StartOnRealKestrelServer(signingKey, "https://local-test-idp", "workflow-api-tests");
			using HttpClientHandler handler = new() { AllowAutoRedirect = false, CheckCertificateRevocationList = true };
			using HttpClient client = new(handler) { BaseAddress = idpBaseAddress };

			using HttpResponseMessage authorizeResponse = await client
				.GetAsync(
					new Uri("/connect/authorize?client_id=c&redirect_uri=http%3A%2F%2Flocalhost%2Fsignin-oidc&response_type=code&scope=openid&state=s&nonce=n", UriKind.Relative),
					TestContext.Current.CancellationToken)
				.ConfigureAwait(true);
			string query = authorizeResponse.Headers.Location!.Query.TrimStart('?');
			string code = query.Split('&').Select(pair => pair.Split('=', 2)).First(pair => pair[0] == "code")[1];

			using FormUrlEncodedContent tokenRequestBody = new(new Dictionary<string, string>(StringComparer.Ordinal) { ["grant_type"] = "authorization_code", ["code"] = code });
			using HttpResponseMessage firstExchange = await client.PostAsync(new Uri("/connect/token", UriKind.Relative), tokenRequestBody, TestContext.Current.CancellationToken).ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.OK, firstExchange.StatusCode);

			using FormUrlEncodedContent secondRequestBody = new(new Dictionary<string, string>(StringComparer.Ordinal) { ["grant_type"] = "authorization_code", ["code"] = code });
			using HttpResponseMessage secondExchange = await client.PostAsync(new Uri("/connect/token", UriKind.Relative), secondRequestBody, TestContext.Current.CancellationToken).ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.BadRequest, secondExchange.StatusCode);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AuthorizeThenToken_WithAnRsaSigningKey_PublishesDiscoveryAndJwks_AndTheIdTokenValidatesAgainstOnlyThePublishedPublicKey()
	{
		// A browser-hosted client has no server-side bypass (see LocalTestIdentityProvider's own remarks): it
		// fetches discovery and validates the id_token's signature against a real JWKS document itself. This
		// proves both are genuinely served, carries a real PKCE authorize/token exchange (code_challenge/
		// code_challenge_method/code_verifier - the fixture checks the verifier against the challenge), and - the actual
		// point of publishing a JWKS at all - that the published
		// key material is sufficient to validate a token signed with the same RsaSecurityKey's private half,
		// without that private half ever being handed back out.
		using RSA rsa = RSA.Create(2048);
		RsaSecurityKey signingKey = new(rsa) { KeyId = "test-key" };
		const string Issuer = "https://local-test-idp";
		const string AccessTokenAudience = "workflow-api-tests";
		const string ClientId = "wasm-test-client";

		LocalTestIdentityProvider identityProvider = new();
		await using (identityProvider.ConfigureAwait(true))
		{
			Uri idpBaseAddress = identityProvider.StartOnRealKestrelServer(signingKey, Issuer, AccessTokenAudience);
			using HttpClient client = new() { BaseAddress = idpBaseAddress };

			using HttpResponseMessage discoveryResponse = await client
				.GetAsync(new Uri("/.well-known/openid-configuration", UriKind.Relative), TestContext.Current.CancellationToken)
				.ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.OK, discoveryResponse.StatusCode);

			using JsonDocument discovery = JsonDocument.Parse(
				await discoveryResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
			Assert.Equal(Issuer, discovery.RootElement.GetProperty("issuer").GetString());
			string jwksUri = discovery.RootElement.GetProperty("jwks_uri").GetString()!;

			using HttpResponseMessage jwksResponse = await client
				.GetAsync(new Uri(jwksUri), TestContext.Current.CancellationToken)
				.ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.OK, jwksResponse.StatusCode);
			string jwksJson = await jwksResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

			// The published JWK must carry no private-key components - only a resource server should ever be able
			// to verify a signature with this key, never mint one.
			Assert.DoesNotContain("\"d\":", jwksJson, StringComparison.Ordinal);

			JsonWebKeySet jwks = new(jwksJson);

			using HttpClientHandler noRedirectHandler = new() { AllowAutoRedirect = false, CheckCertificateRevocationList = true };
			using HttpClient noRedirectClient = new(noRedirectHandler) { BaseAddress = idpBaseAddress };
			using HttpResponseMessage authorizeResponse = await noRedirectClient
				.GetAsync(
					new Uri(
						$"/connect/authorize?client_id={ClientId}&redirect_uri={Uri.EscapeDataString("http://localhost/authentication/login-callback")}"
							+ "&response_type=code&scope=openid&state=abc&nonce=n1&code_challenge=E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM&code_challenge_method=S256",
						UriKind.Relative),
					TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			string query = authorizeResponse.Headers.Location!.Query.TrimStart('?');
			string code = query.Split('&').Select(pair => pair.Split('=', 2)).First(pair => pair[0] == "code")[1];

			using FormUrlEncodedContent tokenRequestBody = new(new Dictionary<string, string>(StringComparer.Ordinal)
			{
				["grant_type"] = "authorization_code",
				["code"] = code,
				["code_verifier"] = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk",
			});
			using HttpResponseMessage tokenResponse = await client
				.PostAsync(new Uri("/connect/token", UriKind.Relative), tokenRequestBody, TestContext.Current.CancellationToken)
				.ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.OK, tokenResponse.StatusCode);

			using JsonDocument body = JsonDocument.Parse(
				await tokenResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
			string idToken = body.RootElement.GetProperty("id_token").GetString()!;

			// Without this, ValidateTokenAsync silently renames "sub" to the legacy WS-Federation claim URI
			// (ClaimTypes.NameIdentifier) via its default inbound claim mapping - this test wants to prove the
			// claim as actually issued survives validation, not a renamed stand-in for it.
			JwtSecurityTokenHandler tokenHandler = new() { MapInboundClaims = false };
			TokenValidationResult validationResult = await tokenHandler.ValidateTokenAsync(idToken, new TokenValidationParameters
			{
				ValidIssuer = Issuer,
				ValidAudience = ClientId,
				IssuerSigningKeys = jwks.Keys,
			}).ConfigureAwait(true);

			Assert.True(validationResult.IsValid, validationResult.Exception?.ToString());
			Assert.Equal("test-user", validationResult.ClaimsIdentity?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value);
			JwtSecurityToken validatedToken = Assert.IsType<JwtSecurityToken>(validationResult.SecurityToken);
			Assert.Equal(SecurityAlgorithms.RsaSha256, validatedToken.Header.Alg);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WithAnHmacSigningKey_NeverServesDiscoveryOrJwks()
	{
		// An HMAC key is a shared secret - publishing it anywhere would defeat symmetric signing entirely. Every
		// existing, server-hosted-flow caller passes exactly this kind of key (see JwtTestTokenFactory.CreateSigningKey),
		// so this is the default shape this fixture runs as, not a corner case.
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();

		LocalTestIdentityProvider identityProvider = new();
		await using (identityProvider.ConfigureAwait(true))
		{
			Uri idpBaseAddress = identityProvider.StartOnRealKestrelServer(signingKey, "https://local-test-idp", "workflow-api-tests");
			using HttpClient client = new() { BaseAddress = idpBaseAddress };

			using HttpResponseMessage discoveryResponse = await client
				.GetAsync(new Uri("/.well-known/openid-configuration", UriKind.Relative), TestContext.Current.CancellationToken)
				.ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.NotFound, discoveryResponse.StatusCode);

			using HttpResponseMessage jwksResponse = await client
				.GetAsync(new Uri("/.well-known/jwks.json", UriKind.Relative), TestContext.Current.CancellationToken)
				.ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.NotFound, jwksResponse.StatusCode);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Authorize_WithPromptNone_ReturnsLoginRequiredAndIssuesNoCode()
	{
		// A browser-hosted client's automatic silent-renew check asks "is there already a session, without
		// showing UI" via prompt=none. This fixture has no session concept, so the only spec-correct answer is
		// login_required - the same answer a real IdP gives a fresh browser with no session to resume. Answering
		// with a code instead (as if silently approved) let a browser client's silent-check iframe race the real
		// interactive sign-in and corrupt it - found by driving Apps.Workflow.Wasm's real sign-in through this
		// fixture.
		SecurityKey signingKey = JwtTestTokenFactory.CreateSigningKey();

		LocalTestIdentityProvider identityProvider = new();
		await using (identityProvider.ConfigureAwait(true))
		{
			Uri idpBaseAddress = identityProvider.StartOnRealKestrelServer(signingKey, "https://local-test-idp", "workflow-api-tests");
			using HttpClientHandler handler = new() { AllowAutoRedirect = false, CheckCertificateRevocationList = true };
			using HttpClient client = new(handler) { BaseAddress = idpBaseAddress };

			using HttpResponseMessage authorizeResponse = await client
				.GetAsync(
					new Uri("/connect/authorize?client_id=c&redirect_uri=http%3A%2F%2Flocalhost%2Fsignin-oidc&response_type=code&scope=openid&state=s&nonce=n&prompt=none", UriKind.Relative),
					TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			Assert.Equal(HttpStatusCode.Redirect, authorizeResponse.StatusCode);
			Uri redirectLocation = authorizeResponse.Headers.Location!;
			string query = redirectLocation.Query.TrimStart('?');
			Dictionary<string, string> queryParameters = query
				.Split('&')
				.Select(pair => pair.Split('=', 2))
				.ToDictionary(pair => pair[0], pair => Uri.UnescapeDataString(pair[1]), StringComparer.Ordinal);

			Assert.Equal("login_required", queryParameters["error"]);
			Assert.Equal("s", queryParameters["state"]);
			Assert.False(queryParameters.ContainsKey("code"));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AuthorizeThenToken_WithAnRsaSigningKey_IssuesAnIdTokenWithACorrectAtHashAndAWorkingUserinfoEndpoint()
	{
		// A browser-hosted client's oidc-client-ts runtime rejects the whole callback unless the id_token carries
		// an at_hash claim matching the access_token returned alongside it, and unless discovery publishes a
		// userinfo_endpoint that resolves to the same subject - neither is required by OIDC core for the pure
		// authorization-code flow this fixture serves, but both are required by that specific client runtime.
		// Found by driving Apps.Workflow.Wasm's real sign-in through this fixture.
		using RSA rsa = RSA.Create(2048);
		RsaSecurityKey signingKey = new(rsa) { KeyId = "test-key" };
		const string Issuer = "https://local-test-idp";

		LocalTestIdentityProvider identityProvider = new();
		await using (identityProvider.ConfigureAwait(true))
		{
			Uri idpBaseAddress = identityProvider.StartOnRealKestrelServer(signingKey, Issuer, "workflow-api-tests");
			using HttpClientHandler handler = new() { AllowAutoRedirect = false, CheckCertificateRevocationList = true };
			using HttpClient client = new(handler) { BaseAddress = idpBaseAddress };

			using HttpResponseMessage authorizeResponse = await client
				.GetAsync(
					new Uri("/connect/authorize?client_id=c&redirect_uri=http%3A%2F%2Flocalhost%2Fsignin-oidc&response_type=code&scope=openid&state=s", UriKind.Relative),
					TestContext.Current.CancellationToken)
				.ConfigureAwait(true);
			string query = authorizeResponse.Headers.Location!.Query.TrimStart('?');
			string code = query.Split('&').Select(pair => pair.Split('=', 2)).First(pair => pair[0] == "code")[1];

			using FormUrlEncodedContent tokenRequestBody = new(new Dictionary<string, string>(StringComparer.Ordinal) { ["grant_type"] = "authorization_code", ["code"] = code });
			using HttpResponseMessage tokenResponse = await client
				.PostAsync(new Uri("/connect/token", UriKind.Relative), tokenRequestBody, TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			using JsonDocument body = JsonDocument.Parse(
				await tokenResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
			string accessToken = body.RootElement.GetProperty("access_token").GetString()!;
			string idToken = body.RootElement.GetProperty("id_token").GetString()!;

			JwtSecurityTokenHandler tokenHandler = new();
			JwtSecurityToken decodedIdToken = tokenHandler.ReadJwtToken(idToken);
			string expectedAtHash = Base64UrlEncoder.Encode(SHA256.HashData(Encoding.ASCII.GetBytes(accessToken))[..16]);
			Assert.Equal(expectedAtHash, decodedIdToken.Claims.Single(claim => claim.Type == "at_hash").Value);
			Assert.DoesNotContain(decodedIdToken.Claims, claim => claim.Type == JwtRegisteredClaimNames.Nonce);

			using HttpResponseMessage discoveryResponse = await client
				.GetAsync(new Uri("/.well-known/openid-configuration", UriKind.Relative), TestContext.Current.CancellationToken)
				.ConfigureAwait(true);
			using JsonDocument discovery = JsonDocument.Parse(
				await discoveryResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
			string userinfoUri = discovery.RootElement.GetProperty("userinfo_endpoint").GetString()!;

			using HttpResponseMessage userinfoResponse = await client
				.GetAsync(new Uri(userinfoUri), TestContext.Current.CancellationToken)
				.ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.OK, userinfoResponse.StatusCode);
			using JsonDocument userinfo = JsonDocument.Parse(
				await userinfoResponse.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
			Assert.Equal(
				decodedIdToken.Claims.Single(claim => claim.Type == JwtRegisteredClaimNames.Sub).Value,
				userinfo.RootElement.GetProperty("sub").GetString());
		}
	}

	[Theory]
	[InlineData(0L)]
	[InlineData(-TimeSpan.TicksPerSecond)]
	[InlineData(TimeSpan.TicksPerMillisecond * 500)]
	[InlineData(TimeSpan.TicksPerSecond * 3 / 2)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AccessTokenLifetime_ThatIsNotAPositiveNumberOfWholeSeconds_IsRefused(long ticks)
	{
		LocalTestIdentityProvider identityProvider = new();
		await using (identityProvider.ConfigureAwait(true))
		{
			Assert.Throws<ArgumentOutOfRangeException>(() => identityProvider.AccessTokenLifetime = TimeSpan.FromTicks(ticks));
			Assert.Equal(TimeSpan.FromMinutes(5), identityProvider.AccessTokenLifetime);
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("&redirect_uri=")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Authorize_WithoutARedirectUri_IsAnInvalidRequest(string redirectParameter)
	{
		LocalTestIdentityProvider identityProvider = new();
		await using (identityProvider.ConfigureAwait(true))
		{
			using HttpClient client = StartClient(identityProvider);

			using HttpResponseMessage response = await client
				.GetAsync(new Uri($"/connect/authorize?client_id=c&response_type=code&scope=openid&state=s{redirectParameter}", UriKind.Relative), TestContext.Current.CancellationToken)
				.ConfigureAwait(true);

			await AssertOAuthErrorAsync(response, HttpStatusCode.BadRequest, "invalid_request").ConfigureAwait(true);
		}
	}

	[Theory]
	[InlineData("not-a-token")]
	[InlineData("not.a.token")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task UserInfo_WithABearerTokenThatIsNotAJwt_IsAnInvalidToken(string token)
	{
		using RSA rsa = RSA.Create(2048);
		LocalTestIdentityProvider identityProvider = new();
		await using (identityProvider.ConfigureAwait(true))
		{
			// Only an RSA key maps the user information endpoint.
			Uri address = identityProvider.StartOnRealKestrelServer(new RsaSecurityKey(rsa), "https://local-test-idp", "workflow-api-tests");
			using HttpClient client = new() { BaseAddress = address };
			using HttpRequestMessage request = new(HttpMethod.Get, new Uri("/connect/userinfo", UriKind.Relative));
			request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

			using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

			await AssertOAuthErrorAsync(response, HttpStatusCode.Unauthorized, "invalid_token").ConfigureAwait(true);
		}
	}

	// The key set handler makes an RSA instance of its own only for a key that carries none, and must never dispose the caller's.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Jwks_AskedTwice_PublishesThePublicKeyAndLeavesTheSigningKeyUsable(bool parametersOnly)
	{
		using RSA rsa = RSA.Create(2048);
		RsaSecurityKey signingKey = parametersOnly ? new(rsa.ExportParameters(includePrivateParameters: true)) : new(rsa);
		signingKey.KeyId = "test-key";
		LocalTestIdentityProvider identityProvider = new();
		await using (identityProvider.ConfigureAwait(true))
		{
			Uri address = identityProvider.StartOnRealKestrelServer(signingKey, "https://local-test-idp", "workflow-api-tests");
			using HttpClient client = new() { BaseAddress = address };
			string modulus = Base64UrlEncoder.Encode(rsa.ExportParameters(includePrivateParameters: false).Modulus);

			for (int request = 0; request < 2; request++)
			{
				using JsonDocument keys = JsonDocument.Parse(await client.GetStringAsync(new Uri("/.well-known/jwks.json", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true));

				Assert.Equal(modulus, keys.RootElement.GetProperty("keys")[0].GetProperty("n").GetString());
			}

			Assert.NotEmpty(rsa.SignData([1], HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
		}
	}

	private static async Task AssertOAuthErrorAsync(HttpResponseMessage response, HttpStatusCode status, string error)
	{
		Assert.Equal(status, response.StatusCode);
		using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Equal(error, body.RootElement.GetProperty("error").GetString());
	}
}
