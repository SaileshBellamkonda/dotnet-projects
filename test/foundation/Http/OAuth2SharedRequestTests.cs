// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.Http.Enums;
using GoldBull.Http.Options;

namespace GoldBull.Http;

/// <summary>Tests one token request that several callers wait for, or that outlives the caller that started it.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OAuth2SharedRequestTests
{
	private const string KEY = "connection:crm";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	// The server has replaced the refresh token once it has the request, so a response that is thrown away loses the only one that works.
	[Fact]
	public async Task GetAccessToken_CancelledAfterTheRequestWasSent_KeepsTheRotatedRefreshToken()
	{
		using Endpoint endpoint = new();
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		OAuth2ClientOptions options = RefreshTokenOptions();

		Task<OAuth2AccessToken> first = endpoint.GetAsync(options, cancellationToken: caller.Token);
		await endpoint.Arrived.ConfigureAwait(true);
		await caller.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
		endpoint.Release();
		OAuth2AccessToken next = await endpoint.GetAsync(options, rejected: "t1", cancellationToken: Ct);

		Assert.Equal("t2", next.Value);
		Assert.Contains("refresh_token=rotated1", endpoint.Requests[1].Body, StringComparison.Ordinal);
	}

	[Fact]
	public async Task GetAccessToken_WhenTheCallerThatStartedTheRequestGivesUp_GivesTheOthersItsToken()
	{
		using Endpoint endpoint = new();
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		OAuth2ClientOptions options = RefreshTokenOptions();

		Task<OAuth2AccessToken> first = endpoint.GetAsync(options, cancellationToken: caller.Token);
		await endpoint.Arrived.ConfigureAwait(true);
		Task<OAuth2AccessToken> second = endpoint.GetAsync(options, cancellationToken: Ct);
		await caller.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
		endpoint.Release();

		Assert.Equal("t1", (await second.ConfigureAwait(true)).Value);
		Assert.Single(endpoint.Requests);
	}

	// Such a token is given up the moment it is issued, but the callers that waited for it use the one request.
	[Theory]
	[InlineData(30)]
	[InlineData(1)]
	public async Task GetAccessToken_WithATokenThatLivesNoLongerThanTheMargin_GivesItToEveryCallerThatWaited(int expiresIn)
	{
		using Endpoint endpoint = new(expiresIn);
		OAuth2ClientOptions options = RefreshTokenOptions();

		Task<OAuth2AccessToken>[] calls = [.. Enumerable.Range(0, 8).Select(_ => endpoint.GetAsync(options, cancellationToken: Ct))];
		await endpoint.Arrived.ConfigureAwait(true);
		endpoint.Release();
		OAuth2AccessToken[] tokens = await Task.WhenAll(calls);
		OAuth2AccessToken later = await endpoint.GetAsync(options, cancellationToken: Ct);

		Assert.All(tokens, static token => Assert.Equal("t1", token.Value));
		Assert.Equal("t2", later.Value);
		Assert.Equal(2, endpoint.Requests.Count);
	}

	// The request no longer ends with its caller, so it has a limit of its own.
	[Fact]
	public async Task GetAccessToken_FromAnEndpointThatDoesNotAnswer_GivesUpAfterItsOwnTimeLimit()
	{
		TimerRecordingTimeProvider time = new();
		using Endpoint endpoint = new(time: time);
		OAuth2ClientOptions options = RefreshTokenOptions();

		Task<OAuth2AccessToken> call = endpoint.GetAsync(options, cancellationToken: Ct);
		await endpoint.Arrived.ConfigureAwait(true);
		(TimeSpan dueTime, Action elapse) = Assert.Single(time.Timers);
		elapse();

		Assert.Equal(TimeSpan.FromSeconds(100), dueTime);
		_ = await Assert.ThrowsAsync<TimeoutException>(() => call);
	}

	// A redirect that keeps the method sends the form, and with it the secrets, to wherever it points.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task GetAccessToken_FromAnEndpointThatRedirects_DoesNotFollow(bool hostConfiguredTheClient)
	{
		using LoopbackServer elsewhere = new(static _ => LoopbackServer.Response("200 OK"));
		using LoopbackServer endpoint = new(_ => LoopbackServer.Response("307 Temporary Redirect", $"Location: {elsewhere.Address}"));
		ServiceCollection services = new();
		if (hostConfiguredTheClient)
		{
			_ = services.AddHttpClient(OAuth2ClientOptions.DEFAULT_HTTP_CLIENT_NAME).ConfigurePrimaryHttpMessageHandler(static () => new HttpClientHandler());
		}

		await using ServiceProvider provider = services.AddOAuth2AccessTokenProvider().BuildServiceProvider();
		OAuth2ClientOptions options = RefreshTokenOptions();
		options.TokenEndpoint = endpoint.Address;

		HttpRequestException exception = await Assert.ThrowsAsync<HttpRequestException>(
			() => provider.GetRequiredService<IOAuth2AccessTokenProvider>().GetAccessTokenAsync(KEY, options, cancellationToken: Ct).AsTask());

		Assert.Equal(HttpStatusCode.TemporaryRedirect, exception.StatusCode);
		Assert.Empty(elsewhere.Requests);
	}

	private static OAuth2ClientOptions RefreshTokenOptions() => new()
	{
		ClientId = "client",
		ClientSecret = "secret",
		TokenEndpoint = new Uri("https://auth.example/token"),
		GrantType = OAuth2GrantType.RefreshToken,
		RefreshToken = "first",
	};

	// A token endpoint that has taken a request and holds its answer back until it is released. Each answer rotates the refresh token.
	private sealed class Endpoint : IDisposable
	{
		private readonly TaskCompletionSource _arrived = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private readonly ServiceProvider _services;
		private readonly StubHttpMessageHandler _handler;
		private int _issued;

		public Endpoint(int expiresIn = 3600, TimeProvider? time = null)
		{
			_handler = new StubHttpMessageHandler(request =>
			{
				int number = Interlocked.Increment(ref _issued);
				string json = $$"""{"access_token":"t{{number}}","token_type":"Bearer","expires_in":{{expiresIn}},"refresh_token":"rotated{{number}}"}""";
				_ = _arrived.TrySetResult();
				return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new HeldContent(json, _release.Task) });
			});
			ServiceCollection services = new();
			if (time is not null)
			{
				_ = services.AddSingleton(time);
			}

			_ = services.AddOAuth2AccessTokenProvider();
			_ = services.AddHttpClient(OAuth2ClientOptions.DEFAULT_HTTP_CLIENT_NAME).ConfigurePrimaryHttpMessageHandler(() => _handler);
			_services = services.BuildServiceProvider();
		}

		public Task Arrived => _arrived.Task;

		public IReadOnlyList<RecordedRequest> Requests => _handler.Requests;

		public void Release() => _ = _release.TrySetResult();

		public Task<OAuth2AccessToken> GetAsync(OAuth2ClientOptions options, string? rejected = null, CancellationToken cancellationToken = default) =>
			_services.GetRequiredService<IOAuth2AccessTokenProvider>()
				.GetAccessTokenAsync(KEY, options, rejectedAccessToken: rejected, cancellationToken: cancellationToken)
				.AsTask();

		public void Dispose()
		{
			_services.Dispose();
			_handler.Dispose();
		}
	}

	// Keeps the timers that are asked for, so that a test can let one elapse without waiting.
	private sealed class TimerRecordingTimeProvider : TimeProvider
	{
		public List<(TimeSpan DueTime, Action Elapse)> Timers { get; } = [];

		public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
		{
			Timers.Add((dueTime, () => callback(state)));
			return System.CreateTimer(static _ => { }, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
		}
	}

	// A response body that arrives when the test says so, as one does from a server that is slow to send it.
	private sealed class HeldContent(string json, Task release) : HttpContent
	{
		protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => SerializeToStreamAsync(stream, context, CancellationToken.None);

		protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken)
		{
			await release.WaitAsync(cancellationToken).ConfigureAwait(false);
			await stream.WriteAsync(Encoding.UTF8.GetBytes(json), cancellationToken).ConfigureAwait(false);
		}

		protected override bool TryComputeLength(out long length)
		{
			length = 0;
			return false;
		}
	}
}
