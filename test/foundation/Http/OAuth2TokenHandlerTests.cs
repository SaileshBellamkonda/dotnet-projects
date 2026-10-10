// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Http;

/// <summary>
/// Tests the OAuth2 token handler through the public registration: token reuse and expiry, the 401 retry, concurrent
/// rejections, the token type, the refresh-token state, disposal of the token response and the Basic credentials.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "Test data.")]
public sealed class OAuth2TokenHandlerTests
{
	private static string Json(int number, int? expiresIn, string tokenType = "Bearer", string? refreshToken = null) =>
		$$"""{"access_token":"t{{number}}","token_type":"{{tokenType}}"{{(expiresIn is null ? string.Empty : $",\"expires_in\":{expiresIn}")}}{{(refreshToken is null ? string.Empty : $",\"refresh_token\":\"{refreshToken}\"")}}}""";

	private static Task<HttpResponseMessage> Respond(HttpStatusCode status) => Task.FromResult(new HttpResponseMessage(status));

	[Fact]
	public async Task Send_WithAValidCachedToken_RequestsTheTokenOnce()
	{
		using OAuth2Harness harness = new(tokenJson: n => Json(n, 3600));
		using HttpClient client = harness.CreateApiClient();

		_ = await client.GetAsync(new Uri("resource", UriKind.Relative), TestContext.Current.CancellationToken);
		_ = await client.GetAsync(new Uri("resource", UriKind.Relative), TestContext.Current.CancellationToken);

		Assert.Single(harness.TokenEndpoint.Requests);
		Assert.All(harness.ProtectedApi.Requests, request => Assert.Equal("Bearer t1", request.Authorization));
	}

	[Theory]
	[InlineData(5)]
	[InlineData(0)]
	public async Task Send_WithATokenInsideItsSafetyMarginOrExpired_RequestsANewTokenEachTime(int expiresIn)
	{
		using OAuth2Harness harness = new(tokenJson: n => Json(n, expiresIn));
		using HttpClient client = harness.CreateApiClient();

		_ = await client.GetAsync(new Uri("resource", UriKind.Relative), TestContext.Current.CancellationToken);
		_ = await client.GetAsync(new Uri("resource", UriKind.Relative), TestContext.Current.CancellationToken);

		Assert.Equal(2, harness.TokenEndpoint.Requests.Count);
		Assert.Equal(["Bearer t1", "Bearer t2"], harness.ProtectedApi.Requests.Select(request => request.Authorization));
	}

	[Fact]
	public async Task Send_WithATokenThatNamesNoLifetime_KeepsUsingItUntilTheServerRejectsIt()
	{
		using OAuth2Harness harness = new(tokenJson: n => Json(n, null));
		using HttpClient client = harness.CreateApiClient();

		_ = await client.GetAsync(new Uri("resource", UriKind.Relative), TestContext.Current.CancellationToken);
		_ = await client.GetAsync(new Uri("resource", UriKind.Relative), TestContext.Current.CancellationToken);

		Assert.Single(harness.TokenEndpoint.Requests);
	}

	[Fact]
	public async Task Send_On401_RetriesTheSameRequestWithTheNewToken()
	{
		using OAuth2Harness harness = new(
			tokenJson: n => Json(n, 3600),
			api: request => Respond(request.Authorization == "Bearer t2" ? HttpStatusCode.OK : HttpStatusCode.Unauthorized));
		using HttpClient client = harness.CreateApiClient();
		using StringContent body = new("payload", Encoding.UTF8, "application/json");

		using HttpResponseMessage response = await client.PostAsync(new Uri("resource", UriKind.Relative), body, TestContext.Current.CancellationToken);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(2, harness.TokenEndpoint.Requests.Count);
		Assert.Equal(["Bearer t1", "Bearer t2"], harness.ProtectedApi.Requests.Select(request => request.Authorization));
		Assert.All(harness.ProtectedApi.Requests, request => Assert.Equal("payload", request.Body));
		Assert.All(harness.ProtectedApi.Requests, request => Assert.Equal(new Uri("https://api.example/resource"), request.Uri));
	}

