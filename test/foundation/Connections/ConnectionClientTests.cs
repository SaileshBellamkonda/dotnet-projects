// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.Connections;

/// <summary>Tests the client of a connection against servers on the loopback address. Every call has a time limit.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectionClientTests : IDisposable
{
	private readonly CancellationTokenSource _limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public ConnectionClientTests() => _limit.CancelAfter(TimeSpan.FromSeconds(20));

	public void Dispose() => _limit.Dispose();

	[Fact]
	public async Task GetClientAsync_ReturnsOneClientWithTheConfiguredAddress_WhichACallerCannotCloseForOthers()
	{
		using TokenServer server = new(static (_, _) => TokenServer.Response("200 OK", "{}"));
		using ConnectionHost host = Host(Base(server));

		HttpClient first = await ClientAsync(host);
		first.Dispose();
		HttpClient second = await ClientAsync(host);

		Assert.Same(first, second);
		Assert.Equal(new Uri(Base(server)), second.BaseAddress);
		Assert.Equal("{}", await second.GetStringAsync(Relative("things"), _limit.Token));
		Assert.StartsWith("GET /api/things HTTP/1.1", Assert.Single(server.Requests), StringComparison.Ordinal);
	}

	[Fact]
	public async Task GetClientAsync_AfterTheSettingsChanged_UsesThem()
	{
		using TokenServer server = new(static (_, _) => TokenServer.Response("200 OK", "{}"));
		using ConnectionHost host = Host(Base(server));
		HttpClient first = await ClientAsync(host);

		host.Configuration["Connections:crm:BaseAddress"] = Base(server) + "v2/";
		HttpClient second = await ClientAsync(host);

		Assert.NotSame(first, second);
		Assert.Equal(new Uri(Base(server) + "v2/"), second.BaseAddress);
	}

	// The provider keeps no replaced client alive, so that settings which change for ever do not collect clients for ever.
	[Fact]
	public async Task GetClientAsync_AReplacedClientThatNobodyHolds_IsReleased()
	{
		using TokenServer server = new();
		using ConnectionHost host = Host(Base(server));
		WeakReference replaced = Weakly(Clients(host));
		host.Configuration["Connections:crm:BaseAddress"] = Base(server) + "v2/";
		_ = await ClientAsync(host);

		GC.Collect();
		GC.WaitForPendingFinalizers();
		GC.Collect();

		Assert.False(replaced.IsAlive);
	}

	[Fact]
	public async Task GetClientAsync_AReplacedClientThatIsHeld_StillSendsAndClosesWithTheHost()
	{
		using TokenServer server = new(static (_, _) => TokenServer.Response("200 OK", "{}"));
		ConnectionHost host = Host(Base(server));
		HttpClient first = await ClientAsync(host);
		host.Configuration["Connections:crm:BaseAddress"] = Base(server) + "v2/";
		_ = await ClientAsync(host);
		GC.Collect();

		using HttpResponseMessage response = await first.GetAsync(Relative("things"), _limit.Token);
		host.Dispose();

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		_ = await Assert.ThrowsAsync<ObjectDisposedException>(() => first.GetAsync(Relative("things"), _limit.Token));
	}

	[Fact]
	public async Task Send_OutsideTheBasePath_IsRefusedAndNotSent()
	{
		using TokenServer server = new();
		using ConnectionHost host = Host(Base(server));
		HttpClient client = await ClientAsync(host);

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => client.GetAsync(new Uri("/other", UriKind.Relative), _limit.Token));

		Assert.Equal(ConnectionFailureReason.RequestRefused, exception.Reason);
		Assert.Empty(server.Requests);
	}

	[Fact]
	public async Task Send_ToABlockedAddress_IsRefusedAndNotSent()
	{
		using TokenServer server = new();
		using ConnectionHost host = Host(Base(server), ("Network:AllowLoopback", "false"));
		HttpClient client = await ClientAsync(host);

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => client.GetAsync(Relative("things"), _limit.Token));

		Assert.Equal(ConnectionFailureReason.AddressBlocked, exception.Reason);
		Assert.Empty(server.Requests);
	}

	// The signer covers the method, the address, the caller's header and the body, so anything changed after it would break the signature.
	[Theory]
	[InlineData("POST")]
	[InlineData("PUT")]
	public async Task Send_WithASigningKind_SignsWhatIsSent(string method)
	{
		using TokenServer server = new(static (request, _) => TokenServer.Response(Verifies(request) ? "200 OK" : "403 Forbidden"));
		using ConnectionHost host = Host(Base(server), after: static services => services.AddConnectionAuthenticator<Signer>(), more: ("Auth:Kind", "Signer"));
		HttpClient client = await ClientAsync(host);
		using HttpRequestMessage request = new(new HttpMethod(method), Relative("things?page=1")) { Content = new StringContent("the body") };
		request.Headers.Add("X-Trace", "abc");

		using HttpResponseMessage response = await client.SendAsync(request, _limit.Token);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Send_ASignedBodyOverTheBufferCap_IsRefusedAndNotSent(bool alreadyBuffered)
	{
		using TokenServer server = new();
		using ConnectionHost host = Host(Base(server), after: static services => services.AddConnectionAuthenticator<Signer>(), more: ("Auth:Kind", "Signer"));
		HttpClient client = await ClientAsync(host);
		using ByteArrayContent body = new(new byte[(4 * 1024 * 1024) + 1]);
		if (alreadyBuffered)
		{
			await body.LoadIntoBufferAsync(_limit.Token);
		}

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => client.PostAsync(Relative("things"), body, _limit.Token));

		Assert.Equal(ConnectionFailureReason.RequestRefused, exception.Reason);
		Assert.Empty(server.Requests);
	}

	// A body without a length can only be buffered to learn its size, and what was read of it then cannot be sent again.
	[Fact]
	public async Task Send_ARepeatableBodyOfUnknownLengthOverTheBufferCap_IsRefusedAndNotSent()
	{
		using TokenServer server = new();
		using ConnectionHost host = Host(Base(server));
		HttpClient client = await ClientAsync(host);
		using HttpRequestMessage request = new(HttpMethod.Post, Relative("things")) { Content = new UnsizedContent((4 * 1024 * 1024) + 1) };
		request.Options.Set(ConnectionRequestOptions.IdempotencyKey, "k");

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => client.SendAsync(request, _limit.Token));

		Assert.Equal(ConnectionFailureReason.RequestRefused, exception.Reason);
		Assert.Empty(server.Requests);
	}

	private sealed class UnsizedContent(int length) : HttpContent
	{
		protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => stream.WriteAsync(new byte[length]).AsTask();

		protected override bool TryComputeLength(out long computed)
		{
			computed = 0;
			return false;
		}
	}

	// An exception of a host's authenticator can quote a header value, so neither its text nor the exception goes on.
	[Fact]
	public async Task Send_WhenTheAuthenticatorThrows_GivesNeitherItsTextNorItsException()
	{
		using TokenServer server = new();
		using ConnectionHost host = Host(Base(server), after: static services => services.AddConnectionAuthenticator<FailingSigner>(), more: ("Auth:Kind", "Failing"));
		HttpClient client = await ClientAsync(host);

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => client.GetAsync(Relative("things"), _limit.Token));

		Assert.Equal(ConnectionFailureReason.SecretUnavailable, exception.Reason);
		Assert.Null(exception.InnerException);
		Assert.DoesNotContain("marker", exception.ToString(), StringComparison.Ordinal);
		Assert.Empty(server.Requests);
	}

	[Fact]
	public async Task Send_WithABearerKind_PutsTheTokenOnTheRequest()
	{
		using TokenServer server = new(static (_, _) => TokenServer.Response("200 OK"));
		using ConnectionHost host = Host(Base(server), ("Auth:Kind", "Bearer"), ("Auth:Token", "abc"));
		HttpClient client = await ClientAsync(host);

		using HttpResponseMessage response = await client.GetAsync(Relative("things"), _limit.Token);

		Assert.Contains("Authorization: Bearer abc\r\n", Assert.Single(server.Requests), StringComparison.Ordinal);
	}

	[Fact]
	public async Task Send_AfterASetCookie_SendsNoCookie()
	{
		using TokenServer server = new(static (_, _) => TokenServer.Response("200 OK", "{}", "Set-Cookie: session=1; Path=/"));
		using ConnectionHost host = Host(Base(server));
		HttpClient client = await ClientAsync(host);

		_ = await client.GetStringAsync(Relative("first"), _limit.Token);
		_ = await client.GetStringAsync(Relative("second"), _limit.Token);

		Assert.Equal(2, server.Requests.Count);
		Assert.All(server.Requests, static request => Assert.DoesNotContain("Cookie:", request, StringComparison.OrdinalIgnoreCase));
	}

	[Fact]
	public async Task Send_GetsARedirect_AndDoesNotFollowIt()
	{
		using TokenServer server = new(static (_, _) => TokenServer.Response("302 Found", "", "Location: /api/elsewhere"));
		using ConnectionHost host = Host(Base(server));
		HttpClient client = await ClientAsync(host);

		using HttpResponseMessage response = await client.GetAsync(Relative("things"), _limit.Token);

		Assert.Equal(HttpStatusCode.Found, response.StatusCode);
		_ = Assert.Single(server.Requests);
	}

	// Each answer ends before the body it announces does. A client that read to the end would fail for the early end, not for the size.
	[Theory]
	[InlineData("HTTP/1.1 200 OK\r\nContent-Length: 10000000\r\nConnection: close\r\n\r\nshort")]
	[InlineData("HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\nConnection: close\r\n\r\n10\r\n0123456789abcdef\r\n10\r\n0123456789abcdef\r\n")]
	public async Task Send_AResponseOverTheLimit_IsNotReadToItsEnd(string answer)
	{
		using TokenServer server = new((_, _) => answer);
		using ConnectionHost host = Host(Base(server), ("MaxResponseBytes", "20"));
		HttpClient client = await ClientAsync(host);

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(
			() => client.GetAsync(Relative("things"), HttpCompletionOption.ResponseHeadersRead, _limit.Token));

		Assert.Equal(ConnectionFailureReason.ResponseTooLarge, exception.Reason);
		Assert.Equal(200, exception.StatusCode);
	}

	[Fact]
	public async Task Send_AResponseAtTheLimit_AndTheHeadOfALargerOne_AreTaken()
	{
		using TokenServer server = new(static (request, _) => request.StartsWith("HEAD", StringComparison.Ordinal)
			? "HTTP/1.1 200 OK\r\nContent-Length: 10000000\r\nConnection: close\r\n\r\n"
			: TokenServer.Response("200 OK", new string('a', 20)));
		using ConnectionHost host = Host(Base(server), ("MaxResponseBytes", "20"));
		HttpClient client = await ClientAsync(host);
		using HttpRequestMessage head = new(HttpMethod.Head, Relative("things"));

		string text = await client.GetStringAsync(Relative("things"), _limit.Token);
		using HttpResponseMessage response = await client.SendAsync(head, _limit.Token);

		Assert.Equal(20, text.Length);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	// The sync path has neither the credentials nor the size limit, so it is not offered.
	[Fact]
	public async Task Send_Synchronously_IsNotSupported()
	{
		using TokenServer server = new();
		using ConnectionHost host = Host(Base(server), ("Auth:Kind", "Bearer"), ("Auth:Token", "abc"));
		HttpClient client = await ClientAsync(host);
		using HttpRequestMessage request = new(HttpMethod.Get, Relative("things"));

		_ = Assert.Throws<NotSupportedException>(() => client.Send(request, _limit.Token));
		Assert.Empty(server.Requests);
	}

	[Fact]
	public async Task Send_WithAProxyThatEnforcesThePolicy_GoesThroughIt()
	{
		using TokenServer proxy = new(static (_, _) => TokenServer.Response("200 OK", "{}"));
		using ConnectionHost host = Host(
			"http://service.example.test/api/",
			("Network:Proxy", proxy.Address.GetLeftPart(UriPartial.Authority)),
			("Network:ProxyEnforcesAddressPolicy", "true"));
		HttpClient client = await ClientAsync(host);

		_ = await client.GetStringAsync(Relative("things"), _limit.Token);

		Assert.StartsWith("GET http://service.example.test/api/things HTTP/1.1", Assert.Single(proxy.Requests), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Network:Proxy", "http://127.0.0.1:3128", "Network:ProxyEnforcesAddressPolicy", "false")]
	[InlineData("Network:Proxy", "http://127.0.0.1:3128", "Network:ProxyEnforcesAddressPolicy", "yes")]
	[InlineData("Network:Proxy", "socks5://127.0.0.1:1080", "Network:ProxyEnforcesAddressPolicy", "true")]
	public async Task AnUnusableProxy_StopsTheHostAndTheClient(string key, string value, string otherKey, string otherValue)
	{
		using ConnectionHost host = Host("http://service.example.test/", (key, value), (otherKey, otherValue));

		AssertStartFails(host, "proxy");
		_ = await Assert.ThrowsAnyAsync<Exception>(() => ClientAsync(host));
	}

	[Theory]
	[InlineData("Limits:AllowedMethods", "GET")]
	[InlineData("Limits:AllowedMethod:0", "GET")]
	[InlineData("Limits:AllowedPathPrefixes:0", "a/../b")]
	[InlineData("MaxResponseBytes", "0")]
	[InlineData("MaxResponseBytes", "1MB")]
	public async Task ABadLimit_StopsTheHostAndTheClient(string key, string value)
	{
		ArgumentNullException.ThrowIfNull(key);
		using ConnectionHost host = Host("http://service.example.test/", (key, value));

		AssertStartFails(host, key.Split(':')[0]);
		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => ClientAsync(host));
	}

	[Fact]
	public void GoodLimits_LetTheHostStart()
	{
		using ConnectionHost host = Host(
			"http://service.example.test/",
			("Limits:AllowedMethods:0", "GET"),
			("Limits:AllowedPathPrefixes:0", "a b"),
			("MaxResponseBytes", "1"));

		host.Services.GetRequiredService<IStartupValidator>().Validate();
	}

	// A guarded type refuses another step without a list, admits it with one and admits the owner step.
	[Theory]
	[InlineData("Http/Get", null, false)]
	[InlineData("Http/Get", "Http/Get", true)]
	[InlineData("Ssh/Run", null, true)]
	[InlineData(null, null, false)]
	public async Task GetClientAsync_ChecksTheStep(string? step, string? allowed, bool admitted)
	{
		using ConnectionHost host = Host(
			"http://service.example.test/",
			after: static services => services.AddSingleton(new GuardedConnectionType("http", ["Ssh/"])),
			more: allowed is null ? [] : [("AllowedSteps:0", allowed)]);
		IConnectionHttpClientProvider clients = Clients(host);

		if (admitted)
		{
			Assert.NotNull(await clients.GetClientAsync("crm", step, _limit.Token));
		}
		else
		{
			ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => clients.GetClientAsync("crm", step, _limit.Token).AsTask());
			Assert.Equal(ConnectionFailureReason.StepNotAllowed, exception.Reason);
		}
	}

	[Fact]
	public async Task GetClientAsync_AfterTheHostIsGone_Fails()
	{
		ConnectionHost host = Host("http://service.example.test/");
		IConnectionHttpClientProvider clients = Clients(host);
		HttpClient client = await clients.GetClientAsync("crm", stepName: null, _limit.Token);

		host.Dispose();

		_ = await Assert.ThrowsAsync<ObjectDisposedException>(() => clients.GetClientAsync("crm", stepName: null, _limit.Token).AsTask());
		_ = await Assert.ThrowsAsync<ObjectDisposedException>(() => client.GetAsync(Relative("things"), _limit.Token));
	}

	// In a method of its own, so that no local of the test keeps the client alive; the configuration answers without waiting
	[MethodImpl(MethodImplOptions.NoInlining)]
	[SuppressMessage("Reliability", "CA2012:Use ValueTasks correctly", Justification = "The task has completed, and its result is read once.")]
	private static WeakReference Weakly(IConnectionHttpClientProvider clients)
	{
		ValueTask<HttpClient> client = clients.GetClientAsync("crm", stepName: null, CancellationToken.None);
		Assert.True(client.IsCompletedSuccessfully);
		return new WeakReference(client.Result);
	}

	private static Uri Relative(string path) => new(path, UriKind.Relative);

	private static string Base(TokenServer server) => server.Address.GetLeftPart(UriPartial.Authority) + "/api/";

	private static IConnectionHttpClientProvider Clients(ConnectionHost host) => host.Services.GetRequiredService<IConnectionHttpClientProvider>();

	private async Task<HttpClient> ClientAsync(ConnectionHost host) => await Clients(host).GetClientAsync("crm", stepName: null, _limit.Token).ConfigureAwait(true);

	private static void AssertStartFails(ConnectionHost host, string names)
	{
		OptionsValidationException exception = Assert.Throws<OptionsValidationException>(host.Services.GetRequiredService<IStartupValidator>().Validate);

		Assert.Contains("'crm'", exception.Message, StringComparison.Ordinal);
		Assert.Contains(names, exception.Message, StringComparison.OrdinalIgnoreCase);
	}

	// A connection "crm" that may reach the loopback address.
	private static ConnectionHost Host(string baseAddress, params (string Key, string Value)[] more) => Host(baseAddress, after: null, more);

	private static ConnectionHost Host(string baseAddress, Action<IServiceCollection>? after, params (string Key, string Value)[] more)
	{
		Dictionary<string, string?> settings = new(StringComparer.OrdinalIgnoreCase)
		{
			["Connections:crm:Type"] = "http",
			["Connections:crm:BaseAddress"] = baseAddress,
			["Connections:crm:Network:AllowLoopback"] = "true",
		};
		foreach ((string key, string value) in more)
		{
			settings["Connections:crm:" + key] = value;
		}

		return new ConnectionHost(settings, after: after);
	}

	private static string Signature(string method, string target, string trace, string body) =>
		Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{method}\n{target}\n{trace}\n{body}")));

	// What the service does: build the signature again from what arrived.
	private static bool Verifies(string request)
	{
		int end = request.IndexOf("\r\n\r\n", StringComparison.Ordinal);
		string[] lines = request[..end].Split("\r\n");
		string[] start = lines[0].Split(' ');
		string Header(string name) => lines.FirstOrDefault(line => line.StartsWith(name + ": ", StringComparison.OrdinalIgnoreCase))?[(name.Length + 2)..] ?? string.Empty;

		return Header("X-Signature") == Signature(start[0], start[1], Header("X-Trace"), request[(end + 4)..]);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container creates it.")]
	private sealed class Signer : IConnectionAuthenticator
	{
		public string Kind => "Signer";

		public async ValueTask AuthenticateAsync(HttpRequestMessage request, ConnectionDefinition connection, CancellationToken cancellationToken)
		{
			string body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
			string trace = request.Headers.TryGetValues("X-Trace", out IEnumerable<string>? values) ? values.First() : string.Empty;
			request.Headers.Add("X-Signature", Signature(request.Method.Method, request.RequestUri!.PathAndQuery, trace, body));
		}

		public ValueTask<bool> OnRejectedAsync(HttpResponseMessage response, ConnectionDefinition connection, CancellationToken cancellationToken) =>
			ValueTask.FromResult(false);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container creates it.")]
	private sealed class FailingSigner : IConnectionAuthenticator
	{
		public string Kind => "Failing";

		public ValueTask AuthenticateAsync(HttpRequestMessage request, ConnectionDefinition connection, CancellationToken cancellationToken) =>
			throw new FormatException("marker-value is not a header value");

		public ValueTask<bool> OnRejectedAsync(HttpResponseMessage response, ConnectionDefinition connection, CancellationToken cancellationToken) =>
			ValueTask.FromResult(false);
	}
}
