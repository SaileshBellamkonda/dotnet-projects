// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net;

using GoldBull.Http.Enums;
using GoldBull.Http.Options;

namespace GoldBull.Http;

/// <summary>Tests the access token provider and the token store behind it, through their public registration.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OAuth2AccessTokenProviderTests
{
	private const string KEY = "connection:crm";

	[Fact]
	public async Task GetAccessToken_FromConcurrentCallers_RequestsOneToken()
	{
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		using Host host = new(async (_, number) =>
		{
			await release.Task.ConfigureAwait(false);
			return Token(number);
		});

		Task<OAuth2AccessToken>[] calls = [.. Enumerable.Range(0, 8).Select(_ => host.GetAsync())];
		release.SetResult();
		OAuth2AccessToken[] tokens = await Task.WhenAll(calls);

		Assert.Single(host.Endpoint.Requests);
		Assert.All(tokens, static token => Assert.Equal("t1", token.Value));
	}

	[Fact]
	public async Task GetAccessToken_WithARejectedToken_ReplacesThatTokenOnly()
	{
		using Host host = new();

		_ = await host.GetAsync();
		OAuth2AccessToken replaced = await host.GetAsync(rejected: "t1");
		OAuth2AccessToken lateRejection = await host.GetAsync(rejected: "t1");

		Assert.Equal("t2", replaced.Value);
		Assert.Equal("t2", lateRejection.Value);
		Assert.Equal(2, host.Endpoint.Requests.Count);
	}

	[Fact]
	public async Task GetAccessToken_WithAUsableToken_DoesNotAskTheStoreAgain()
	{
		RecordingStore store = new();
		using Host host = new(store: store);

		_ = await host.GetAsync();
		int calls = store.Calls;
		_ = await host.GetAsync();

		Assert.True(calls > 0);
		Assert.Equal(calls, store.Calls);
	}

	// Two hosts over one store, as two processes over one database: the second finds the token of the first.
	[Fact]
	public async Task GetAccessToken_WithTheTokenOfAnotherUserOfTheStore_RequestsNone()
	{
		RecordingStore store = new();
		using Host first = new(store: store);
		using Host second = new(store: store);

		_ = await first.GetAsync();
		OAuth2AccessToken token = await second.GetAsync();

		Assert.Equal("t1", token.Value);
		Assert.Empty(second.Endpoint.Requests);
	}

	[Fact]
	public async Task GetAccessToken_WithAChangedConfiguredRefreshToken_DropsWhatWasKept()
	{
		using Host host = new(static (_, number) => Task.FromResult(Token(number, refreshToken: "rotated" + number)));
		OAuth2ClientOptions options = Options();
		options.GrantType = OAuth2GrantType.RefreshToken;
		options.RefreshToken = "first";

		_ = await host.GetAsync(options: options);
		options.RefreshToken = "second";
		OAuth2AccessToken token = await host.GetAsync(options: options);
		_ = await host.GetAsync(options: options, rejected: token.Value);

		Assert.Equal("t2", token.Value);
		Assert.Contains("refresh_token=first", host.Endpoint.Requests[0].Body, StringComparison.Ordinal);
		Assert.Contains("refresh_token=second", host.Endpoint.Requests[1].Body, StringComparison.Ordinal);
		Assert.Contains("refresh_token=rotated2", host.Endpoint.Requests[2].Body, StringComparison.Ordinal);
	}

	[Fact]
	public async Task GetAccessToken_AfterACancelledCall_StillGetsAToken()
	{
		using CancellationTokenSource first = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		using Host host = new(async (cancellationSource, number) =>
		{
			if (number == 1)
			{
				await cancellationSource.CancelAsync().ConfigureAwait(false);
				await Task.Delay(Timeout.Infinite, cancellationSource.Token).ConfigureAwait(false);
			}

			return Token(number);
		});
		host.Caller = first;

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.Provider.GetAccessTokenAsync(KEY, Options(), cancellationToken: first.Token).AsTask());
		OAuth2AccessToken token = await host.GetAsync();

		Assert.Equal("t2", token.Value);
	}

	[Fact]
	public async Task GetAccessToken_WithATokenThatNamesNoLifetime_UsesItForAnHourAtMost()
	{
		AdvancingTimeProvider time = new();
		using Host host = new(
			static (_, number) => Task.FromResult($$"""{"access_token":"t{{number}}","token_type":"Bearer"}"""),
			configureServices: services => services.AddSingleton<TimeProvider>(time));

		OAuth2AccessToken issued = await host.GetAsync();
		time.Advance(TimeSpan.FromMinutes(59));
		OAuth2AccessToken before = await host.GetAsync();
		time.Advance(TimeSpan.FromMinutes(1));
		OAuth2AccessToken after = await host.GetAsync();

		Assert.Equal(AdvancingTimeProvider.Start.AddHours(1), issued.ExpiresAt);
		Assert.Equal("t1", before.Value);
		Assert.Equal("t2", after.Value);
	}

	[Fact]
	public async Task GetAccessToken_WithATokenClient_SendsTheTokenRequestThroughIt()
	{
		using Host host = new();
		using StubHttpMessageHandler own = new(static _ => Task.FromResult(Response(Token(9))));
		using HttpMessageInvoker invoker = new(own, disposeHandler: false);

		OAuth2AccessToken token = await host.Provider.GetAccessTokenAsync(KEY, Options(), invoker, cancellationToken: TestContext.Current.CancellationToken);

		Assert.Equal("t9", token.Value);
		Assert.Single(own.Requests);
		Assert.Empty(host.Endpoint.Requests);
	}

	// What stands in the key is what the caller gave and a hash, so no secret can be read out of a store's keys.
	[Fact]
	public async Task GetAccessToken_KeysTheTokensByCallerAndClientSettings_WithoutASecret()
	{
		RecordingStore store = new();
		using Host host = new(store: store);
		OAuth2ClientOptions options = Options();
		options.ClientSecret = "marker-secret";
		options.Password = "marker-password";
		options.RefreshToken = "marker-refresh";

		_ = await host.GetAsync(options: options);
		_ = await host.GetAsync(key: "handler:crm", options: options);
		foreach (Action<OAuth2ClientOptions> change in (Action<OAuth2ClientOptions>[])
		[
			static changed => changed.ClientId = "other",
			static changed => changed.Scope = "other",
			static changed => changed.TokenEndpoint = new Uri("https://other.example/token"),
			static changed => changed.GrantType = OAuth2GrantType.Password,
			static changed => changed.Username = "other",
		])
		{
			change(options);
			_ = await host.GetAsync(options: options);
		}

		string[] keys = [.. store.Keys];
		Assert.Equal(7, keys.Distinct(StringComparer.Ordinal).Count());
		Assert.Single(keys, static key => key.StartsWith("handler:crm#", StringComparison.Ordinal));
		Assert.All(keys, static key => Assert.Matches("^(connection|handler):crm#[0-9A-F]{64}$", key));
		Assert.Equal(7, host.Endpoint.Requests.Count);
	}

	// Another code is another authorization: what was kept for the first one belongs to it, a refresh token included.
	[Fact]
	public async Task GetAccessToken_WithAnotherAuthorizationCodeOrRedirectUri_DoesNotUseTheKeptToken()
	{
		RecordingStore store = new();
		using Host host = new(store: store);
		OAuth2ClientOptions options = Options();
		options.GrantType = OAuth2GrantType.AuthorizationCode;
		options.Code = "marker-code";
		options.RedirectUri = new Uri("https://app.example/callback");

		_ = await host.GetAsync(options: options);
		options.Code = "marker-other";
		OAuth2AccessToken newCode = await host.GetAsync(options: options);
		options.RedirectUri = new Uri("https://app.example/other");
		OAuth2AccessToken newRedirect = await host.GetAsync(options: options);

		Assert.Equal(("t2", "t3"), (newCode.Value, newRedirect.Value));
		Assert.All(store.Keys, static key => Assert.Matches("^connection:crm#[0-9A-F]{64}$", key));
	}

	[Fact]
	public void AddOAuth2AccessTokenProvider_KeepsTheStoreOfTheHost()
	{
		RecordingStore store = new();
		using Host host = new(store: store);

		Assert.Same(store, host.Services.GetRequiredService<IOAuth2TokenStore>());
	}

	private static string Token(int number, string? refreshToken = null) =>
		$$"""{"access_token":"t{{number}}","token_type":"Bearer","expires_in":3600{{(refreshToken is null ? string.Empty : $",\"refresh_token\":\"{refreshToken}\"")}}}""";

	private static HttpResponseMessage Response(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

	private static OAuth2ClientOptions Options() => new() { ClientId = "client", ClientSecret = "secret", TokenEndpoint = new Uri("https://auth.example/token") };

	// A container with the provider, whose dedicated token client answers from a stub.
	private sealed class Host : IDisposable
	{
		private readonly ServiceProvider _services;
		private int _issued;

		public Host(
			Func<CancellationTokenSource, int, Task<string>>? tokenJson = null,
			IOAuth2TokenStore? store = null,
			Action<IServiceCollection>? configureServices = null)
		{
			Endpoint = new StubHttpMessageHandler(async _ =>
			{
				int number = Interlocked.Increment(ref _issued);
				return Response(tokenJson is null ? Token(number) : await tokenJson(Caller!, number).ConfigureAwait(false));
			});

			ServiceCollection services = new();
			if (store is not null)
			{
				_ = services.AddSingleton(store);
			}

			configureServices?.Invoke(services);
			_ = services.AddOAuth2AccessTokenProvider();
			_ = services.AddHttpClient(OAuth2ClientOptions.DEFAULT_HTTP_CLIENT_NAME).ConfigurePrimaryHttpMessageHandler(() => Endpoint);
			_services = services.BuildServiceProvider();
		}

		public CancellationTokenSource? Caller { get; set; }

		public StubHttpMessageHandler Endpoint { get; }

		public IServiceProvider Services => _services;

		public IOAuth2AccessTokenProvider Provider => _services.GetRequiredService<IOAuth2AccessTokenProvider>();

		public Task<OAuth2AccessToken> GetAsync(string key = KEY, OAuth2ClientOptions? options = null, string? rejected = null) =>
			Provider.GetAccessTokenAsync(key, options ?? Options(), rejectedAccessToken: rejected, cancellationToken: TestContext.Current.CancellationToken).AsTask();

		public void Dispose() => _services.Dispose();
	}

	private sealed class RecordingStore : IOAuth2TokenStore
	{
		private readonly ConcurrentDictionary<string, OAuth2TokenState> _states = new(StringComparer.Ordinal);
		private int _calls;

		public int Calls => Volatile.Read(ref _calls);

		public ICollection<string> Keys => _states.Keys;

		public ValueTask<OAuth2TokenState?> GetAsync(string key, CancellationToken cancellationToken = default)
		{
			_ = Interlocked.Increment(ref _calls);
			return ValueTask.FromResult(_states.GetValueOrDefault(key));
		}

		public async ValueTask<OAuth2TokenState> UpdateAsync(
			string key, Func<OAuth2TokenState?, CancellationToken, ValueTask<OAuth2TokenState>> update, CancellationToken cancellationToken = default)
		{
			_ = Interlocked.Increment(ref _calls);
			return _states[key] = await update(_states.GetValueOrDefault(key), cancellationToken).ConfigureAwait(false);
		}
	}

	private sealed class AdvancingTimeProvider : TimeProvider
	{
		public static readonly DateTimeOffset Start = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

		private DateTimeOffset _now = Start;

		public void Advance(TimeSpan by) => _now += by;

		public override DateTimeOffset GetUtcNow() => _now;
	}
}
