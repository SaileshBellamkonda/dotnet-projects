// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

namespace GoldBull.Http;

// A guarded client of the factory against servers on the loopback address. No test reaches another host: a name is resolved by the test, and a name under
// ".invalid" exists nowhere.
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OutboundAddressGuardClientTests : IDisposable
{
	private readonly List<ServiceProvider> _providers = [];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	public void Dispose()
	{
		foreach (ServiceProvider provider in _providers)
		{
			provider.Dispose();
		}
	}

	// A connection that was made waits in the backlog of a listener that accepts nothing, so none pending means that nothing was sent.
	[Theory]
	[InlineData("127.0.0.1")]
	[InlineData("localhost")]
	[InlineData("2130706433")]
	public async Task Send_ToTheHostItselfWithoutTheOptIn_IsRefusedBeforeAConnection(string host)
	{
		using TcpListener listener = Listen();
		using HttpClient client = Client(new OutboundAddressGuardOptions { AllowPrivate = true });

		await Assert.ThrowsAsync<OutboundAddressBlockedException>(() => client.GetAsync(new Uri($"http://{host}:{Port(listener)}/"), Ct));

		Assert.False(listener.Pending());
	}

	[Theory]
	[InlineData("127.0.0.1")]
	[InlineData("localhost")]
	public async Task Send_ToTheHostItselfWithTheOptIn_Arrives(string host)
	{
		using LoopbackServer server = new();
		using HttpClient client = Client(new OutboundAddressGuardOptions { AllowLoopback = true }, static (_, _) => Task.FromResult(new[] { IPAddress.Loopback }));

		using HttpResponseMessage response = await client.GetAsync(new Uri($"http://{host}:{server.Port}/"), Ct);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	// The name is not in the request as an address, so only the check of the resolved addresses can refuse it.
	[Theory]
	[InlineData("127.0.0.1")]
	[InlineData("127.0.0.1", "169.254.169.254")]
	[InlineData("10.0.0.1")]
	[InlineData("::ffff:127.0.0.1")]
	[InlineData("8.8.8.8", "127.0.0.1")]
	public async Task Send_ToANameWithABlockedAddress_IsRefusedBeforeAConnection(params string[] addresses)
	{
		using TcpListener listener = Listen();
		using HttpClient client = Client(new OutboundAddressGuardOptions(), Resolves(addresses));

		OutboundAddressBlockedException exception =
			await Assert.ThrowsAsync<OutboundAddressBlockedException>(() => client.GetAsync(new Uri($"http://service.invalid:{Port(listener)}/"), Ct));

		Assert.False(listener.Pending());
		Assert.DoesNotContain("service.invalid", exception.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("127.0.0.1", exception.ToString(), StringComparison.Ordinal);
		Assert.Null(exception.InnerException);
	}

	// The name exists nowhere, so a second lookup could not reach the server.
	[Fact]
	public async Task Send_ToAName_ConnectsToTheAddressThatWasChecked()
	{
		using LoopbackServer server = new();
		int lookups = 0;
		using HttpClient client = Client(
			new OutboundAddressGuardOptions { AllowLoopback = true },
			(_, _) =>
			{
				lookups++;
				return Task.FromResult(new[] { IPAddress.Loopback });
			});

		using HttpResponseMessage response = await client.GetAsync(new Uri($"http://service.invalid:{server.Port}/"), Ct);

		Assert.Equal((HttpStatusCode.OK, 1), (response.StatusCode, lookups));
		Assert.Contains($"Host: service.invalid:{server.Port}\r\n", Assert.Single(server.Requests), StringComparison.Ordinal);
	}

	[Fact]
	public async Task Send_ToTheIPv6LoopbackLiteralWithAllowLoopback_IsAdmitted()
	{
		using LoopbackServer server = new(address: IPAddress.IPv6Loopback);
		using HttpClient client = Client(new OutboundAddressGuardOptions { AllowLoopback = true });

		using HttpResponseMessage response = await client.GetAsync(server.Address, Ct);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.Equal("[::1]", server.Address.Host);
		Assert.Single(server.Requests);
	}

	[Fact]
	public async Task Send_AnsweredWithARedirect_IsNotFollowed()
	{
		using TcpListener elsewhere = Listen();
		using LoopbackServer server = new(_ => LoopbackServer.Response("302 Found", $"Location: http://127.0.0.1:{Port(elsewhere)}/"));
		using HttpClient client = Client(new OutboundAddressGuardOptions { AllowLoopback = true });

		using HttpResponseMessage response = await client.GetAsync(server.Address, Ct);

		Assert.Equal(HttpStatusCode.Found, response.StatusCode);
		Assert.False(elsewhere.Pending());
	}

	[Fact]
	public async Task Send_AfterASetCookie_SendsNoCookie()
	{
		using LoopbackServer server = new(static _ => LoopbackServer.Response("200 OK", "Set-Cookie: session=Zq9Mark; Path=/"));
		using HttpClient client = Client(new OutboundAddressGuardOptions { AllowLoopback = true });

		(await client.GetAsync(server.Address, Ct)).Dispose();
		(await client.GetAsync(server.Address, Ct)).Dispose();

		Assert.Equal(2, server.Requests.Count);
		Assert.DoesNotContain(server.Requests, static request => request.Contains("Cookie", StringComparison.OrdinalIgnoreCase));
	}

	[Fact]
	public void CreateClient_OfAGuardedClient_UsesNoRedirectCookieOrProxy()
	{
		SocketsHttpHandler? primary = null;

		using HttpClient client = Client(
			new OutboundAddressGuardOptions(),
			configure: builder => builder.ConfigurePrimaryHttpMessageHandler((handler, _) => primary = (SocketsHttpHandler)handler));

		Assert.NotNull(primary);
		Assert.Equal((false, false, false), (primary.AllowAutoRedirect, primary.UseCookies, primary.UseProxy));
		Assert.NotNull(primary.ConnectCallback);
	}

	// Configurations that come after the guard and take its handler or one of its settings away.
	[Theory]
	[InlineData("replaced")]
	[InlineData("callback")]
	[InlineData("redirect")]
	[InlineData("cookies")]
	[InlineData("proxy")]
	public void CreateClient_WhoseGuardedHandlerWasReplacedOrChanged_Fails(string change)
	{
		void Change(IHttpClientBuilder builder) => _ = change == "replaced"
			? builder.ConfigurePrimaryHttpMessageHandler(static () => new SocketsHttpHandler())
			: builder.ConfigurePrimaryHttpMessageHandler((handler, _) =>
			{
				SocketsHttpHandler sockets = (SocketsHttpHandler)handler;
				sockets.ConnectCallback = change == "callback" ? null : sockets.ConnectCallback;
				sockets.AllowAutoRedirect = change == "redirect";
				sockets.UseCookies = change == "cookies";
				sockets.UseProxy = change == "proxy";
			});

		_ = Assert.Throws<InvalidOperationException>(() => Client(new OutboundAddressGuardOptions(), configure: Change));
	}

	// A guard for every client and one for this client: the handler of the later one is in use, with its rules.
	[Fact]
	public async Task Send_WithAGuardForAllClientsAndOneForTheClient_UsesTheRulesOfTheClient()
	{
		using LoopbackServer server = new();
		ServiceCollection services = new();
		services.ConfigureHttpClientDefaults(static builder => builder.AddOutboundAddressGuard(new OutboundAddressGuardOptions()));
		services.AddHttpClient("guarded").AddOutboundAddressGuard(new OutboundAddressGuardOptions { AllowLoopback = true });
		using HttpClient client = Create(services);

		using HttpResponseMessage response = await client.GetAsync(server.Address, Ct);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	[Theory]
	[InlineData("169.254.169.254")]
	[InlineData("100.100.100.200")]
	[InlineData("[fd00:ec2::254]")]
	[InlineData("metadata.google.internal")]
	public async Task Send_ToAMetadataService_IsRefusedWithBothOptIns(string host)
	{
		using HttpClient client = Client(new OutboundAddressGuardOptions { AllowPrivate = true, AllowLoopback = true }, Resolves("8.8.8.8"));

		await Assert.ThrowsAsync<OutboundAddressBlockedException>(() => client.GetAsync(new Uri($"http://{host}/"), Ct));
	}

	// The synchronous way through the handlers is checked too.
	[Fact]
	public void SendSynchronously_ToABlockedAddress_IsRefused()
	{
		using TcpListener listener = Listen();
		using HttpClient client = Client(new OutboundAddressGuardOptions());
		using HttpRequestMessage request = new(HttpMethod.Get, $"http://127.0.0.1:{Port(listener)}/");

		_ = Assert.Throws<OutboundAddressBlockedException>(() => client.Send(request, Ct));
		Assert.False(listener.Pending());
	}

	// The callback resolves names asynchronously, which the handler waits for on a synchronous send.
	[Fact]
	public void SendSynchronously_ToANameWithABlockedAddress_IsRefused()
	{
		using TcpListener listener = Listen();
		using HttpClient client = Client(
			new OutboundAddressGuardOptions(),
			static async (_, cancellationToken) =>
			{
				await Task.Yield();
				cancellationToken.ThrowIfCancellationRequested();
				return [IPAddress.Loopback];
			});
		using HttpRequestMessage request = new(HttpMethod.Get, $"http://service.invalid:{Port(listener)}/");

		_ = Assert.Throws<OutboundAddressBlockedException>(() => client.Send(request, Ct));
		Assert.False(listener.Pending());
	}

	// The name is resolved by .NET here, so the way without a resolver of the test is taken too.
	[Fact]
	public void SendSynchronously_ToAPermittedName_Arrives()
	{
		using LoopbackServer server = new();
		using HttpClient client = Client(new OutboundAddressGuardOptions { AllowLoopback = true });
		using HttpRequestMessage request = new(HttpMethod.Get, $"http://localhost:{server.Port}/");

		using HttpResponseMessage response = client.Send(request, Ct);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	[Theory]
	[InlineData(3, HttpVersionPolicy.RequestVersionExact)]
	[InlineData(3, HttpVersionPolicy.RequestVersionOrLower)]
	[InlineData(1, HttpVersionPolicy.RequestVersionOrHigher)]
	public async Task Send_ThatAsksForHttp3_IsSentWithoutIt(int major, HttpVersionPolicy policy)
	{
		using LoopbackServer server = new();
		using HttpClient client = Client(new OutboundAddressGuardOptions { AllowLoopback = true });
		using HttpRequestMessage request = new(HttpMethod.Get, server.Address)
		{
			Version = major == 3 ? HttpVersion.Version30 : HttpVersion.Version11,
			VersionPolicy = policy,
		};

		using HttpResponseMessage response = await client.SendAsync(request, Ct);

		Assert.True(request.Version.Major < 3);
		Assert.NotEqual(HttpVersionPolicy.RequestVersionOrHigher, request.VersionPolicy);
	}

	[Theory]
	[InlineData("http://proxy.invalid:8080", false)]
	[InlineData("socks5://proxy.invalid:1080", true)]
	[InlineData("socks4://proxy.invalid:1080", true)]
	public void AddOutboundAddressGuard_WithAProxyThatCannotBeGuarded_IsRefused(string proxy, bool enforces)
	{
		ServiceCollection services = new();
		OutboundAddressGuardOptions options = new() { Proxy = new Uri(proxy), ProxyEnforcesAddressPolicy = enforces };

		ArgumentException exception = Assert.Throws<ArgumentException>(() => services.AddHttpClient("guarded").AddOutboundAddressGuard(options));

		Assert.DoesNotContain("proxy.invalid", exception.Message, StringComparison.Ordinal);
	}

	// A request for the host itself that went past the proxy would connect directly, outside the rules of the proxy.
	[Theory]
	[InlineData("127.0.0.1")]
	[InlineData("localhost")]
	[InlineData("[::1]")]
	public async Task Send_ThroughAProxyForTheHostItself_GoesThroughTheProxy(string host)
	{
		using TcpListener direct = Listen();
		using LoopbackServer proxy = new();
		using HttpClient client = Client(Through(proxy.Address, allowLoopback: true));

		using HttpResponseMessage response = await client.GetAsync(new Uri($"http://{host}:{Port(direct)}/path"), Ct);

		Assert.StartsWith($"GET http://{host}:{Port(direct)}/path HTTP/1.1\r\n", Assert.Single(proxy.Requests), StringComparison.Ordinal);
		Assert.False(direct.Pending());
	}

	// The proxy stands on the loopback address while the targets may not: the two are judged apart.
	[Theory]
	[InlineData("http://127.0.0.1/")]
	[InlineData("http://10.0.0.1/")]
	[InlineData("http://169.254.169.254/")]
	[InlineData("http://2130706433/")]
	[InlineData("http://[::1]/")]
	[InlineData("http://[fd00:ec2::254]/")]
	[InlineData("http://[::ffff:169.254.169.254]/")]
	[InlineData("http://localhost/")]
	[InlineData("http://LocalHost./")]
	[InlineData("http://api.localhost/")]
	[InlineData("http://metadata.google.internal/")]
	[InlineData("http://metadata.goog./")]
	[InlineData("https://169.254.169.254/")]
	[InlineData("http://169.254.169.254./")]
	[InlineData("http://127.0.0.1./")]
	[InlineData("http://2130706433./")]
	[InlineData("http://169.254.169.254\u3002/")]
	public async Task Send_ThroughAProxyToABlockedTarget_IsRefusedBeforeAnythingIsSent(string target)
	{
		using TcpListener proxy = Listen();
		using HttpClient client = Client(Through(new Uri($"http://127.0.0.1:{Port(proxy)}")));

		await Assert.ThrowsAsync<OutboundAddressBlockedException>(() => client.GetAsync(new Uri(target), Ct));

		Assert.False(proxy.Pending());
	}

	// The name of the target is the proxy's to resolve; the name of the proxy is resolved and checked here.
	[Theory]
	[InlineData("127.0.0.1")]
	[InlineData("proxy.invalid")]
	public async Task Send_ThroughAProxy_GivesTheProxyTheNameOfTheTarget(string proxyHost)
	{
		using LoopbackServer proxy = new();
		using HttpClient client = Client(Through(new Uri($"http://{proxyHost}:{proxy.Port}")), Resolves("127.0.0.1"));

		using HttpResponseMessage response = await client.GetAsync(new Uri("http://service.invalid/path"), Ct);

		Assert.StartsWith("GET http://service.invalid/path HTTP/1.1\r\n", Assert.Single(proxy.Requests), StringComparison.Ordinal);
	}

	// An https proxy is reached with TLS: the first byte it gets is that of a handshake.
	[Fact]
	public async Task Send_ThroughAnHttpsProxy_ConnectsToTheProxyWithTls()
	{
		using TcpListener proxy = Listen();
		using HttpClient client = Client(Through(new Uri($"https://127.0.0.1:{Port(proxy)}")));

		Task<HttpResponseMessage> sending = client.GetAsync(new Uri("http://service.invalid/"), Ct);
		byte[] first = new byte[1];
		using (TcpClient connection = await proxy.AcceptTcpClientAsync(Ct))
		{
			await connection.GetStream().ReadExactlyAsync(first, Ct);
		}

		_ = await Assert.ThrowsAsync<HttpRequestException>(() => sending);
		Assert.Equal(0x16, first[0]);
	}

	[Theory]
	[InlineData("169.254.169.254", "8.8.8.8")]
	[InlineData("[fe80::1]", "8.8.8.8")]
	[InlineData("proxy.invalid", "100.100.100.200")]
	[InlineData("proxy.invalid", "169.254.0.1")]
	public async Task Send_ThroughAProxyAtALinkLocalOrMetadataAddress_IsRefused(string proxyHost, string resolved)
	{
		using HttpClient client = Client(Through(new Uri($"http://{proxyHost}:8080")), Resolves(resolved));

		await Assert.ThrowsAsync<OutboundAddressBlockedException>(() => client.GetAsync(new Uri("http://service.invalid/"), Ct));
	}

	[Fact]
	public async Task Send_ThroughAProxyThatAsksForCredentials_SendsThoseOfTheOptions()
	{
		using LoopbackServer proxy = new(static request => request.Contains("Proxy-Authorization: Basic dTpw\r\n", StringComparison.Ordinal)
			? LoopbackServer.Response("200 OK")
			: LoopbackServer.Response("407 Proxy Authentication Required", "Proxy-Authenticate: Basic realm=\"test\""));
		using HttpClient client = Client(Through(proxy.Address, credentials: new NetworkCredential("u", "p")));

		using HttpResponseMessage response = await client.GetAsync(new Uri("http://service.invalid/"), Ct);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
	}

	private static TcpListener Listen()
	{
		TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		return listener;
	}

	private static int Port(TcpListener listener) => ((IPEndPoint)listener.LocalEndpoint).Port;

	private static Func<string, CancellationToken, Task<IPAddress[]>> Resolves(params string[] addresses) =>
		(_, _) => Task.FromResult(addresses.Select(IPAddress.Parse).ToArray());

	private static OutboundAddressGuardOptions Through(Uri proxy, bool allowLoopback = false, ICredentials? credentials = null) =>
		new() { Proxy = proxy, ProxyEnforcesAddressPolicy = true, AllowLoopback = allowLoopback, ProxyCredentials = credentials };

	private HttpClient Client(
		OutboundAddressGuardOptions options,
		Func<string, CancellationToken, Task<IPAddress[]>>? resolve = null,
		Action<IHttpClientBuilder>? configure = null)
	{
		ServiceCollection services = new();
		IHttpClientBuilder builder = services.AddHttpClient("guarded");
		_ = resolve is null ? builder.AddOutboundAddressGuard(options) : builder.AddOutboundAddressGuard(options, resolve);
		configure?.Invoke(builder);
		return Create(services);
	}

	private HttpClient Create(ServiceCollection services)
	{
		ServiceProvider provider = services.BuildServiceProvider();
		_providers.Add(provider);
		HttpClient client = provider.GetRequiredService<IHttpClientFactory>().CreateClient("guarded");
		client.Timeout = TimeSpan.FromSeconds(10);
		return client;
	}
}
