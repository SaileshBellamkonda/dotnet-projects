// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.Http;

/// <summary>
/// Tests what the OAuth2 token handler keeps when <see cref="IHttpClientFactory"/> replaces an expired handler chain, which it does every two minutes by
/// default: the cached access token and a rotated refresh token have to survive it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OAuth2HandlerRebuildTests
{
	private static readonly Uri _resource = new("resource", UriKind.Relative);

	[Fact]
	public async Task Send_AfterTheHandlerChainIsRebuilt_UsesTheCachedToken()
	{
		using Rebuilding rebuilding = new();
		using HttpClient first = rebuilding.Harness.CreateApiClient();
		_ = await first.GetAsync(_resource, TestContext.Current.CancellationToken);

		using HttpClient second = await rebuilding.CreateClientOnANewChainAsync(TestContext.Current.CancellationToken);
		_ = await second.GetAsync(_resource, TestContext.Current.CancellationToken);

		Assert.Single(rebuilding.Harness.TokenEndpoint.Requests);
		Assert.Equal(["Bearer t1", "Bearer t1"], rebuilding.Harness.ProtectedApi.Requests.Select(static request => request.Authorization));
	}

	// The server spends a refresh token when it answers with a new one, so sending the configured one again would be refused.
	[Fact]
	public async Task Send_AfterTheHandlerChainIsRebuilt_SendsTheRotatedRefreshToken()
	{
		using Rebuilding rebuilding = new(
			new Dictionary<string, string?> { ["GrantType"] = "RefreshToken", ["RefreshToken"] = "configured" },
			static number => $$"""{"access_token":"t{{number}}","token_type":"Bearer","expires_in":0,"refresh_token":"rotated{{number}}"}""");
		using HttpClient first = rebuilding.Harness.CreateApiClient();
		_ = await first.GetAsync(_resource, TestContext.Current.CancellationToken);

		using HttpClient second = await rebuilding.CreateClientOnANewChainAsync(TestContext.Current.CancellationToken);
		_ = await second.GetAsync(_resource, TestContext.Current.CancellationToken);

		IReadOnlyList<RecordedRequest> requests = rebuilding.Harness.TokenEndpoint.Requests;
		Assert.Equal(2, requests.Count);
		Assert.Contains("refresh_token=configured", requests[0].Body, StringComparison.Ordinal);
		Assert.Contains("refresh_token=rotated1", requests[1].Body, StringComparison.Ordinal);
	}

	// The harness with the shortest handler lifetime the factory allows, counting the chains it builds for the API client.
	private sealed class Rebuilding : IDisposable
	{
		private int _chains;

		public Rebuilding(IDictionary<string, string?>? settings = null, Func<int, string>? tokenJson = null) =>
			Harness = new OAuth2Harness(
				settings,
				tokenJson,
				configureServices: services => services.AddHttpClient("api")
					.SetHandlerLifetime(TimeSpan.FromSeconds(1))
					.ConfigurePrimaryHttpMessageHandler(() =>
					{
						_ = Interlocked.Increment(ref _chains);
						return Harness!.ProtectedApi;
					}));

		public OAuth2Harness Harness { get; }

		// Asks for clients until the factory has built another chain, without sending, so the next request is the new chain's first.
		public async Task<HttpClient> CreateClientOnANewChainAsync(CancellationToken cancellationToken)
		{
			int before = Volatile.Read(ref _chains);
			long started = Stopwatch.GetTimestamp();

			while (true)
			{
				HttpClient client = Harness.CreateApiClient();
				if (Volatile.Read(ref _chains) > before)
				{
					return client;
				}

				client.Dispose();
				Assert.True(Stopwatch.GetElapsedTime(started) < TimeSpan.FromSeconds(30), "The factory built no new handler chain.");
				await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken).ConfigureAwait(true);
			}
		}

		public void Dispose() => Harness.Dispose();
	}
}
