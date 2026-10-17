// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ui.Shell.Server.Proxy;
using GoldBull.Ui.TestIdentityProvider;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// The consolidated proof that a forwarded header is believed only from a sender the configuration trusts: each case names the
/// property it proves, and every "ignored" case has a control that is believed, so that none passes by the middleware being absent.
/// </summary>
/// <remarks>
/// <para>
/// The host runs on Kestrel behind the shared front proxy, which sends proto <c>https</c>, host <c>apps.example.com</c>, the
/// client address and (stripping) the prefix <c>/app001</c>. A sender is untrusted by trusting nothing of the proxy's address:
/// <c>Ui:Proxy:TrustLoopback=false</c> with <c>192.0.2.1</c> (a documentation address, never a sender here) or with nothing.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The rig owns what it starts and the test disposes it.")]
public sealed class ProxyUntrustedTests
{
	private const string PUBLIC_HOST = PrefixProxyRig.PUBLIC_HOST;
	private static readonly string[] _outsideTheTrustedSet = ["192.0.2.1"];

	[Theory]
	[InlineData(FrontProxyMode.KeepPrefix)]
	[InlineData(FrontProxyMode.StripPrefix)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AProxyOutsideTheTrustedSet_HasItsPrefixProtocolHostAndAddressIgnored(FrontProxyMode mode)
	{
		await using PrefixProxyRig rig = await PrefixProxyRig.StartAsync(mode, sendsPrefixHeader: true, trustLoopback: false, configuredPathBase: null, knownProxies: _outsideTheTrustedSet).ConfigureAwait(true);

		ProxySeen seen = (await rig.SendAsync("GET", "/app001/seen/deep").ConfigureAwait(true)).Json<ProxySeen>();
		ProxyReply remote = await rig.SendAsync("GET", "/app001/remote").ConfigureAwait(true);

		AssertNotBelieved(rig, seen, remote.Body, mode == FrontProxyMode.KeepPrefix ? "/app001/seen/deep" : "/seen/deep");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void NoConfigurationAtAll_NeverEndsWithBothKnownListsEmpty()
	{
		// Both lists empty would make the framework trust every sender, so with nothing trusted no options are built at all.
		Assert.Null(new UiProxyOptions { TrustLoopback = false }.ToForwardedHeadersOptions());

		// Every way of naming a sender leaves at least one list filled, with or without the loopback.
		foreach (bool loopback in new[] { true, false })
		{
			Assert.NotNull(new UiProxyOptions { TrustLoopback = loopback, KnownProxies = { "192.0.2.1" } }.ToForwardedHeadersOptions());
			Assert.NotNull(new UiProxyOptions { TrustLoopback = loopback, KnownIPNetworks = { "192.0.2.0/24" } }.ToForwardedHeadersOptions());
		}

		Assert.NotNull(new UiProxyOptions().ToForwardedHeadersOptions());
	}

	[Theory]
	[InlineData(FrontProxyMode.KeepPrefix)]
	[InlineData(FrontProxyMode.StripPrefix)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WithNothingTrusted_TheMiddlewareIsAbsent_AndTheSameHolds(FrontProxyMode mode)
	{
		await using PrefixProxyRig rig = await PrefixProxyRig.StartAsync(mode, sendsPrefixHeader: true, trustLoopback: false, configuredPathBase: null).ConfigureAwait(true);

		ProxySeen seen = (await rig.SendAsync("GET", "/app001/seen/deep").ConfigureAwait(true)).Json<ProxySeen>();
		ProxyReply remote = await rig.SendAsync("GET", "/app001/remote").ConfigureAwait(true);

		AssertNotBelieved(rig, seen, remote.Body, mode == FrontProxyMode.KeepPrefix ? "/app001/seen/deep" : "/seen/deep");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnUntrustedStrippingProxy_LeavesThePageAtTheRootWithABaseHrefOfSlash()
	{
		await using PrefixProxyRig rig = await PrefixProxyRig.StartAsync(FrontProxyMode.StripPrefix, trustLoopback: false, configuredPathBase: null, knownProxies: _outsideTheTrustedSet).ConfigureAwait(true);

		ProxyReply page = await rig.SendAsync("GET", "/app001/prefix-probe").ConfigureAwait(true);

		Assert.Equal(200, page.Status);
		Assert.Contains("<base href=\"/\"", page.Body, StringComparison.Ordinal);
		Assert.Contains($"content=\"http://{new Uri(rig.HostAddress, "/").Authority}/\"", page.Body, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnUntrustedKeepingProxy_DoesNotMakeThePrefixThePathBase_SoThePagesUnderItAreNotServed()
	{
		await using PrefixProxyRig rig = await PrefixProxyRig.StartAsync(FrontProxyMode.KeepPrefix, sendsPrefixHeader: true, trustLoopback: false, configuredPathBase: null, knownProxies: _outsideTheTrustedSet).ConfigureAwait(true);

		ProxyReply page = await rig.SendAsync("GET", "/app001/prefix-probe").ConfigureAwait(true);

		Assert.Equal(404, page.Status);
		Assert.Equal("/app001/prefix-probe", Assert.Single(rig.HostRequests));
	}

	[Theory]
	[InlineData(FrontProxyMode.KeepPrefix)]
	[InlineData(FrontProxyMode.StripPrefix)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Control_TheSameProxyListedAsKnown_IsBelieved(FrontProxyMode mode)
	{
		// The proxy's own address is named, and loopback is not trusted otherwise: only the list lets the headers through.
		await using PrefixProxyRig rig = await PrefixProxyRig.StartAsync(mode, sendsPrefixHeader: true, trustLoopback: false, configuredPathBase: mode == FrontProxyMode.KeepPrefix ? PrefixProxyRig.PREFIX : null, knownProxies: ["127.0.0.1"]).ConfigureAwait(true);

		ProxySeen seen = (await rig.SendAsync("GET", "/app001/seen/deep").ConfigureAwait(true)).Json<ProxySeen>();

		Assert.Equal(new ProxySeen("/app001", "/seen/deep", "https", PUBLIC_HOST, "/app001"), seen);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AForwardedHostOutsideTheAllowedHosts_IsNotApplied_EvenFromATrustedProxy()
	{
		await using PrefixProxyRig outside = await PrefixProxyRig.StartAsync(FrontProxyMode.StripPrefix, configuredPathBase: null, allowedHosts: ["other.example.com"]).ConfigureAwait(true);
		await using PrefixProxyRig inside = await PrefixProxyRig.StartAsync(FrontProxyMode.StripPrefix, configuredPathBase: null, allowedHosts: [PUBLIC_HOST]).ConfigureAwait(true);

		ProxySeen refused = (await outside.SendAsync("GET", "/app001/seen/deep").ConfigureAwait(true)).Json<ProxySeen>();
		ProxySeen allowed = (await inside.SendAsync("GET", "/app001/seen/deep").ConfigureAwait(true)).Json<ProxySeen>();

		Assert.Equal(new Uri(outside.HostAddress, "/").Authority, refused.Host);
		Assert.Equal(PUBLIC_HOST, allowed.Host);
		// The sender is trusted, so the rest of what it said is believed in both.
		Assert.Equal("https", refused.Scheme);
		Assert.Equal("/app001", refused.PathBase);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ForgedHeadersSentStraightAtTheHost_ByAClientThatIsNotTrusted_AreIgnored()
	{
		await using PrefixProxyRig rig = await PrefixProxyRig.StartAsync(FrontProxyMode.StripPrefix, trustLoopback: false, configuredPathBase: null, knownProxies: _outsideTheTrustedSet).ConfigureAwait(true);
		(string, string)[] forged =
		[
			("X-Forwarded-For", "203.0.113.50"),
			("X-Forwarded-Proto", "https"),
			("X-Forwarded-Host", "evil.test"),
			("X-Forwarded-Prefix", "/evil"),
			("Forwarded", "for=203.0.113.50;proto=https;host=evil.test"),
		];

		ProxySeen seen = (await rig.SendToHostAsync("/seen/deep", forged).ConfigureAwait(true)).Json<ProxySeen>();
		ProxyReply remote = await rig.SendToHostAsync("/remote", forged).ConfigureAwait(true);

		Assert.Equal(new ProxySeen(string.Empty, "/seen/deep", "http", new Uri(rig.HostAddress, "/").Authority, string.Empty), seen);
		Assert.Equal("127.0.0.1", remote.Body);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Control_TheSameForgedHeadersFromATrustedAddress_AreBelieved()
	{
		// Trust is the sender's address and nothing in the header: a client on loopback, trusted by default, is believed.
		await using PrefixProxyRig rig = await PrefixProxyRig.StartAsync(FrontProxyMode.StripPrefix, configuredPathBase: null).ConfigureAwait(true);

		ProxySeen seen = (await rig.SendToHostAsync("/seen/deep", ("X-Forwarded-Proto", "https"), ("X-Forwarded-Host", "evil.test"), ("X-Forwarded-Prefix", "/evil")).ConfigureAwait(true)).Json<ProxySeen>();
		ProxyReply remote = await rig.SendToHostAsync("/remote", ("X-Forwarded-For", "203.0.113.50")).ConfigureAwait(true);

		Assert.Equal(new ProxySeen("/evil", "/seen/deep", "https", "evil.test", "/evil"), seen);
		Assert.Equal("203.0.113.50", remote.Body);
	}

	private static void AssertNotBelieved(PrefixProxyRig rig, ProxySeen seen, string remoteAddress, string pathTheHostGot)
	{
		// What the proxy said is not applied: no path base, scheme http, the host the proxy connected to, no recorded prefix.
		Assert.Equal(new ProxySeen(string.Empty, pathTheHostGot, "http", new Uri(rig.HostAddress, "/").Authority, string.Empty), seen);
		// The client address stays the proxy's own, not the one it passed in X-Forwarded-For.
		Assert.Equal("127.0.0.1", remoteAddress);
	}
}
