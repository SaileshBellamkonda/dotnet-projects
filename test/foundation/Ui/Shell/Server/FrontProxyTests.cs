// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.Ui.TestIdentityProvider;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// The shared front proxy of the tests: what an upstream behind it sees when it keeps or strips a prefix, and that a header
/// a client forges is not passed on.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The proxy and the echo upstream are disposed by the test.")]
public sealed class FrontProxyTests
{
	private const string PREFIX = "/app001";
	private const string PUBLIC_HOST = "apps.example.com";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task KeepingThePrefix_TheUpstreamSeesTheFullPathAndTheForwardedHeaders()
	{
		await using EchoUpstream upstream = await EchoUpstream.StartAsync().ConfigureAwait(true);
		await using FrontProxy proxy = await FrontProxy.StartAsync(upstream.Address, PREFIX, FrontProxyMode.KeepPrefix, PUBLIC_HOST, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		HttpStatusCode status = await GetAsync(proxy, "/app001/orders/x?y=1&z=%2F").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, status);
		(string target, Dictionary<string, string> headers) = Assert.Single(upstream.Requests);
		Assert.Equal("/app001/orders/x?y=1&z=%2F", target);
		Assert.Equal("https", headers["X-Forwarded-Proto"]);
		Assert.Equal(PUBLIC_HOST, headers["X-Forwarded-Host"]);
		Assert.Equal("127.0.0.1", headers["X-Forwarded-For"]);
		Assert.False(headers.ContainsKey("X-Forwarded-Prefix"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task StrippingThePrefix_TheUpstreamSeesThePathWithoutItAndThePrefixHeader()
	{
		await using EchoUpstream upstream = await EchoUpstream.StartAsync().ConfigureAwait(true);
		await using FrontProxy proxy = await FrontProxy.StartAsync(upstream.Address, PREFIX, FrontProxyMode.StripPrefix, PUBLIC_HOST, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		HttpStatusCode status = await GetAsync(proxy, "/app001/orders/x?y=1&z=%2F").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, status);
		(string target, Dictionary<string, string> headers) = Assert.Single(upstream.Requests);
		Assert.Equal("/orders/x?y=1&z=%2F", target);
		Assert.Equal("https", headers["X-Forwarded-Proto"]);
		Assert.Equal(PUBLIC_HOST, headers["X-Forwarded-Host"]);
		Assert.Equal(PREFIX, headers["X-Forwarded-Prefix"]);
	}

	[Theory]
	[InlineData(FrontProxyMode.KeepPrefix, "/app001/items/a%252Fb", "/app001/items/a%252Fb")]
	[InlineData(FrontProxyMode.StripPrefix, "/app001/items/a%252Fb", "/items/a%252Fb")]
	[InlineData(FrontProxyMode.KeepPrefix, "/app001", "/app001")]
	[InlineData(FrontProxyMode.StripPrefix, "/app001", "/")]
	[InlineData(FrontProxyMode.KeepPrefix, "/APP001/x", "/APP001/x")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheRawTargetBelowThePrefix_ReachesTheUpstreamAsWritten(FrontProxyMode mode, string path, string expected)
	{
		ArgumentNullException.ThrowIfNull(path);
		ArgumentNullException.ThrowIfNull(expected);

		await using EchoUpstream upstream = await EchoUpstream.StartAsync().ConfigureAwait(true);
		await using FrontProxy proxy = await FrontProxy.StartAsync(upstream.Address, PREFIX, mode, PUBLIC_HOST, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		HttpStatusCode status = await GetAsync(proxy, path).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, status);
		Assert.Equal(expected, Assert.Single(upstream.Requests).Target);
	}

	[Theory]
	[InlineData(FrontProxyMode.KeepPrefix, "/app001/items/a%2Fb", "/app001/items/a%252Fb")]
	[InlineData(FrontProxyMode.StripPrefix, "/app001/items/a%2Fb", "/items/a%252Fb")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnEncodedSlash_IsEncodedOnceMoreByYarp(FrontProxyMode mode, string path, string expected)
	{
		ArgumentNullException.ThrowIfNull(path);
		ArgumentNullException.ThrowIfNull(expected);

		// A limit of YARP, not of the helper: it rebuilds the path from the one Kestrel decoded, which keeps %2F as text, so the
		// % is escaped again. A test that needs an encoded slash to reach an upstream as one cannot send it through this proxy;
		// %252F, the literal text, does arrive as written (above).
		await using EchoUpstream upstream = await EchoUpstream.StartAsync().ConfigureAwait(true);
		await using FrontProxy proxy = await FrontProxy.StartAsync(upstream.Address, PREFIX, mode, PUBLIC_HOST, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		await GetAsync(proxy, path).ConfigureAwait(true);

		Assert.Equal(expected, Assert.Single(upstream.Requests).Target);
	}

	[Theory]
	[InlineData(FrontProxyMode.KeepPrefix, "/other/x")]
	[InlineData(FrontProxyMode.StripPrefix, "/other/x")]
	[InlineData(FrontProxyMode.KeepPrefix, "/app0010/x")]
	[InlineData(FrontProxyMode.StripPrefix, "/app0010/x")]
	[InlineData(FrontProxyMode.StripPrefix, "/")]
	[InlineData(FrontProxyMode.StripPrefix, "/orders/x")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARequestOutsideThePrefix_IsNotForwarded(FrontProxyMode mode, string path)
	{
		ArgumentNullException.ThrowIfNull(path);

		await using EchoUpstream upstream = await EchoUpstream.StartAsync().ConfigureAwait(true);
		await using FrontProxy proxy = await FrontProxy.StartAsync(upstream.Address, PREFIX, mode, PUBLIC_HOST, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		HttpStatusCode status = await GetAsync(proxy, path).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, status);
		Assert.Empty(upstream.Requests);
	}

	[Theory]
	[InlineData(FrontProxyMode.KeepPrefix)]
	[InlineData(FrontProxyMode.StripPrefix)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AForwardedHeaderAClientSends_IsReplacedByTheProxysOwn(FrontProxyMode mode)
	{
		await using EchoUpstream upstream = await EchoUpstream.StartAsync().ConfigureAwait(true);
		await using FrontProxy proxy = await FrontProxy.StartAsync(upstream.Address, PREFIX, mode, PUBLIC_HOST, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);
		using HttpClient client = new();
		using HttpRequestMessage request = new(HttpMethod.Get, new Uri(proxy.BaseAddress, "app001/x"));
		request.Headers.Add("X-Forwarded-Proto", "http");
		request.Headers.Add("X-Forwarded-Host", "evil.test");
		request.Headers.Add("X-Forwarded-For", "10.9.9.9");
		request.Headers.Add("X-Forwarded-Prefix", "/evil");
		request.Headers.Add("Forwarded", "for=10.9.9.9;proto=http;host=evil.test");

		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Dictionary<string, string> headers = Assert.Single(upstream.Requests).Headers;
		Assert.Equal("https", headers["X-Forwarded-Proto"]);
		Assert.Equal(PUBLIC_HOST, headers["X-Forwarded-Host"]);
		Assert.Equal("127.0.0.1", headers["X-Forwarded-For"]);
		Assert.Equal(mode == FrontProxyMode.StripPrefix ? PREFIX : null, headers.GetValueOrDefault("X-Forwarded-Prefix"));
		Assert.DoesNotContain("evil", string.Join(' ', headers.Values), StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AProxyThatKeepsThePrefixCanAlsoSendTheHeader()
	{
		await using EchoUpstream upstream = await EchoUpstream.StartAsync().ConfigureAwait(true);
		await using FrontProxy proxy = await FrontProxy.StartAsync(upstream.Address, PREFIX, FrontProxyMode.KeepPrefix, PUBLIC_HOST, sendPrefixHeader: true, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		await GetAsync(proxy, "/app001/x").ConfigureAwait(true);

		(string target, Dictionary<string, string> headers) = Assert.Single(upstream.Requests);
		Assert.Equal("/app001/x", target);
		Assert.Equal(PREFIX, headers["X-Forwarded-Prefix"]);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheProxyAnswersOnALoopbackAddressOfItsOwn()
	{
		await using EchoUpstream upstream = await EchoUpstream.StartAsync().ConfigureAwait(true);
		await using FrontProxy proxy = await FrontProxy.StartAsync(upstream.Address, PREFIX, FrontProxyMode.KeepPrefix, PUBLIC_HOST, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal("127.0.0.1", proxy.BaseAddress.Host);
		Assert.NotEqual(0, proxy.BaseAddress.Port);
		Assert.NotEqual(upstream.Address.Port, proxy.BaseAddress.Port);
	}

	[Theory]
	[InlineData(FrontProxyMode.KeepPrefix, false, "/app001/x", null)]
	[InlineData(FrontProxyMode.KeepPrefix, true, "/app001/x", "/outer, /app001")]
	[InlineData(FrontProxyMode.StripPrefix, true, "/x", "/outer, /app001")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AChainedProxy_PassesOnWhatTheProxyBeforeItSaid_AndAddsItsOwnPrefix(FrontProxyMode innerMode, bool innerSends, string expectedTarget, string? expectedPrefixHeader)
	{
		ArgumentNullException.ThrowIfNull(expectedTarget);

		await using EchoUpstream upstream = await EchoUpstream.StartAsync().ConfigureAwait(true);
		await using FrontProxy inner = await FrontProxy.StartAsync(upstream.Address, PREFIX, innerMode, PUBLIC_HOST, innerSends, chained: true, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);
		await using FrontProxy outer = await FrontProxy.StartAsync(inner.BaseAddress, "/outer", FrontProxyMode.StripPrefix, "outer.example.com", cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);

		HttpStatusCode status = await GetAsync(outer, "/outer/app001/x").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, status);
		(string target, Dictionary<string, string> headers) = Assert.Single(upstream.Requests);
		Assert.Equal(expectedTarget, target);
		// What the outer proxy said is what arrives: the inner one does not replace it.
		Assert.Equal("https", headers["X-Forwarded-Proto"]);
		Assert.Equal("outer.example.com", headers["X-Forwarded-Host"]);
		Assert.Equal(expectedPrefixHeader ?? "/outer", headers["X-Forwarded-Prefix"]);
		Assert.Equal("127.0.0.1, 127.0.0.1", headers["X-Forwarded-For"]);
	}

	private static async Task<HttpStatusCode> GetAsync(FrontProxy proxy, string pathAndQuery)
	{
		using HttpClient client = new();
		using HttpResponseMessage response = await client.GetAsync(new Uri(proxy.BaseAddress, pathAndQuery), TestContext.Current.CancellationToken).ConfigureAwait(true);

		return response.StatusCode;
	}

	/// <summary>An upstream that answers every request and records the raw target and the headers it was given.</summary>
	private sealed class EchoUpstream : IAsyncDisposable
	{
		private readonly WebApplication _app;

		private EchoUpstream(WebApplication app) => _app = app;

		public Uri Address { get; private set; } = new("http://127.0.0.1/");

		public ConcurrentQueue<(string Target, Dictionary<string, string> Headers)> Requests { get; } = new();

		public static async Task<EchoUpstream> StartAsync()
		{
			WebApplicationBuilder builder = WebApplication.CreateBuilder();
			builder.WebHost.UseUrls("http://127.0.0.1:0");
			builder.Logging.ClearProviders();
			WebApplication app = builder.Build();
			EchoUpstream upstream = new(app);

			app.Run(context =>
			{
				upstream.Requests.Enqueue((
					context.Features.Get<IHttpRequestFeature>()!.RawTarget,
					context.Request.Headers.ToDictionary(static header => header.Key, static header => header.Value.ToString(), StringComparer.OrdinalIgnoreCase)));

				return context.Response.WriteAsync("echo", context.RequestAborted);
			});
			await app.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
			upstream.Address = new Uri(app.Urls.First());

			return upstream;
		}

		public ValueTask DisposeAsync() => _app.DisposeAsync();
	}
}
