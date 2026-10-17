// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ui.TestIdentityProvider;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// The shell host on a real server behind a proxy that strips the path prefix and says so in <c>X-Forwarded-Prefix</c>: its
/// pages and its API forwarder under the prefix, and what the host refuses.
/// </summary>
/// <remarks>
/// <para>
/// The host is the one of <see cref="PrefixProxyRig"/> with no <c>Ui:Proxy:PathBase</c> (the proxy supplies the prefix),
/// except where a case says it sets one. It runs on Kestrel because the in-memory test server has no raw request target, and
/// the forwarder builds its call from that.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The rig owns what it starts and the test disposes it.")]
public sealed class ProxyStripsPrefixTests
{
	private const string PUBLIC_HOST = PrefixProxyRig.PUBLIC_HOST;

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task APage_IsServedUnderThePrefix_WithTheBaseHrefAndTheForwardedAddress()
	{
		await using PrefixProxyRig rig = await StartAsync().ConfigureAwait(true);

		ProxyReply reply = await rig.SendAsync("GET", "/app001/prefix-probe").ConfigureAwait(true);

		Assert.Equal(200, reply.Status);
		Assert.Contains("<base href=\"/app001/\"", reply.Body, StringComparison.Ordinal);
		Assert.Contains("content=\"https://apps.example.com/app001/\"", reply.Body, StringComparison.Ordinal);
		// What the host was sent: the path without the prefix.
		Assert.Equal("/prefix-probe", Assert.Single(rig.HostRequests));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARequestOutsideThePrefix_IsNotServed_AndNeverReachesTheHost()
	{
		await using PrefixProxyRig rig = await StartAsync().ConfigureAwait(true);

		ProxyReply page = await rig.SendAsync("GET", "/prefix-probe").ConfigureAwait(true);
		ProxyReply asset = await rig.SendAsync("GET", "/prefix-probe.js").ConfigureAwait(true);
		ProxyReply lookAlike = await rig.SendAsync("GET", "/app0010/prefix-probe").ConfigureAwait(true);

		Assert.Equal(404, page.Status);
		Assert.Equal(404, asset.Status);
		Assert.Equal(404, lookAlike.Status);
		Assert.Empty(rig.HostRequests);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AStaticAsset_IsServedUnderThePrefix()
	{
		// The framework script (_framework/blazor.web.js) is not listed in the manifest of this test project, see the rig; the
		// asset that is listed goes the same way.
		await using PrefixProxyRig rig = await StartAsync().ConfigureAwait(true);

		ProxyReply reply = await rig.SendAsync("GET", "/app001/prefix-probe.js").ConfigureAwait(true);

		Assert.True(reply.Status == 200, reply.Body);
		Assert.Equal(PrefixProxyRig.ASSET_TEXT, reply.Body);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnUnknownAddress_ReExecutesTheNotFoundPage_WithA404_UnderThePrefix()
	{
		await using PrefixProxyRig rig = await StartAsync().ConfigureAwait(true);

		ProxyReply reply = await rig.SendAsync("GET", "/app001/nothing-here").ConfigureAwait(true);

		Assert.Equal(404, reply.Status);
		Assert.Contains("not-found page at /app001", reply.Body, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheCircuitNegotiation_SucceedsUnderThePrefix()
	{
		await using PrefixProxyRig rig = await StartAsync().ConfigureAwait(true);

		ProxyReply under = await rig.SendAsync("POST", "/app001/_blazor/negotiate?negotiateVersion=1").ConfigureAwait(true);
		ProxyReply outside = await rig.SendAsync("POST", "/_blazor/negotiate?negotiateVersion=1").ConfigureAwait(true);

		Assert.Equal(200, under.Status);
		Assert.Contains("availableTransports", under.Body, StringComparison.Ordinal);
		Assert.Equal(404, outside.Status);
	}

	[Theory]
	[InlineData("/app001/_api/orders/items/x", "/api/items/x")]
	[InlineData("/app001/_api/orders/items/x?a=1&b=%2F", "/api/items/x?a=1&b=%2F")]
	[InlineData("/app001/_api/orders/items/a%252Fb?x=1", "/api/items/a%252Fb?x=1")]
	[InlineData("/app001/_api/orders/items/a%2541b", "/api/items/a%2541b")]
	[InlineData("/app001/_API/Orders/items/x", "/api/items/x")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheApiForwarder_ReachesTheApiWithThePathAsWritten_ThoughTheProxyStrippedThePrefix(string target, string expectedUpstream)
	{
		ArgumentNullException.ThrowIfNull(target);
		ArgumentNullException.ThrowIfNull(expectedUpstream);

		// A strip the forwarder did not know of answered 400 here: it looked for the path base at the start of the raw target.
		await using PrefixProxyRig rig = await StartAsync().ConfigureAwait(true);

		ProxyReply reply = await rig.SendAsync("GET", target, forwarderHeader: true).ConfigureAwait(true);

		Assert.True(reply.Status == 200, $"{reply.Status} {reply.Body}");
		Assert.Equal(expectedUpstream, Assert.Single(rig.Upstream.Requests).Target);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheApiForwarder_RefusesACallWithoutItsHeaderAndAnUnknownApiAndOneOutsideThePrefix()
	{
		await using PrefixProxyRig rig = await StartAsync().ConfigureAwait(true);

		ProxyReply withoutHeader = await rig.SendAsync("GET", "/app001/_api/orders/items/x", forwarderHeader: false).ConfigureAwait(true);
		ProxyReply unknown = await rig.SendAsync("GET", "/app001/_api/missing/items/x", forwarderHeader: true).ConfigureAwait(true);
		ProxyReply outside = await rig.SendAsync("GET", "/_api/orders/items/x", forwarderHeader: true).ConfigureAwait(true);

		Assert.Equal(403, withoutHeader.Status);
		Assert.Equal(404, unknown.Status);
		Assert.Equal(404, outside.Status);
		Assert.Empty(rig.Upstream.Requests);
	}

	[Theory]
	[InlineData("/app001/../_api/orders/items/x")]
	[InlineData("/app002/../_api/orders/items/x")]
	[InlineData("/other/../_api/orders/items/x")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARawTargetThatMatchesNeitherTheStrippedNorTheKeptForm_IsRefused(string target)
	{
		ArgumentNullException.ThrowIfNull(target);

		// Sent to the host itself with the header a proxy would add: the server normalizes the path to the forwarder's own address
		// while the raw target says something else, which the forwarder must not guess at.
		await using PrefixProxyRig rig = await StartAsync().ConfigureAwait(true);
		(string, string)[] headers = [(UiHostEndpoints.ANTI_FORGERY_HEADER_NAME, UiHostEndpoints.ANTI_FORGERY_HEADER_VALUE), ("X-Forwarded-Prefix", "/app001")];

		ProxyReply control = await rig.SendToHostAsync("/_api/orders/items/x", headers).ConfigureAwait(true);
		ProxyReply refused = await rig.SendToHostAsync(target, headers).ConfigureAwait(true);

		Assert.Equal(200, control.Status);
		Assert.Equal(400, refused.Status);
		Assert.Single(rig.Upstream.Requests);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AForgedPrefixHeaderOfAnUntrustedSender_IsNotApplied()
	{
		// The proxy is on loopback, which this host is told not to trust, so what it says is not believed: no path base, no https.
		await using PrefixProxyRig rig = await StartAsync(trustLoopback: false).ConfigureAwait(true);

		ProxySeen throughTheProxy = (await rig.SendAsync("GET", "/app001/seen").ConfigureAwait(true)).Json<ProxySeen>();
		ProxySeen direct = (await rig.SendToHostAsync("/seen", ("X-Forwarded-Prefix", "/evil"), ("X-Forwarded-Proto", "https"), ("X-Forwarded-Host", "evil.test")).ConfigureAwait(true)).Json<ProxySeen>();

		Assert.Equal(string.Empty, throughTheProxy.PathBase);
		Assert.Equal("/seen", throughTheProxy.Path);
		Assert.Equal("http", throughTheProxy.Scheme);
		Assert.NotEqual(PUBLIC_HOST, throughTheProxy.Host);
		Assert.Equal(string.Empty, throughTheProxy.RecordedPrefix);
		Assert.Equal(new ProxySeen(string.Empty, "/seen", "http", new Uri(rig.HostAddress, "/").Authority, string.Empty), direct);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AForgedPrefixHeaderAClientSends_IsReplacedByTheProxysOwn()
	{
		await using PrefixProxyRig rig = await StartAsync().ConfigureAwait(true);

		(string, string)[] forged = [("X-Forwarded-Prefix", "/evil"), ("X-Forwarded-Proto", "http"), ("X-Forwarded-Host", "evil.test")];
		ProxySeen seen = (await rig.SendAsync("GET", "/app001/seen/deep", extraHeaders: forged).ConfigureAwait(true)).Json<ProxySeen>();

		Assert.Equal(new ProxySeen("/app001", "/seen/deep", "https", PUBLIC_HOST, "/app001"), seen);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AConfiguredPrefixWithAStrippingProxyThatSendsTheSame_IsTakenOnce()
	{
		await using PrefixProxyRig rig = await PrefixProxyRig.StartAsync(FrontProxyMode.StripPrefix, configuredPathBase: PrefixProxyRig.PREFIX).ConfigureAwait(true);

		ProxySeen seen = (await rig.SendAsync("GET", "/app001/seen/deep?q=1").ConfigureAwait(true)).Json<ProxySeen>();
		ProxyReply page = await rig.SendAsync("GET", "/app001/prefix-probe").ConfigureAwait(true);
		ProxyReply forwarded = await rig.SendAsync("GET", "/app001/_api/orders/items/a%252Fb", forwarderHeader: true).ConfigureAwait(true);

		// The proxy stripped the prefix and said so; the host's configuration names it too. The path base is it once.
		Assert.Equal(new ProxySeen("/app001", "/seen/deep", "https", PUBLIC_HOST, "/app001"), seen);
		Assert.Contains("<base href=\"/app001/\"", page.Body, StringComparison.Ordinal);
		Assert.Equal(200, forwarded.Status);
		Assert.Equal("/api/items/a%252Fb", Assert.Single(rig.Upstream.Requests).Target);
	}

	private static Task<PrefixProxyRig> StartAsync(bool trustLoopback = true)
		=> PrefixProxyRig.StartAsync(FrontProxyMode.StripPrefix, trustLoopback: trustLoopback, configuredPathBase: null);
}
