// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;

using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// The test identity provider itself: refresh tokens that rotate, short lifetimes, revocation and ending a session, on
/// which the sign-in tests rely.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client owns its handler and the test disposes the client.")]
public sealed class IdentityProviderTests
{
	private const string REDIRECT_URI = "https://app.test/signin-oidc";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARefreshToken_IsReplacedOnEveryUse()
	{
		await using LocalTestIdentityProvider provider = new();
		using HttpClient client = Start(provider);
		string first = (await SignInAsync(client, "openid offline_access").ConfigureAwait(true)).GetProperty("refresh_token").GetString()!;

		(HttpStatusCode status, JsonElement answer) = await RefreshAsync(client, first).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, status);
		Assert.NotEqual(first, answer.GetProperty("refresh_token").GetString());
		Assert.Equal(1, provider.RefreshCount);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AUsedRefreshToken_EndsEveryTokenOfItsSignIn()
	{
		await using LocalTestIdentityProvider provider = new();
		using HttpClient client = Start(provider);
		string first = (await SignInAsync(client, "openid offline_access").ConfigureAwait(true)).GetProperty("refresh_token").GetString()!;
		string second = (await RefreshAsync(client, first).ConfigureAwait(true)).Answer.GetProperty("refresh_token").GetString()!;

		(HttpStatusCode reused, JsonElement answer) = await RefreshAsync(client, first).ConfigureAwait(true);
		(HttpStatusCode newest, _) = await RefreshAsync(client, second).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, reused);
		Assert.Equal("invalid_grant", answer.GetProperty("error").GetString());
		Assert.Equal(HttpStatusCode.BadRequest, newest);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARefresh_NarrowsTheScopeButNeverWidensIt()
	{
		await using LocalTestIdentityProvider provider = new();
		using HttpClient client = Start(provider);
		string token = (await SignInAsync(client, "openid offline_access orders.read").ConfigureAwait(true)).GetProperty("refresh_token").GetString()!;

		(HttpStatusCode wider, JsonElement refused) = await RefreshAsync(client, token, "orders.write").ConfigureAwait(true);
		(HttpStatusCode narrower, JsonElement answer) = await RefreshAsync(client, token, "orders.read").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, wider);
		Assert.Equal("invalid_scope", refused.GetProperty("error").GetString());
		Assert.Equal(HttpStatusCode.OK, narrower);
		Assert.Equal("orders.read", answer.GetProperty("scope").GetString());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WithoutTheOfflineAccessScope_ThereIsNoRefreshToken()
	{
		await using LocalTestIdentityProvider provider = new();
		using HttpClient client = Start(provider);

		JsonElement answer = await SignInAsync(client, "openid").ConfigureAwait(true);

		Assert.False(answer.TryGetProperty("refresh_token", out _));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AccessTokens_LiveAsLongAsAsked()
	{
		await using LocalTestIdentityProvider provider = new() { AccessTokenLifetime = TimeSpan.FromSeconds(20) };
		using HttpClient client = Start(provider);

		JsonElement answer = await SignInAsync(client, "openid").ConfigureAwait(true);

		JwtSecurityToken token = new JwtSecurityTokenHandler().ReadJwtToken(answer.GetProperty("access_token").GetString()!);
		Assert.Equal(20, answer.GetProperty("expires_in").GetInt32());
		Assert.Equal(TimeSpan.FromSeconds(20), token.ValidTo - token.ValidFrom);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARevokedRefreshToken_IsWorthNothing()
	{
		await using LocalTestIdentityProvider provider = new();
		using HttpClient client = Start(provider);
		string token = (await SignInAsync(client, "openid offline_access").ConfigureAwait(true)).GetProperty("refresh_token").GetString()!;

		using FormUrlEncodedContent revocation = new([new KeyValuePair<string?, string?>("token", token)]);
		using HttpResponseMessage response = await client.PostAsync(new Uri("connect/revocation", UriKind.Relative), revocation, TestContext.Current.CancellationToken).ConfigureAwait(true);
		(HttpStatusCode status, _) = await RefreshAsync(client, token).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(HttpStatusCode.BadRequest, status);
		Assert.Equal(1, provider.RevocationCount);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task EndingASession_RecordsTheHintAndReturnsToTheApplication()
	{
		await using LocalTestIdentityProvider provider = new();
		using HttpClient client = Start(provider);

		using HttpResponseMessage response = await client.GetAsync(
			new Uri($"connect/endsession?id_token_hint=the-hint&post_logout_redirect_uri={Uri.EscapeDataString("https://app.test/signed-out")}&state=abc", UriKind.Relative),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
		Assert.Equal("https://app.test/signed-out?state=abc", response.Headers.Location!.AbsoluteUri);
		Assert.Equal(["the-hint"], provider.EndSessionHints);
	}

	private static HttpClient Start(LocalTestIdentityProvider provider)
	{
		Uri address = provider.StartOnRealKestrelServer(new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32)), "https://local-test-idp", "tests");

		return new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false }) { BaseAddress = address };
	}

	private static async Task<JsonElement> SignInAsync(HttpClient client, string scope)
	{
		using HttpResponseMessage authorization = await client.GetAsync(
			new Uri($"connect/authorize?client_id=ui&redirect_uri={Uri.EscapeDataString(REDIRECT_URI)}&response_type=code&state=s&scope={Uri.EscapeDataString(scope)}", UriKind.Relative),
			TestContext.Current.CancellationToken).ConfigureAwait(true);
		string code = authorization.Headers.Location!.Query.TrimStart('?').Split('&')
			.Single(static pair => pair.StartsWith("code=", StringComparison.Ordinal))["code=".Length..];

		(HttpStatusCode status, JsonElement answer) = await TokenAsync(client, new Dictionary<string, string>(StringComparer.Ordinal)
		{
			["grant_type"] = "authorization_code",
			["code"] = code,
		}).ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.OK, status);

		return answer;
	}

	private static Task<(HttpStatusCode Status, JsonElement Answer)> RefreshAsync(HttpClient client, string refreshToken, string? scope = null)
	{
		Dictionary<string, string> form = new(StringComparer.Ordinal)
		{
			["grant_type"] = "refresh_token",
			["refresh_token"] = refreshToken,
		};

		if (scope is not null)
		{
			form["scope"] = scope;
		}

		return TokenAsync(client, form);
	}

	private static async Task<(HttpStatusCode Status, JsonElement Answer)> TokenAsync(HttpClient client, Dictionary<string, string> form)
	{
		using FormUrlEncodedContent content = new(form);
		using HttpResponseMessage response = await client.PostAsync(new Uri("connect/token", UriKind.Relative), content, TestContext.Current.CancellationToken).ConfigureAwait(true);
		using JsonDocument document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));

		return (response.StatusCode, document.RootElement.Clone());
	}
}
