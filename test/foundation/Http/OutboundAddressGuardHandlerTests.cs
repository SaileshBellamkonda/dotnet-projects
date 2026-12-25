// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

namespace GoldBull.Http;

/// <summary>
/// Tests that the handler for a client of no factory refuses and does what a guarded client of the factory does. No test reaches another host: a name is
/// resolved by the test, or refused before it is resolved.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OutboundAddressGuardHandlerTests : IDisposable
{
	private readonly CancellationTokenSource _limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	// A request that gets through reaches a listener that never answers, so each test has a time limit of its own and fails instead of waiting.
	public OutboundAddressGuardHandlerTests() => _limit.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Ct => _limit.Token;

	public void Dispose() => _limit.Dispose();

	// With both opt-ins on the loopback address, only the name can refuse the last three: they resolve to a listener that would take the connection.
	[Theory]
	[InlineData("localhost", false)]
	[InlineData("LocalHost.", false)]
	[InlineData("127.0.0.1", false)]
	[InlineData("127.0.0.1.", false)]
	[InlineData("[::1]", false)]
	[InlineData("169.254.169.254", true)]
	[InlineData("169.254.169.254.", true)]
	[InlineData("metadata.google.internal", true)]
	[InlineData("metadata.goog.", true)]
	public async Task CreateHandler_WithABlockedTarget_SendsNothing(string host, bool allowLoopback)
	{
		using TcpListener listener = Listen();
		using HttpMessageHandler handler = Create(new OutboundAddressGuardOptions { AllowLoopback = allowLoopback }, "127.0.0.1");
		using HttpMessageInvoker client = new(handler);
		using HttpRequestMessage request = new(HttpMethod.Get, new Uri($"http://{host}:{Port(listener)}/"));

		_ = await Assert.ThrowsAsync<OutboundAddressBlockedException>(() => client.SendAsync(request, Ct));

		Assert.False(listener.Pending());
	}

	// The name says nothing here, so only the check of the connection can refuse it.
	[Fact]
	public async Task CreateHandler_WithANameThatResolvesToABlockedAddress_SendsNothing()
	{
		using TcpListener listener = Listen();
		using HttpMessageHandler handler = Create(new OutboundAddressGuardOptions(), "127.0.0.1");
		using HttpMessageInvoker client = new(handler);
		using HttpRequestMessage request = new(HttpMethod.Get, new Uri($"http://service.invalid:{Port(listener)}/"));

		_ = await Assert.ThrowsAsync<OutboundAddressBlockedException>(() => client.SendAsync(request, Ct));
		using HttpRequestMessage again = new(HttpMethod.Get, request.RequestUri);
		_ = Assert.Throws<OutboundAddressBlockedException>(() => client.Send(again, Ct));

		Assert.False(listener.Pending());
	}

	[Fact]
	public async Task CreateHandler_WithAPermittedName_ConnectsToTheResolvedAddressAndFollowsNoRedirect()
	{
		using TcpListener elsewhere = Listen();
		using LoopbackServer server = new(_ => LoopbackServer.Response("302 Found", $"Location: http://127.0.0.1:{Port(elsewhere)}/"));
		using HttpMessageHandler handler = Create(new OutboundAddressGuardOptions { AllowLoopback = true }, "127.0.0.1");
		using HttpMessageInvoker client = new(handler);
		using HttpRequestMessage request = new(HttpMethod.Get, new Uri($"http://service.invalid:{server.Port}/"));

		using HttpResponseMessage response = await client.SendAsync(request, Ct);

		Assert.Equal(HttpStatusCode.Found, response.StatusCode);
		Assert.Single(server.Requests);
		Assert.False(elsewhere.Pending());
	}

	[Fact]
	public async Task CreateHandler_AfterASetCookie_SendsNoCookie()
	{
		using LoopbackServer server = new(static _ => LoopbackServer.Response("200 OK", "Set-Cookie: session=Zq9Mark; Path=/"));
		using HttpMessageHandler handler = OutboundAddressGuard.CreateHandler(new OutboundAddressGuardOptions { AllowLoopback = true });
		using HttpMessageInvoker client = new(handler);

		for (int attempt = 0; attempt < 2; attempt++)
		{
			using HttpRequestMessage request = new(HttpMethod.Get, server.Address);
			using HttpResponseMessage response = await client.SendAsync(request, Ct);
		}

		Assert.Equal(2, server.Requests.Count);
		Assert.DoesNotContain(server.Requests, static request => request.Contains("Cookie", StringComparison.OrdinalIgnoreCase));
	}

	[Fact]
	public void CreateHandler_WithoutAProxy_UsesNoRedirectCookieOrProxy()
	{
		using HttpMessageHandler handler = OutboundAddressGuard.CreateHandler(new OutboundAddressGuardOptions());

		SocketsHttpHandler transport = Assert.IsType<SocketsHttpHandler>(Assert.IsAssignableFrom<DelegatingHandler>(handler).InnerHandler);

		Assert.False(transport.AllowAutoRedirect);
		Assert.False(transport.UseCookies);
		Assert.False(transport.UseProxy);
		Assert.NotNull(transport.ConnectCallback);
	}

	[Theory]
	[InlineData(HttpVersionPolicy.RequestVersionExact)]
	[InlineData(HttpVersionPolicy.RequestVersionOrHigher)]
	public async Task CreateHandler_ForARequestThatAsksForHttp3_SendsItWithout(HttpVersionPolicy policy)
	{
		using LoopbackServer server = new();
		using HttpMessageHandler handler = OutboundAddressGuard.CreateHandler(new OutboundAddressGuardOptions { AllowLoopback = true });
		using HttpMessageInvoker client = new(handler);
		using HttpRequestMessage request = new(HttpMethod.Get, server.Address) { Version = HttpVersion.Version30, VersionPolicy = policy };

		using HttpResponseMessage response = await client.SendAsync(request, Ct);

		Assert.True(request.Version.Major < 3);
		Assert.NotEqual(HttpVersionPolicy.RequestVersionOrHigher, request.VersionPolicy);
	}

	[Theory]
	[InlineData("http://proxy.invalid:8080", false)]
	[InlineData("socks5://proxy.invalid:1080", true)]
	public void CreateHandler_WithAProxyThatCannotBeGuarded_IsRefused(string proxy, bool enforces)
	{
		OutboundAddressGuardOptions options = new() { Proxy = new Uri(proxy), ProxyEnforcesAddressPolicy = enforces };

		ArgumentException exception = Assert.Throws<ArgumentException>(() => OutboundAddressGuard.CreateHandler(options));

		Assert.DoesNotContain("proxy.invalid", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task CreateHandler_WithAProxy_SendsThroughItAndStillRefusesABlockedLiteral()
	{
		using LoopbackServer proxy = new();
		using HttpMessageHandler handler = OutboundAddressGuard.CreateHandler(
			new OutboundAddressGuardOptions { Proxy = proxy.Address, ProxyEnforcesAddressPolicy = true });
		using HttpMessageInvoker client = new(handler);
		using HttpRequestMessage blocked = new(HttpMethod.Get, new Uri("http://169.254.169.254./"));
		using HttpRequestMessage named = new(HttpMethod.Get, new Uri("http://service.invalid/path"));

		_ = await Assert.ThrowsAsync<OutboundAddressBlockedException>(() => client.SendAsync(blocked, Ct));
		using HttpResponseMessage response = await client.SendAsync(named, Ct);

		Assert.StartsWith("GET http://service.invalid/path HTTP/1.1\r\n", Assert.Single(proxy.Requests), StringComparison.Ordinal);
	}

	[Fact]
	public async Task CreateHandler_WithAProxyAtAMetadataAddress_IsRefused()
	{
		using HttpMessageHandler handler = OutboundAddressGuard.CreateHandler(
			new OutboundAddressGuardOptions { Proxy = new Uri("http://169.254.169.254:8080"), ProxyEnforcesAddressPolicy = true });
		using HttpMessageInvoker client = new(handler);
		using HttpRequestMessage request = new(HttpMethod.Get, new Uri("http://service.invalid/"));

		_ = await Assert.ThrowsAsync<OutboundAddressBlockedException>(() => client.SendAsync(request, Ct));
	}

	// The public method with the resolution of the test.
	private static HttpMessageHandler Create(OutboundAddressGuardOptions options, string resolved) =>
		OutboundAddressGuard.CreateHandler(options, (_, _) => Task.FromResult<IPAddress[]>([IPAddress.Parse(resolved)]));

	private static TcpListener Listen()
	{
		TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		return listener;
	}

	private static int Port(TcpListener listener) => ((IPEndPoint)listener.LocalEndpoint).Port;
}
