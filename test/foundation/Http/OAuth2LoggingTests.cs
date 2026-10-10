// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Http;

/// <summary>
/// Tests that the OAuth2 API client and the token request write no secret, credential pair or token into any log record.
/// </summary>
/// <remarks>
/// Every request passes through the handlers <see cref="IHttpClientFactory"/> builds; only the primary handlers are replaced, so nothing leaves
/// the process. The records of every category are captured at <see cref="LogLevel.Trace"/>, with the structured state of each.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OAuth2LoggingTests
{
	private const string CLIENT_ID = "marker-client";
	private const string CLIENT_SECRET = "marker-secret";
	private const string ACCESS_TOKEN = "marker-access-token";
	private const string REFRESH_TOKEN = "marker-refresh-token";

	private static readonly string _basicPair = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{CLIENT_ID}:{CLIENT_SECRET}"));

	private static readonly string[] _markers = [CLIENT_SECRET, _basicPair, ACCESS_TOKEN, REFRESH_TOKEN];

	/// <summary>Verifies that the default loggers do show the markers, so the other tests cannot pass because nothing is captured.</summary>
	[Fact]
	public async Task DefaultLoggers_ShowTheTokenAndTheBasicPairInTheState()
	{
		using CapturingLoggerProvider logs = new();
		using OAuth2Harness harness = CreateHarness(logs, "BasicAuthHeader", tokenClientName: "token", configureServices: services =>
		{
			// The host opts back in to the default records, on both clients
			_ = services.AddHttpClient("api").AddDefaultLogger();
			_ = services.AddHttpClient("token").AddDefaultLogger();
		});
		using HttpClient client = harness.CreateApiClient();

		_ = await client.GetAsync(new Uri("resource", UriKind.Relative), TestContext.Current.CancellationToken);

		Assert.Contains(logs.Entries, entry => entry.Contains(ACCESS_TOKEN, StringComparison.Ordinal));
		Assert.Contains(logs.Entries, entry => entry.Contains(_basicPair, StringComparison.Ordinal));
	}

	/// <summary>Verifies the token request and the API call of both credential transports, for a named and an unnamed token client.</summary>
	/// <param name="transport">The credential transport.</param>
	/// <param name="tokenClientName">The name of the token client; <see langword="null"/> for the dedicated client.</param>
	[Theory]
	[InlineData("RequestBody", null)]
	[InlineData("BasicAuthHeader", null)]
	[InlineData("RequestBody", "token")]
	[InlineData("BasicAuthHeader", "token")]
	public async Task Send_WithTheTokenEndpointAnswering200_WritesNoSecretAndNoToken(string transport, string? tokenClientName)
	{
		using CapturingLoggerProvider logs = new();
		using OAuth2Harness harness = CreateHarness(logs, transport, tokenClientName);
		using HttpClient client = harness.CreateApiClient();

		using HttpResponseMessage response = await client.GetAsync(new Uri("resource", UriKind.Relative), TestContext.Current.CancellationToken);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal($"Bearer {ACCESS_TOKEN}-1", Assert.Single(harness.ProtectedApi.Requests).Authorization);
		AssertNoMarker(logs);
		AssertRecord(logs, tokenClientName ?? OAuth2ClientOptions.DEFAULT_HTTP_CLIENT_NAME, "POST https://auth.example/token returned 200");
		AssertRecord(logs, "api", "GET https://api.example/resource returned 200");
	}

	/// <summary>Verifies that a refused token request writes no secret, and that the failure of the API call is not logged with one.</summary>
	/// <param name="transport">The credential transport.</param>
	/// <param name="tokenClientName">The name of the token client; <see langword="null"/> for the dedicated client.</param>
	[Theory]
	[InlineData("RequestBody", null)]
	[InlineData("BasicAuthHeader", null)]
	[InlineData("RequestBody", "token")]
	[InlineData("BasicAuthHeader", "token")]
	public async Task Send_WithTheTokenEndpointAnswering400_WritesNoSecretAndNoToken(string transport, string? tokenClientName)
	{
		using CapturingLoggerProvider logs = new();
		using OAuth2Harness harness = CreateHarness(logs, transport, tokenClientName, tokenStatus: HttpStatusCode.BadRequest);
		using HttpClient client = harness.CreateApiClient();

		_ = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync(new Uri("resource", UriKind.Relative), TestContext.Current.CancellationToken));

		AssertNoMarker(logs);
		AssertRecord(logs, tokenClientName ?? OAuth2ClientOptions.DEFAULT_HTTP_CLIENT_NAME, "POST https://auth.example/token returned 400");
	}

	/// <summary>Verifies that the rejected token, the retry and the second token appear in no record.</summary>
	/// <param name="tokenClientName">The name of the token client; <see langword="null"/> for the dedicated client.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("token")]
	public async Task Send_WhenTheApiAnswers401ThenRetries_WritesNoTokenOfEitherRequest(string? tokenClientName)
	{
		using CapturingLoggerProvider logs = new();
		using OAuth2Harness harness = CreateHarness(
			logs,
			"BasicAuthHeader",
			tokenClientName,
			api: request => Task.FromResult(new HttpResponseMessage(request.Authorization == $"Bearer {ACCESS_TOKEN}-2" ? HttpStatusCode.OK : HttpStatusCode.Unauthorized)));
		using HttpClient client = harness.CreateApiClient();

		using HttpResponseMessage response = await client.GetAsync(new Uri("resource", UriKind.Relative), TestContext.Current.CancellationToken);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal(2, harness.TokenEndpoint.Requests.Count);
		AssertNoMarker(logs);
		AssertRecord(logs, "api", "GET https://api.example/resource returned 401");
		AssertRecord(logs, "api", "GET https://api.example/resource returned 200");
	}

	/// <summary>Verifies that a second registration does not undo the host's opt-out on the dedicated client.</summary>
	[Fact]
	public async Task AddOAuth2TokenHandler_CalledAgain_KeepsTheHostsOptOutOfTheDedicatedClient()
	{
		using CapturingLoggerProvider logs = new();
		using OAuth2Harness harness = CreateHarness(logs, "BasicAuthHeader", tokenClientName: null, configureServices: services =>
		{
			_ = services.AddHttpClient(OAuth2ClientOptions.DEFAULT_HTTP_CLIENT_NAME).AddDefaultLogger();

			// The same section again, on another client
			_ = services.AddHttpClient("second").AddOAuth2TokenHandler("OAuth2");
		});
		using HttpClient client = harness.CreateApiClient();

		_ = await client.GetAsync(new Uri("resource", UriKind.Relative), TestContext.Current.CancellationToken);

		Assert.Contains(logs.Entries, entry => entry.Contains(_basicPair, StringComparison.Ordinal));
		Assert.DoesNotContain(logs.Entries, entry => entry.Contains(CLIENT_SECRET, StringComparison.Ordinal));
	}

	/// <summary>Verifies that an unnamed token request uses the dedicated client, not the unnamed one.</summary>
	[Fact]
	public async Task Send_WithoutATokenClientName_SendsTheTokenRequestThroughTheDedicatedClient()
	{
		using OAuth2Harness harness = CreateHarness(null, "RequestBody", tokenClientName: null);
		using HttpClient client = harness.CreateApiClient();

		_ = await client.GetAsync(new Uri("resource", UriKind.Relative), TestContext.Current.CancellationToken);

		Assert.Single(harness.TokenEndpoint.Requests);
		Assert.Equal("GoldBull.Http.OAuth2Token", OAuth2ClientOptions.DEFAULT_HTTP_CLIENT_NAME);
	}

	private static OAuth2Harness CreateHarness(
		ILoggerProvider? logs,
		string transport,
		string? tokenClientName,
		HttpStatusCode tokenStatus = HttpStatusCode.OK,
		Func<RecordedRequest, Task<HttpResponseMessage>>? api = null,
		Action<IServiceCollection>? configureServices = null) =>
		new(
			settings: new Dictionary<string, string?>
			{
				["CredentialTransport"] = transport,
				["ClientId"] = CLIENT_ID,
				["ClientSecret"] = CLIENT_SECRET,
				["HttpClientName"] = tokenClientName ?? string.Empty,
			},
			tokenJson: n => tokenStatus == HttpStatusCode.OK
				? $$"""{"access_token":"{{ACCESS_TOKEN}}-{{n}}","token_type":"Bearer","expires_in":3600,"refresh_token":"{{REFRESH_TOKEN}}-{{n}}"}"""
				: $$"""{"error":"invalid_client","error_description":"{{CLIENT_SECRET}} {{_basicPair}}"}""",
			api: api,
			tokenStatus: tokenStatus,
			logs: logs,
			configureServices: configureServices);

	private static void AssertNoMarker(CapturingLoggerProvider logs)
	{
		foreach (string marker in _markers)
		{
			Assert.DoesNotContain(logs.Entries, entry => entry.Contains(marker, StringComparison.Ordinal));
		}
	}

	private static void AssertRecord(CapturingLoggerProvider logs, string clientName, string expectedStart) =>
		Assert.Contains(
			logs.Records,
			record => record.Category == $"System.Net.Http.HttpClient.{clientName}.Request" && record.Message.StartsWith($"HTTP {expectedStart} after", StringComparison.Ordinal));
}