	[Fact]
	public async Task Send_WhenSeveralRequestsHaveTheSameTokenRejected_AcquiresOneReplacement()
	{
		const int concurrent = 4;
		int firstAttempts = 0;
		TaskCompletionSource allSentWithTheFirstToken = new(TaskCreationOptions.RunContinuationsAsynchronously);

		using OAuth2Harness harness = new(
			tokenJson: n => Json(n, 3600),
			api: async request =>
			{
				if (request.Authorization != "Bearer t1")
				{
					return new HttpResponseMessage(HttpStatusCode.OK);
				}

				if (Interlocked.Increment(ref firstAttempts) == concurrent)
				{
					allSentWithTheFirstToken.SetResult();
				}

				// Every request must have been sent with the first token before any of them is rejected
				await allSentWithTheFirstToken.Task.WaitAsync(TimeSpan.FromSeconds(30)).ConfigureAwait(false);
				return new HttpResponseMessage(HttpStatusCode.Unauthorized);
			});
		using HttpClient client = harness.CreateApiClient();

		HttpResponseMessage[] responses = await Task.WhenAll(Enumerable.Range(0, concurrent)
			.Select(_ => client.GetAsync(new Uri("resource", UriKind.Relative), TestContext.Current.CancellationToken)));

		Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
		Assert.Equal(2, harness.TokenEndpoint.Requests.Count);

		foreach (HttpResponseMessage response in responses)
		{
			response.Dispose();
		}
	}

	[Theory]
	[InlineData("")]
	[InlineData("   ")]
	public async Task Send_WithABlankTokenType_SendsABearerToken(string tokenType)
	{
		using OAuth2Harness harness = new(tokenJson: n => Json(n, 3600, tokenType));
		using HttpClient client = harness.CreateApiClient();

		_ = await client.GetAsync(new Uri("resource", UriKind.Relative), TestContext.Current.CancellationToken);

		Assert.Equal("Bearer t1", Assert.Single(harness.ProtectedApi.Requests).Authorization);
	}

	[Fact]
	public async Task Send_WhenTheServerRotatesTheRefreshToken_KeepsItPerHandlerAndLeavesTheOptionsAlone()
	{
		using OAuth2Harness harness = new(
			settings: new Dictionary<string, string?> { ["GrantType"] = "RefreshToken", ["RefreshToken"] = "r0", ["ClientSecret"] = null },
			tokenJson: n => Json(n, 5, refreshToken: $"r{n}"));
		using HttpClient client = harness.CreateApiClient();

		_ = await client.GetAsync(new Uri("resource", UriKind.Relative), TestContext.Current.CancellationToken);
		_ = await client.GetAsync(new Uri("resource", UriKind.Relative), TestContext.Current.CancellationToken);

		Assert.Contains("refresh_token=r0", harness.TokenEndpoint.Requests[0].Body, StringComparison.Ordinal);
		Assert.Contains("refresh_token=r1", harness.TokenEndpoint.Requests[1].Body, StringComparison.Ordinal);
		Assert.Equal("r0", harness.Options.RefreshToken);
	}

	[Fact]
	public async Task Send_DisposesTheTokenResponse()
	{
		TrackingContent? tracked = null;
		using OAuth2Harness harness = new(
			tokenJson: n => Json(n, 3600),
			tokenContent: text => tracked = new TrackingContent(text));
		using HttpClient client = harness.CreateApiClient();

		_ = await client.GetAsync(new Uri("resource", UriKind.Relative), TestContext.Current.CancellationToken);

		Assert.NotNull(tracked);
		Assert.True(tracked.IsDisposed);
	}

	[Fact]
	public async Task Send_WithBasicCredentials_FormEncodesClientIdAndSecretBeforeEncodingThem()
	{
		using OAuth2Harness harness = new(
			settings: new Dictionary<string, string?>
			{
				["CredentialTransport"] = "BasicAuthHeader",
				["ClientId"] = "my client",
				["ClientSecret"] = "p@ss:w/rd+1",
			},
			tokenJson: n => Json(n, 3600));
		using HttpClient client = harness.CreateApiClient();

		_ = await client.GetAsync(new Uri("resource", UriKind.Relative), TestContext.Current.CancellationToken);

		string expected = Convert.ToBase64String(Encoding.UTF8.GetBytes("my+client:p%40ss%3Aw%2Frd%2B1"));
		Assert.Equal("Basic " + expected, Assert.Single(harness.TokenEndpoint.Requests).Authorization);
	}

	/// <summary>Content that records whether it was disposed.</summary>
	/// <param name="text">The JSON text.</param>
	private sealed class TrackingContent(string text) : StringContent(text, Encoding.UTF8, "application/json")
	{
		public bool IsDisposed { get; private set; }

		protected override void Dispose(bool disposing)
		{
			IsDisposed = true;
			base.Dispose(disposing);
		}
	}
}
