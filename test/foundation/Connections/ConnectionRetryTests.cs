// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Connections;

/// <summary>Tests the time limits, retries and rate limit of the client of a connection. The waits run on a clock that skips them.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectionRetryTests : IDisposable
{
	private readonly CancellationTokenSource _limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly SkippingTimeProvider _clock = new();
	private readonly Signer _signer = new();

	public ConnectionRetryTests() => _limit.CancelAfter(TimeSpan.FromSeconds(20));

	public void Dispose() => _limit.Dispose();

	// A safe method, or a write that carries an idempotency key, is sent again; any other write is sent once.
	[Theory]
	[InlineData("GET", null, false, 2)]
	[InlineData("HEAD", null, false, 2)]
	[InlineData("OPTIONS", null, false, 2)]
	[InlineData("POST", null, false, 1)]
	[InlineData("PUT", null, false, 1)]
	[InlineData("DELETE", null, false, 1)]
	[InlineData("PATCH", null, false, 1)]
	[InlineData("POST", null, true, 2)]
	[InlineData("POST", ConnectionRetryMode.RateLimitOnly, false, 1)]
	[InlineData("GET", ConnectionRetryMode.Never, false, 1)]
	[InlineData("POST", ConnectionRetryMode.Never, true, 1)]
	public async Task Send_AnsweredWithAServerError_RepeatsOnlyWhatIsSafe(string method, ConnectionRetryMode? mode, bool key, int sends)
	{
		using TokenServer server = new(static (_, number) => TokenServer.Response(number == 1 ? "500 Internal Server Error" : "200 OK"));
		using ConnectionHost host = Host(server);
		using HttpRequestMessage request = Request(method, mode, key);
		HttpClient client = await ClientAsync(host);

		using HttpResponseMessage response = await client.SendAsync(request, _limit.Token);

		Assert.Equal(sends, server.Requests.Count);
		Assert.Equal(sends == 1 ? HttpStatusCode.InternalServerError : HttpStatusCode.OK, response.StatusCode);
	}

	[Theory]
	[InlineData("POST", null)]
	[InlineData("POST", "the body")]
	[InlineData("PUT", null)]
	[InlineData("DELETE", null)]
	public async Task Send_AWriteWhenTheConnectionBreaks_IsSentOnce(string method, string? body)
	{
		using TokenServer server = new(static (_, _) => string.Empty);
		using ConnectionHost host = Host(server);
		using HttpRequestMessage request = Request(method);
		request.Content = body is null ? null : new StringContent(body);
		HttpClient client = await ClientAsync(host);

		_ = await Assert.ThrowsAsync<HttpRequestException>(() => client.SendAsync(request, _limit.Token));

		_ = Assert.Single(server.Requests);
	}

	// The transport adds sends of its own to a request without a body, so only the waits say how often it was repeated here.
	[Fact]
	public async Task Send_ASafeRequestWhenTheConnectionBreaks_IsRepeated()
	{
		using TokenServer server = new(static (_, _) => string.Empty);
		using ConnectionHost host = Host(server);
		using HttpRequestMessage request = Request("GET");
		HttpClient client = await ClientAsync(host);

		_ = await Assert.ThrowsAsync<HttpRequestException>(() => client.SendAsync(request, _limit.Token));

		Assert.Equal(3, _clock.Waits.Count);
	}

	[Theory]
	[InlineData(408)]
	[InlineData(429)]
	[InlineData(502)]
	[InlineData(503)]
	[InlineData(504)]
	public async Task Send_AnsweredWithAStatusThatPasses_GivesUpAfterTheMostRetries(int status)
	{
		using TokenServer server = new((_, _) => TokenServer.Response(status + " Later"));
		using ConnectionHost host = Host(server, ("Retry:MaxRetries", "2"));
		using HttpRequestMessage request = Request("GET");
		HttpClient client = await ClientAsync(host);

		using HttpResponseMessage response = await client.SendAsync(request, _limit.Token);

		Assert.Equal(status, (int)response.StatusCode);
		Assert.Equal(3, server.Requests.Count);
		Assert.Equal(2, _clock.Waits.Count);
	}

	[Theory]
	[InlineData("404 Not Found")]
	[InlineData("403 Forbidden")]
	[InlineData("501 Not Implemented")]
	public async Task Send_AnsweredWithAStatusThatStays_IsSentOnce(string status)
	{
		using TokenServer server = new((_, _) => TokenServer.Response(status));
		using ConnectionHost host = Host(server);
		using HttpRequestMessage request = Request("GET");
		HttpClient client = await ClientAsync(host);

		using HttpResponseMessage response = await client.SendAsync(request, _limit.Token);

		_ = Assert.Single(server.Requests);
	}

	// A refusal for the rate did nothing, so RateLimitOnly lets a write be repeated; the default does not.
	[Theory]
	[InlineData(ConnectionRetryMode.RateLimitOnly, 2)]
	[InlineData(ConnectionRetryMode.Default, 1)]
	public async Task Send_AWriteRefusedForTheRate_IsRepeatedOnlyWhenAsked(ConnectionRetryMode mode, int sends)
	{
		using TokenServer server = new(static (_, number) => number == 1
			? TokenServer.Response("429 Too Many Requests", "", "Retry-After: 7")
			: TokenServer.Response("200 OK"));
		using ConnectionHost host = Host(server);
		using HttpRequestMessage request = Request("POST", mode);
		HttpClient client = await ClientAsync(host);

		using HttpResponseMessage response = await client.SendAsync(request, _limit.Token);

		Assert.Equal(sends, server.Requests.Count);
		Assert.Equal(sends == 1 ? [] : [TimeSpan.FromSeconds(7)], _clock.Waits);
	}

	// The parser of the type knows a refusal that the status alone does not show, and how long to wait for it.
	[Theory]
	[InlineData("GET", ConnectionRetryMode.Default)]
	[InlineData("POST", ConnectionRetryMode.RateLimitOnly)]
	public async Task Send_ARefusalThatTheParserRecognises_IsRepeatedAfterItsDelay(string method, ConnectionRetryMode mode)
	{
		using TokenServer server = new(static (_, number) => number == 1
			? TokenServer.Response("403 Forbidden", "", "X-Wait-Seconds: 4")
			: TokenServer.Response("200 OK"));
		using ConnectionHost host = Host(server, static services => services.AddSingleton<IRateLimitHintParser, WaitHeaderParser>());
		using HttpRequestMessage request = Request(method, mode);
		HttpClient client = await ClientAsync(host);

		using HttpResponseMessage response = await client.SendAsync(request, _limit.Token);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal([TimeSpan.FromSeconds(4)], _clock.Waits);
	}

	[Fact]
	public async Task Send_WithARetryAfterBeyondTheTimeLimit_GivesTheAnswerAtOnce()
	{
		using TokenServer server = new(static (_, _) => TokenServer.Response("429 Too Many Requests", "", "Retry-After: 3600"));
		using ConnectionHost host = Host(server);
		using HttpRequestMessage request = Request("GET");
		HttpClient client = await ClientAsync(host);

		using HttpResponseMessage response = await client.SendAsync(request, _limit.Token);

		Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
		_ = Assert.Single(server.Requests);
		Assert.Empty(_clock.Waits);
	}

	// The authenticator signs every attempt anew, over the request as the caller made it, so nothing it added before is left on it.
	[Fact]
	public async Task Send_ARepeatedSignedRequest_IsSignedAgainAndVerifies()
	{
		using TokenServer server = new(static (request, number) => TokenServer.Response(
			!Signed(request, number) ? "400 Bad Request" : number == 1 ? "503 Service Unavailable" : "200 OK"));
		using ConnectionHost host = SignedHost(server);
		using HttpRequestMessage request = Request("PUT", key: true);
		request.Content = new StringContent("the body");
		HttpClient client = await ClientAsync(host);

		using HttpResponseMessage response = await client.SendAsync(request, _limit.Token);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.All(server.Requests, static sent => Assert.EndsWith("the body", sent, StringComparison.Ordinal));
		Assert.False(request.Headers.Contains("X-Signature"));
	}

	// A write that was refused for its credentials did nothing, so it is sent once more when the authenticator has new ones, and never a third time.
	[Theory]
	[InlineData(true, null, false, 2)]
	[InlineData(true, null, true, 2)]
	[InlineData(false, null, false, 1)]
	[InlineData(true, ConnectionRetryMode.Never, false, 1)]
	public async Task Send_AWriteAnsweredWith401_IsSentOnceMoreWhenTheAuthenticatorSaysSo(bool answers, ConnectionRetryMode? mode, bool stays, int sends)
	{
		_signer.Answers = answers;
		using TokenServer server = new((request, number) => TokenServer.Response(
			!Signed(request, number) ? "400 Bad Request" : stays || number == 1 ? "401 Unauthorized" : "200 OK"));
		using ConnectionHost host = SignedHost(server, ("Retry:MaxRetries", "0"));
		using HttpRequestMessage request = Request("POST", mode);
		HttpClient client = await ClientAsync(host);

		using HttpResponseMessage response = await client.SendAsync(request, _limit.Token);

		Assert.Equal(sends, server.Requests.Count);
		Assert.Equal(sends == 2 && !stays ? HttpStatusCode.OK : HttpStatusCode.Unauthorized, response.StatusCode);
	}

	[Theory]
	[InlineData("Timeout")]
	[InlineData("request")]
	public async Task Send_PastTheTimeLimit_FailsWithTimeout(string from)
	{
		using TokenServer server = new() { Hold = new TaskCompletionSource().Task };
		using ConnectionHost host = from == "Timeout" ? Host(server, ("Timeout", "00:00:05")) : Host(server);
		using HttpRequestMessage request = Request("GET");
		if (from == "request")
		{
			request.Options.Set(ConnectionRequestOptions.Timeout, TimeSpan.FromSeconds(5));
		}

		HttpClient client = await ClientAsync(host);

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => client.SendAsync(request, _limit.Token));

		Assert.Equal(ConnectionFailureReason.Timeout, exception.Reason);
	}

	[Fact]
	public async Task Send_WithAttemptsPastTheirLimit_RepeatsThemAndThenFailsWithTimeout()
	{
		using TokenServer server = new() { Hold = new TaskCompletionSource().Task };
		using ConnectionHost host = Host(server, ("Retry:AttemptTimeout", "00:00:09"), ("Retry:MaxRetries", "2"));
		using HttpRequestMessage request = Request("GET");
		HttpClient client = await ClientAsync(host);

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => client.SendAsync(request, _limit.Token));

		Assert.Equal(ConnectionFailureReason.Timeout, exception.Reason);
		Assert.Equal(3, _clock.Waits.Count(static wait => wait == TimeSpan.FromSeconds(9)));
	}

	// Two requests a second, one of them at once: each further one waits half a second.
	[Fact]
	public async Task Send_AboveTheRate_Waits()
	{
		using TokenServer server = new(static (_, _) => TokenServer.Response("200 OK"));
		using ConnectionHost host = Host(server, ("RateLimit:PermitsPerSecond", "2"), ("RateLimit:Burst", "1"));
		HttpClient client = await ClientAsync(host);

		for (int call = 0; call < 3; call++)
		{
			using HttpResponseMessage response = await client.GetAsync(new Uri("things", UriKind.Relative), _limit.Token);
		}

		Assert.Equal([TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(0.5)], _clock.Waits);
	}

	// Every send counts against the rate, a retry and the one after new credentials included.
	[Theory]
	[InlineData("GET", "503 Service Unavailable", "3")]
	[InlineData("POST", "401 Unauthorized", "0")]
	public async Task Send_AnotherSendOfARequest_TakesAPermitOfItsOwn(string method, string first, string retries)
	{
		using TokenServer server = new((_, number) => TokenServer.Response(number == 1 ? first : "200 OK"));
		using ConnectionHost host = SignedHost(server, ("RateLimit:PermitsPerSecond", "2"), ("RateLimit:Burst", "1"), ("Retry:Delay", "00:00:00"), ("Retry:MaxRetries", retries));
		using HttpRequestMessage request = Request(method);
		HttpClient client = await ClientAsync(host);

		using HttpResponseMessage response = await client.SendAsync(request, _limit.Token);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal([TimeSpan.FromSeconds(0.5)], _clock.Waits);
	}

	// A request that stops waiting leaves its turn to the one behind it.
	[Fact]
	public async Task Send_CancelledWhileWaitingForItsTurn_GivesTheTurnUp()
	{
		using TokenServer server = new(static (_, _) => TokenServer.Response("200 OK"));
		using ConnectionHost host = Host(server, ("RateLimit:PermitsPerSecond", "2"), ("RateLimit:Burst", "1"));
		HttpClient client = await ClientAsync(host);
		Uri things = new("things", UriKind.Relative);
		using HttpResponseMessage first = await client.GetAsync(things, _limit.Token);
		using CancellationTokenSource gaveUp = CancellationTokenSource.CreateLinkedTokenSource(_limit.Token);

		_clock.Paused = true;
		Task<HttpResponseMessage> waiting = client.GetAsync(things, gaveUp.Token);
		Task<HttpResponseMessage> behind = client.GetAsync(things, _limit.Token);
		_clock.Paused = false;
		await gaveUp.CancelAsync();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
		using HttpResponseMessage response = await behind.ConfigureAwait(true);
		Assert.Equal([TimeSpan.FromSeconds(0.5)], _clock.Waits);
		Assert.Equal(2, server.Requests.Count);
	}

	// A turn that would come after the time limit is not waited for.
	[Fact]
	public async Task Send_WithATurnAfterTheTimeLimit_FailsWithTimeout()
	{
		using TokenServer server = new(static (_, _) => TokenServer.Response("200 OK"));
		using ConnectionHost host = Host(server, ("RateLimit:PermitsPerSecond", "0.001"));
		HttpClient client = await ClientAsync(host);
		using HttpResponseMessage first = await client.GetAsync(new Uri("things", UriKind.Relative), _limit.Token);

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => client.GetAsync(new Uri("things", UriKind.Relative), _limit.Token));

		Assert.Equal(ConnectionFailureReason.Timeout, exception.Reason);
		_ = Assert.Single(server.Requests);
	}

	// A request lowers the limit of the connection and cannot raise it.
	[Theory]
	[InlineData(5, false)]
	[InlineData(1000, false)]
	[InlineData(100, true)]
	public async Task Send_WithAResponseLimitOfItsOwn_TakesTheLower(long ownLimit, bool connectionIsLarger)
	{
		using TokenServer server = new(static (_, _) => TokenServer.Response("200 OK", new string('a', 50)));
		using ConnectionHost host = Host(server, ("MaxResponseBytes", connectionIsLarger ? "1000" : "10"));
		using HttpRequestMessage request = Request("GET");
		request.Options.Set(ConnectionRequestOptions.MaxResponseBytes, ownLimit);
		HttpClient client = await ClientAsync(host);

		if (connectionIsLarger)
		{
			using HttpResponseMessage response = await client.SendAsync(request, _limit.Token);
			Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		}
		else
		{
			ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => client.SendAsync(request, _limit.Token));
			Assert.Equal(ConnectionFailureReason.ResponseTooLarge, exception.Reason);
		}
	}

	// The body ends early, so only a response that was not read in advance comes back.
	[Fact]
	public async Task Send_Streaming_DoesNotReadTheBodyFirst()
	{
		using TokenServer server = new(static (_, _) => "HTTP/1.1 200 OK\r\nContent-Length: 15\r\nContent-Type: text/plain\r\nConnection: close\r\n\r\nshort");
		using ConnectionHost host = Host(server);
		using HttpRequestMessage request = Request("GET");
		request.Options.Set(ConnectionRequestOptions.Streaming, true);
		HttpClient client = await ClientAsync(host);

		using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, _limit.Token);

		Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
		Assert.Equal(15, response.Content.Headers.ContentLength);
	}

	[Theory]
	[InlineData("HTTP/1.1 200 OK\r\nContent-Length: 30\r\nConnection: close\r\n\r\n012345678901234567890123456789")]
	[InlineData("HTTP/1.1 200 OK\r\nConnection: close\r\n\r\n012345678901234567890123456789")]
	public async Task Send_StreamingAResponseOverTheLimit_Fails(string answer)
	{
		using TokenServer server = new((_, _) => answer);
		using ConnectionHost host = Host(server, ("MaxResponseBytes", "20"));
		using HttpRequestMessage request = Request("GET");
		request.Options.Set(ConnectionRequestOptions.Streaming, true);
		HttpClient client = await ClientAsync(host);

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(async () =>
		{
			using HttpResponseMessage response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, _limit.Token).ConfigureAwait(true);
			using Stream body = await response.Content.ReadAsStreamAsync(_limit.Token).ConfigureAwait(true);
			await body.CopyToAsync(Stream.Null, _limit.Token).ConfigureAwait(true);
		});

		Assert.Equal(ConnectionFailureReason.ResponseTooLarge, exception.Reason);
	}

	[Theory]
	[InlineData("Timeout", "0")]
	[InlineData("Timeout", "soon")]
	[InlineData("Retry", "3")]
	[InlineData("Retry:MaxRetry", "3")]
	[InlineData("Retry:MaxRetries", "-1")]
	[InlineData("Retry:MaxRetries", "11")]
	[InlineData("Retry:Delay", "-00:00:01")]
	[InlineData("Retry:AttemptTimeout", "00:00:00")]
	[InlineData("RateLimit:PermitsPerSecond", "0")]
	[InlineData("RateLimit:Burst", "5")]
	public async Task ABadTimeRetryOrRateSetting_StopsTheHostAndTheClient(string key, string value)
	{
		ArgumentNullException.ThrowIfNull(key);
		using TokenServer server = new();
		using ConnectionHost host = Host(server, (key, value));

		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(host.Services.GetRequiredService<IStartupValidator>().Validate);
		Assert.Contains(key.Split(':')[0], exception.Message, StringComparison.Ordinal);
		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => ClientAsync(host));
	}

	private static HttpRequestMessage Request(string method, ConnectionRetryMode? mode = null, bool key = false)
	{
		HttpRequestMessage request = new(new HttpMethod(method), new Uri("things", UriKind.Relative));
		if (mode is { } chosen)
		{
			request.Options.Set(ConnectionRequestOptions.RetryMode, chosen);
		}

		if (key)
		{
			request.Options.Set(ConnectionRequestOptions.IdempotencyKey, "key-1");
		}

		return request;
	}

	// The signature of the attempt with this number, once and no other.
	private static bool Signed(string request, int number) =>
		request.Split("\r\n").Where(static line => line.StartsWith("X-Signature:", StringComparison.Ordinal)).SequenceEqual(
			[string.Create(CultureInfo.InvariantCulture, $"X-Signature: {number}")]);

	private async Task<HttpClient> ClientAsync(ConnectionHost host) =>
		await host.Services.GetRequiredService<IConnectionHttpClientProvider>().GetClientAsync("crm", stepName: null, _limit.Token).ConfigureAwait(true);

	private ConnectionHost SignedHost(TokenServer server, params (string Key, string Value)[] more) =>
		Host(server, services => services.AddSingleton<IConnectionAuthenticator>(_signer), [("Auth:Kind", "Signer"), .. more]);

	private ConnectionHost Host(TokenServer server, params (string Key, string Value)[] more) => Host(server, after: null, more);

	private ConnectionHost Host(TokenServer server, Action<IServiceCollection>? after, params (string Key, string Value)[] more)
	{
		Dictionary<string, string?> settings = new(StringComparer.OrdinalIgnoreCase)
		{
			["Connections:crm:Type"] = "http",
			["Connections:crm:BaseAddress"] = server.Address.GetLeftPart(UriPartial.Authority) + "/api/",
			["Connections:crm:Network:AllowLoopback"] = "true",
		};
		foreach ((string key, string value) in more)
		{
			settings["Connections:crm:" + key] = value;
		}

		return new ConnectionHost(settings, before: services => services.AddSingleton<TimeProvider>(_clock), after);
	}

	// Numbers its signatures and adds them with Add, so that a header left from an attempt before would show.
	private sealed class Signer : IConnectionAuthenticator
	{
		private int _signed;

		public bool Answers { get; set; } = true;

		public string Kind => "Signer";

		public ValueTask AuthenticateAsync(HttpRequestMessage request, ConnectionDefinition connection, CancellationToken cancellationToken)
		{
			request.Headers.Add("X-Signature", Interlocked.Increment(ref _signed).ToString(CultureInfo.InvariantCulture));
			return ValueTask.CompletedTask;
		}

		public ValueTask<bool> OnRejectedAsync(HttpResponseMessage response, ConnectionDefinition connection, CancellationToken cancellationToken) =>
			ValueTask.FromResult(Answers);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container creates it.")]
	private sealed class WaitHeaderParser : IRateLimitHintParser
	{
		public string ConnectionType => "HTTP";

		public bool TryGetRetryDelay(HttpResponseMessage response, DateTimeOffset now, out TimeSpan delay)
		{
			delay = default;
			if (!response.Headers.TryGetValues("X-Wait-Seconds", out IEnumerable<string>? values))
			{
				return false;
			}

			delay = TimeSpan.FromSeconds(int.Parse(values.First(), CultureInfo.InvariantCulture));
			return true;
		}
	}
}
