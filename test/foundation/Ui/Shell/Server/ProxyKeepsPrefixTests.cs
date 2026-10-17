// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ui.TestIdentityProvider;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// The shell host on a real server behind a proxy that keeps the path prefix: its pages, its API forwarder and its sign-in
/// under the prefix, and the prefix once, also when the proxy sends it in <c>X-Forwarded-Prefix</c> as well.
/// </summary>
/// <remarks>
/// <para>
/// Every case runs twice: the proxy that only keeps the prefix, and the proxy that keeps it and also sends the header (the
/// doubled case, where the path base is supplied by the header, by the configuration and by the path at once). The host
/// has <c>Ui:Proxy:PathBase=/app001</c> set, and trusts the proxy because it is on a loopback address, the default.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The rig owns what it starts and the test disposes it.")]
public sealed class ProxyKeepsPrefixTests
{
	private const string PUBLIC_HOST = PrefixProxyRig.PUBLIC_HOST;

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task APage_IsServedUnderThePrefix_WithTheBaseHrefAndTheForwardedAddress(bool sendsPrefixHeader)
	{
		await using PrefixProxyRig rig = await PrefixProxyRig.StartAsync(FrontProxyMode.KeepPrefix, sendsPrefixHeader).ConfigureAwait(true);

		ProxyReply reply = await rig.SendAsync("GET", "/app001/prefix-probe").ConfigureAwait(true);

		Assert.Equal(200, reply.Status);
		Assert.Contains("<base href=\"/app001/\"", reply.Body, StringComparison.Ordinal);
		Assert.Contains("content=\"https://apps.example.com/app001/\"", reply.Body, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task APageOutsideThePrefix_IsNotServedByTheProxy(bool sendsPrefixHeader)
	{
		await using PrefixProxyRig rig = await PrefixProxyRig.StartAsync(FrontProxyMode.KeepPrefix, sendsPrefixHeader).ConfigureAwait(true);

		ProxyReply reply = await rig.SendAsync("GET", "/prefix-probe").ConfigureAwait(true);

		Assert.Equal(404, reply.Status);
		Assert.DoesNotContain("<base href", reply.Body, StringComparison.Ordinal);
		Assert.Empty(rig.HostRequests);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AStaticAsset_IsServedUnderThePrefixOnly(bool sendsPrefixHeader)
	{
		// The framework's own script (_framework/blazor.web.js) is a static web asset of the framework package, which the
		// manifest of this test project does not list, so this host answers 404 for it with or without a proxy. The asset
		// below is listed in that manifest and found in the web root of the rig, and goes the way the framework's does.
		await using PrefixProxyRig rig = await PrefixProxyRig.StartAsync(FrontProxyMode.KeepPrefix, sendsPrefixHeader).ConfigureAwait(true);

		ProxyReply under = await rig.SendAsync("GET", "/app001/prefix-probe.js").ConfigureAwait(true);
		ProxyReply outside = await rig.SendAsync("GET", "/prefix-probe.js").ConfigureAwait(true);

		Assert.True(under.Status == 200, under.Body);
		Assert.Equal(PrefixProxyRig.ASSET_TEXT, under.Body);
		Assert.Equal(404, outside.Status);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnUnknownAddress_ReExecutesTheNotFoundPage_WithA404_UnderThePrefix(bool sendsPrefixHeader)
	{
		await using PrefixProxyRig rig = await PrefixProxyRig.StartAsync(FrontProxyMode.KeepPrefix, sendsPrefixHeader).ConfigureAwait(true);

		ProxyReply reply = await rig.SendAsync("GET", "/app001/nothing-here").ConfigureAwait(true);

		Assert.Equal(404, reply.Status);
		Assert.Contains("not-found page at /app001", reply.Body, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheCircuitNegotiation_SucceedsUnderThePrefix(bool sendsPrefixHeader)
	{
		await using PrefixProxyRig rig = await PrefixProxyRig.StartAsync(FrontProxyMode.KeepPrefix, sendsPrefixHeader).ConfigureAwait(true);

		ProxyReply under = await rig.SendAsync("POST", "/app001/_blazor/negotiate?negotiateVersion=1").ConfigureAwait(true);
		ProxyReply outside = await rig.SendAsync("POST", "/_blazor/negotiate?negotiateVersion=1").ConfigureAwait(true);

		Assert.Equal(200, under.Status);
		Assert.Contains("availableTransports", under.Body, StringComparison.Ordinal);
		Assert.Equal(404, outside.Status);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheApiForwarder_ReachesTheApiWithAnIdAsWritten(bool sendsPrefixHeader)
	{
		await using PrefixProxyRig rig = await PrefixProxyRig.StartAsync(FrontProxyMode.KeepPrefix, sendsPrefixHeader).ConfigureAwait(true);

		ProxyReply reply = await rig.SendAsync("GET", "/app001/_api/orders/items/a%252Fb?x=1", forwarderHeader: true).ConfigureAwait(true);

		Assert.Equal(200, reply.Status);
		Assert.Equal("/api/items/a%252Fb?x=1", Assert.Single(rig.Upstream.Requests).Target);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheApiForwarder_RefusesACallWithoutItsHeaderAndAnUnknownApi(bool sendsPrefixHeader)
	{
		await using PrefixProxyRig rig = await PrefixProxyRig.StartAsync(FrontProxyMode.KeepPrefix, sendsPrefixHeader).ConfigureAwait(true);

		ProxyReply withoutHeader = await rig.SendAsync("GET", "/app001/_api/orders/items/x", forwarderHeader: false).ConfigureAwait(true);
		ProxyReply unknown = await rig.SendAsync("GET", "/app001/_api/missing/items/x", forwarderHeader: true).ConfigureAwait(true);
		ProxyReply outside = await rig.SendAsync("GET", "/_api/orders/items/x", forwarderHeader: true).ConfigureAwait(true);

		Assert.Equal(403, withoutHeader.Status);
		Assert.Equal(404, unknown.Status);
		Assert.Equal(404, outside.Status);
		Assert.Empty(rig.Upstream.Requests);
	}

	[Theory]
	[InlineData(false, "%2Fapp001%2Fx%3Fa%3D1", "/app001/x?a=1")]
	[InlineData(true, "%2Fapp001%2Fx%3Fa%3D1", "/app001/x?a=1")]
	[InlineData(false, "%2Fapp002%2Fx", "/app001/")]
	[InlineData(true, "%2Fapp002%2Fx", "/app001/")]
	[InlineData(false, "%2Fapp001%2F..%2Fapp002%2Fx", "/app001/")]
	[InlineData(true, "%2Fapp001%2F..%2Fapp002%2Fx", "/app001/")]
	[InlineData(true, "https%3A%2F%2Fevil.test%2F", "/app001/")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "The test sends untrusted text exactly as a browser would.")]
	public async Task TheSignIn_RedirectsBelowThePrefix_AndAHostileReturnGoesToTheStartPage(bool sendsPrefixHeader, string returnUrl, string expectedLocation)
	{
		await using PrefixProxyRig rig = await PrefixProxyRig.StartAsync(FrontProxyMode.KeepPrefix, sendsPrefixHeader).ConfigureAwait(true);

		ProxyReply reply = await rig.SendAsync("GET", $"/app001/authentication/login?returnUrl={returnUrl}").ConfigureAwait(true);

		Assert.Equal(302, reply.Status);
		Assert.Equal(expectedLocation, reply.Location);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AProxyThatKeepsThePrefix_LeavesThePathBaseAtOneCopy()
	{
		await using PrefixProxyRig plain = await PrefixProxyRig.StartAsync(FrontProxyMode.KeepPrefix, sendsPrefixHeader: false).ConfigureAwait(true);
		await using PrefixProxyRig doubled = await PrefixProxyRig.StartAsync(FrontProxyMode.KeepPrefix, sendsPrefixHeader: true).ConfigureAwait(true);

		ProxySeen fromPlain = (await plain.SendAsync("GET", "/app001/seen/deep?q=1").ConfigureAwait(true)).Json<ProxySeen>();
		ProxySeen fromDoubled = (await doubled.SendAsync("GET", "/app001/seen/deep?q=1").ConfigureAwait(true)).Json<ProxySeen>();

		// The proxy kept the prefix and the host's configuration names it: the path base is it, once.
		Assert.Equal(new ProxySeen("/app001", "/seen/deep", "https", PUBLIC_HOST, string.Empty), fromPlain);
		// The header, the configuration and the path all say it, and still it is one copy, not /app001/app001.
		Assert.Equal(new ProxySeen("/app001", "/seen/deep", "https", PUBLIC_HOST, "/app001"), fromDoubled);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AProxyTheHostDoesNotTrust_IsNotBelieved_ButTheConfiguredPrefixStillApplies(bool sendsPrefixHeader)
	{
		await using PrefixProxyRig rig = await PrefixProxyRig.StartAsync(FrontProxyMode.KeepPrefix, sendsPrefixHeader, trustLoopback: false).ConfigureAwait(true);

		ProxySeen seen = (await rig.SendAsync("GET", "/app001/seen").ConfigureAwait(true)).Json<ProxySeen>();

		Assert.Equal("/app001", seen.PathBase);
		Assert.Equal("/seen", seen.Path);
		Assert.Equal("http", seen.Scheme);
		Assert.NotEqual(PUBLIC_HOST, seen.Host);
	}
}
