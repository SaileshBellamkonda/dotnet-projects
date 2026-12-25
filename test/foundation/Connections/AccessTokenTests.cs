// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

using GoldBull.Connections.Authentication;
using GoldBull.Http;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Connections;

/// <summary>Tests the OAuth2 kind and the access token of a connection against servers on the loopback address.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AccessTokenTests
{
	private const string ADDRESS = "https://crm.example.com/api/items";

	private const string MARKER = "Zq9Mark";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task GetAccessToken_WithClientCredentials_SharesOneTokenWithTheRequests()
	{
		using TokenServer server = new();
		RecordingStore store = new();
		using ConnectionHost host = Host(server, [("Scope", "read write"), ("ClientSecret", "secret:config:Vault:ClientSecret")], network: null, store);

		ConnectionAccessToken token = await TokenAsync(host);
		using HttpRequestMessage request = await AuthenticateAsync(host);

		Assert.Equal("t1", token.Value);
		Assert.NotNull(token.ExpiresAt);
		Assert.Equal("Bearer t1", Authorization(request));
		string sent = Assert.Single(server.Requests);
		Assert.StartsWith("POST /token HTTP/1.1\r\n", sent, StringComparison.Ordinal);
		Assert.EndsWith("client_id=client&client_secret=from-the-vault&scope=read+write&grant_type=client_credentials", sent, StringComparison.Ordinal);
		Assert.StartsWith("connection:crm#", Assert.Single(store.Keys), StringComparison.Ordinal);
	}

	[Fact]
	public async Task GetAccessToken_WithARefreshToken_UsesTheRotatedOneAfterARejection()
	{
		using TokenServer server = new(static (_, number) => TokenServer.Token(number, refreshToken: "rotated"));
		using ConnectionHost host = Host(server, ("RefreshToken", "first"));

		ConnectionAccessToken first = await TokenAsync(host);
		ConnectionAccessToken second = await TokenAsync(host, rejected: first.Value);

		Assert.Equal("t2", second.Value);
		string[] sent = [.. server.Requests];
		Assert.EndsWith("grant_type=refresh_token&refresh_token=first", sent[0], StringComparison.Ordinal);
		Assert.EndsWith("grant_type=refresh_token&refresh_token=rotated1", sent[1], StringComparison.Ordinal);
	}

	// The server has spent the refresh token once it has the request: the caller that gives up may not take the answer, or the client that reads it, with it.
	[Fact]
	public async Task GetAccessToken_CancelledAfterTheRequestWasSent_KeepsTheRotatedRefreshToken()
	{
		using TokenServer server = new(static (_, number) => TokenServer.Token(number, refreshToken: "rotated"));
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		server.Hold = release.Task;
		using ConnectionHost host = Host(server, ("RefreshToken", "first"));
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		ConnectionDefinition connection = await host.GetAsync("crm");

		Task<ConnectionAccessToken> first = Tokens(host).GetAsync(connection, null, caller.Token).AsTask();
		await server.Arrived.ConfigureAwait(true);
		await caller.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
		release.SetResult();
		ConnectionAccessToken next = await TokenAsync(host, rejected: "t1");

		Assert.Equal("t2", next.Value);
		Assert.EndsWith("refresh_token=rotated1", server.Requests.ToArray()[1], StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(HttpStatusCode.Unauthorized, true, "t2")]
	[InlineData(HttpStatusCode.Forbidden, false, "t1")]
	public async Task OnRejected_OfAnOAuth2Connection_ReplacesTheRefusedTokenOn401(HttpStatusCode status, bool again, string next)
	{
		using TokenServer server = new();
		using ConnectionHost host = Host(server);
		ConnectionDefinition connection = await host.GetAsync("crm");
		IConnectionAuthenticator authenticator = Authenticator(host, connection);
		using HttpRequestMessage request = await AuthenticateAsync(host);
		using HttpResponseMessage response = new(status) { RequestMessage = request };

		bool worthIt = await authenticator.OnRejectedAsync(response, connection, Ct);
		using HttpRequestMessage second = await AuthenticateAsync(host);

		Assert.Equal(again, worthIt);
		Assert.Equal("Bearer " + next, Authorization(second));
	}

	[Theory]
	[InlineData("ApiKey")]
	[InlineData("Basic")]
	[InlineData("Bearer")]
	public async Task OnRejected_OfAFixedSecret_IsNotWorthAnotherAttempt(string kind)
	{
		using ConnectionHost host = Host(null, ("Kind", kind));
		ConnectionDefinition connection = await host.GetAsync("crm");
		using HttpResponseMessage response = new(HttpStatusCode.Unauthorized);

		Assert.False(await Authenticator(host, connection).OnRejectedAsync(response, connection, Ct));
	}

	[Theory]
	[InlineData("400 Bad Request", ConnectionFailureReason.Unauthorized, 400)]
	[InlineData("401 Unauthorized", ConnectionFailureReason.Unauthorized, 401)]
	[InlineData("403 Forbidden", ConnectionFailureReason.Unauthorized, 403)]
	[InlineData("500 Internal Server Error", ConnectionFailureReason.Rejected, 500)]
	[InlineData("200 OK", ConnectionFailureReason.Rejected, null)]
	public async Task GetAccessToken_WhenTheEndpointRefuses_SaysWhy(string status, ConnectionFailureReason reason, int? code)
	{
		using TokenServer server = new((_, _) => TokenServer.Response(status, $$"""{"error":"{{MARKER}}"}"""));
		using ConnectionHost host = Host(server, ("ClientSecret", MARKER + "-secret"));

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => TokenAsync(host));

		AssertFailure(exception, reason, code);
	}

	[Fact]
	public async Task GetAccessToken_WithAnAnswerThatIsNoJson_SaysRejected()
	{
		using TokenServer server = new(static (_, _) => TokenServer.Response("200 OK", "<html>" + MARKER + "</html>"));
		using ConnectionHost host = Host(server);

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => TokenAsync(host));

		AssertFailure(exception, ConnectionFailureReason.Rejected, null);
	}

	[Fact]
	public async Task GetAccessToken_WithAnAnswerOverTheCap_StopsReading()
	{
		using TokenServer server = new(static (_, _) => TokenServer.Response("200 OK", $$"""{"access_token":"{{new string('a', 1024 * 1024)}}"}"""));
		using ConnectionHost host = Host(server);

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => TokenAsync(host));

		AssertFailure(exception, ConnectionFailureReason.ResponseTooLarge, null);
	}

	[Fact]
	public async Task GetAccessToken_FromAnAddressNobodyListensOn_SaysUnreachable()
	{
		using ConnectionHost host = Host(null, ("TokenUrl", $"http://127.0.0.1:{ClosedPort()}/{MARKER}"));

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => TokenAsync(host));

		AssertFailure(exception, ConnectionFailureReason.Unreachable, null);
	}

	[Fact]
	public async Task GetAccessToken_FromABlockedAddress_SendsNothing()
	{
		using TokenServer server = new();
		using ConnectionHost host = Host(server, [], [("AllowLoopback", "false")]);

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => TokenAsync(host));

		AssertFailure(exception, ConnectionFailureReason.AddressBlocked, null);
		Assert.Empty(server.Requests);
	}

	[Fact]
	public async Task GetAccessToken_FromAnEndpointThatRedirects_DoesNotFollow()
	{
		using TokenServer elsewhere = new();
		using TokenServer server = new((_, _) => TokenServer.Response("307 Temporary Redirect", string.Empty, $"Location: {elsewhere.Address}"));
		using ConnectionHost host = Host(server);

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => TokenAsync(host));

		AssertFailure(exception, ConnectionFailureReason.Rejected, 307);
		Assert.Empty(elsewhere.Requests);
	}

	[Fact]
	public async Task GetAccessToken_AfterASetCookie_SendsNoCookie()
	{
		using TokenServer server = new(static (_, number) => TokenServer.Token(number, headers: "Set-Cookie: session=1; Path=/"));
		using ConnectionHost host = Host(server);

		ConnectionAccessToken first = await TokenAsync(host);
		_ = await TokenAsync(host, rejected: first.Value);

		Assert.Equal(2, server.Requests.Count);
		Assert.DoesNotContain(server.Requests, static request => request.Contains("Cookie", StringComparison.OrdinalIgnoreCase));
	}

	// The name of the token endpoint exists nowhere, so only the proxy can have been asked for it.
	[Fact]
	public async Task GetAccessToken_WithAProxy_SendsTheRequestThroughItWithItsCredentials()
	{
		using TokenServer proxy = new(static (request, number) => request.Contains("Proxy-Authorization:", StringComparison.Ordinal)
			? TokenServer.Token(number)
			: TokenServer.Response("407 Proxy Authentication Required", string.Empty, "Proxy-Authenticate: Basic realm=\"proxy\""));
		using ConnectionHost host = Host(
			null,
			[("TokenUrl", "http://auth.invalid/token")],
			[("Proxy", $"http://{proxy.Address.Authority}"), ("ProxyEnforcesAddressPolicy", "true"), ("ProxyUserName", "gate"), ("ProxyPassword", "secret:config:Vault:ClientSecret")]);

		ConnectionAccessToken token = await TokenAsync(host);

		Assert.Equal("t2", token.Value);
		string sent = proxy.Requests.ToArray()[1];
		Assert.StartsWith("POST http://auth.invalid/token HTTP/1.1\r\n", sent, StringComparison.Ordinal);
		Assert.Contains("Proxy-Authorization: Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("gate:from-the-vault")), sent, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("http://127.0.0.1:1", null)]
	[InlineData("http://127.0.0.1:1", "false")]
	[InlineData("socks5://127.0.0.1:1", "true")]
	[InlineData("not an address", "true")]
	public async Task GetAccessToken_WithAProxyThatCannotBeUsed_SendsNothing(string proxy, string? enforces)
	{
		using TokenServer server = new();
		using ConnectionHost host = Host(server, [], [("Proxy", proxy), ("ProxyEnforcesAddressPolicy", enforces)]);

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => TokenAsync(host));

		AssertFailure(exception, ConnectionFailureReason.RequestRefused, null);
		Assert.Empty(server.Requests);
	}

	[Fact]
	public async Task GetAccessToken_WithAProxyPasswordThatBreaksALine_SendsNothing()
	{
		using TokenServer server = new();
		using ConnectionHost host = Host(
			server,
			[],
			[("Proxy", "http://127.0.0.1:1"), ("ProxyEnforcesAddressPolicy", "true"), ("ProxyUserName", "gate"), ("ProxyPassword", MARKER + "\r\n")]);

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => TokenAsync(host));

		AssertFailure(exception, ConnectionFailureReason.SecretUnavailable, null);
		Assert.Empty(server.Requests);
	}

	[Theory]
	[InlineData("TokenUrl", null)]
	[InlineData("TokenUrl", "/token")]
	[InlineData("TokenUrl", "ftp://auth.example/token")]
	[InlineData("ClientId", null)]
	public async Task GetAccessToken_WithoutAUsableSetting_Fails(string setting, string? value)
	{
		using ConnectionHost host = Host(null, ("TokenUrl", "https://auth.invalid/token"), (setting, value));

		Exception exception = await Assert.ThrowsAnyAsync<Exception>(() => TokenAsync(host));

		Assert.True(exception is InvalidOperationException || exception is ConnectionException { Reason: ConnectionFailureReason.SecretUnavailable });
		Assert.Contains("crm", exception.Message, StringComparison.Ordinal);
	}

	// Without a refresh token the client secret is what proves the client.
	[Fact]
	public async Task GetAccessToken_WithClientCredentialsAndNoSecret_SendsNothing()
	{
		using TokenServer server = new();
		using ConnectionHost host = Host(server, ("ClientSecret", null));

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => TokenAsync(host));

		AssertFailure(exception, ConnectionFailureReason.SecretUnavailable, null);
		Assert.Empty(server.Requests);
	}

	// The token goes into a header next, so one that would break a line is refused like a secret.
	[Theory]
	[InlineData("access_token")]
	[InlineData("token_type")]
	public async Task GetAccessToken_WithATokenThatBreaksALine_Fails(string member)
	{
		string other = member == "access_token" ? "token_type" : "access_token";
		using TokenServer server = new((_, _) => TokenServer.Response("200 OK", $$"""{"{{member}}":"{{MARKER}}\r\nX-Injected: 1","{{other}}":"Bearer"}"""));
		using ConnectionHost host = Host(server);

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => AuthenticateAsync(host));

		AssertFailure(exception, ConnectionFailureReason.SecretUnavailable, null);
	}

	[Fact]
	public async Task GetAccessToken_OfAConnectionWithoutOAuth2_Fails()
	{
		using ConnectionHost host = Host(null, ("Kind", "Bearer"));

		InvalidOperationException exception = await Assert.ThrowsAsync<InvalidOperationException>(() => TokenAsync(host));

		Assert.Contains("crm", exception.Message, StringComparison.Ordinal);
	}

	private static ConnectionHost Host(TokenServer? server, params (string Key, string? Value)[] auth) => Host(server, auth, network: null);

	private static ConnectionHost Host(
		TokenServer? server, (string Key, string? Value)[] auth, (string Key, string? Value)[]? network, RecordingStore? store = null)
	{
		Dictionary<string, string?> settings = new(StringComparer.Ordinal)
		{
			["Connections:crm:Type"] = "http",
			["Connections:crm:Network:AllowLoopback"] = "true",
			["Connections:crm:Auth:Kind"] = "OAuth2",
			["Connections:crm:Auth:ClientId"] = "client",
			["Connections:crm:Auth:ClientSecret"] = "secret",
			["Connections:crm:Auth:Token"] = "token",
			["Connections:crm:Auth:Key"] = "key",
			["Connections:crm:Auth:Header"] = "X-Api-Key",
			["Connections:crm:Auth:Password"] = "password",
			["Vault:ClientSecret"] = "from-the-vault",
		};
		if (server is not null)
		{
			settings["Connections:crm:Auth:TokenUrl"] = server.Address.AbsoluteUri;
		}

		foreach ((string key, string? value) in network ?? [])
		{
			settings["Connections:crm:Network:" + key] = value;
		}

		foreach ((string key, string? value) in auth)
		{
			settings["Connections:crm:Auth:" + key] = value;
		}

		return new ConnectionHost(settings, store is null ? null : services => services.AddSingleton<IOAuth2TokenStore>(store));
	}

	private static IConnectionAccessTokenProvider Tokens(ConnectionHost host) => host.Services.GetRequiredService<IConnectionAccessTokenProvider>();

	private static async Task<ConnectionAccessToken> TokenAsync(ConnectionHost host, string? rejected = null) =>
		await Tokens(host).GetAsync(await host.GetAsync("crm").ConfigureAwait(false), rejected, Ct).ConfigureAwait(false);

	private static IConnectionAuthenticator Authenticator(ConnectionHost host, ConnectionDefinition connection)
	{
		IConnectionAuthenticator? authenticator = host.Services.GetRequiredService<ConnectionAuthenticators>().For(connection);
		Assert.NotNull(authenticator);
		return authenticator;
	}

	private static async Task<HttpRequestMessage> AuthenticateAsync(ConnectionHost host)
	{
		ConnectionDefinition connection = await host.GetAsync("crm").ConfigureAwait(false);
		HttpRequestMessage request = new(HttpMethod.Get, ADDRESS);
		await Authenticator(host, connection).AuthenticateAsync(request, connection, Ct).ConfigureAwait(false);
		return request;
	}

	private static string Authorization(HttpRequestMessage request) => Assert.Single(request.Headers.NonValidated["Authorization"]);

	private static void AssertFailure(ConnectionException exception, ConnectionFailureReason reason, int? status)
	{
		Assert.Equal((reason, status, "crm"), (exception.Reason, exception.StatusCode, exception.ConnectionName));
		Assert.Null(exception.InnerException);
		Assert.DoesNotContain(MARKER, exception.ToString(), StringComparison.Ordinal);
	}

	private static int ClosedPort()
	{
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		int port = ((IPEndPoint)listener.LocalEndpoint).Port;
		listener.Stop();
		return port;
	}

	private sealed class RecordingStore : IOAuth2TokenStore
	{
		private readonly ConcurrentDictionary<string, OAuth2TokenState> _states = new(StringComparer.Ordinal);

		public ICollection<string> Keys => _states.Keys;

		public ValueTask<OAuth2TokenState?> GetAsync(string key, CancellationToken cancellationToken = default) => ValueTask.FromResult(_states.GetValueOrDefault(key));

		public async ValueTask<OAuth2TokenState> UpdateAsync(
			string key, Func<OAuth2TokenState?, CancellationToken, ValueTask<OAuth2TokenState>> update, CancellationToken cancellationToken = default) =>
			_states[key] = await update(_states.GetValueOrDefault(key), cancellationToken).ConfigureAwait(false);
	}
}
