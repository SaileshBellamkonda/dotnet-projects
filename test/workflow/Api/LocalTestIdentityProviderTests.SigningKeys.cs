// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IdentityModel.Tokens.Jwt;
using System.Net.Http.Headers;

using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Workflow.Api;

public sealed partial class LocalTestIdentityProviderTests
{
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
}
