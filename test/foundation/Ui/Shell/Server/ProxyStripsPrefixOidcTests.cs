// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Web;

using GoldBull.Ui.TestIdentityProvider;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// The OpenID Connect sign-in of the shell host behind a proxy that strips the path prefix, and two proxies in a row.
/// </summary>
/// <remarks>
/// <para>
/// The host runs on Kestrel with the test identity provider on a port of its own, in <c>Oidc</c> mode and with no
/// <c>Ui:Proxy:PathBase</c>, so that everything it knows of the prefix comes from the proxy. The cases walk the sign-in by
/// hand, request by request, so that every cookie a response sets can be read as the response wrote it.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The rig owns what it starts and the test disposes it.")]
public sealed class ProxyStripsPrefixOidcTests
{
	private const string PUBLIC_HOST = PrefixProxyRig.PUBLIC_HOST;

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheAuthorizationRequest_NamesThePublicAddressUnderThePrefix()
	{
		await using PrefixProxyRig rig = await StartAsync().ConfigureAwait(true);

		ProxyReply start = await rig.SendAsync("GET", "/app001/authentication/login?returnUrl=%2Fapp001%2Fx").ConfigureAwait(true);

		Assert.Equal(302, start.Status);
		Uri authorize = new(start.Location!);
		Assert.Equal(rig.IdentityProviderAddress!.Authority, authorize.Authority);
		Assert.Equal("/connect/authorize", authorize.AbsolutePath);
		Assert.Equal($"https://{PUBLIC_HOST}/app001/signin-oidc", HttpUtility.ParseQueryString(authorize.Query)["redirect_uri"]);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheCookiesOfTheSignIn_HaveAPathInsideThePrefix_AndAreSecure()
	{
		await using PrefixProxyRig rig = await StartAsync().ConfigureAwait(true);

		SignInRun run = await SignInAsync(rig, "%2Fapp001%2Fx").ConfigureAwait(true);

		ProxyCookie correlation = Assert.Single(run.Start.Cookies, static cookie => cookie.Name.StartsWith(".AspNetCore.Correlation.", StringComparison.Ordinal));
		ProxyCookie nonce = Assert.Single(run.Start.Cookies, static cookie => cookie.Name.StartsWith(".AspNetCore.OpenIdConnect.Nonce.", StringComparison.Ordinal));
		ProxyCookie signIn = Assert.Single(run.Callback.Cookies, static cookie => cookie.Name == ".AspNetCore.Cookies" && !cookie.Expired);

		Assert.Equal("/app001/signin-oidc", correlation.Path);
		Assert.Equal("/app001/signin-oidc", nonce.Path);
		Assert.Equal("/app001", signIn.Path);

		// Every cookie of the sign-in itself, the ones that end the correlation and the nonce included, stays inside the prefix and is secure.
		ProxyCookie[] all = [.. run.Start.Cookies, .. run.Callback.Cookies];
		Assert.NotEmpty(all);
		Assert.All(all, static cookie =>
		{
			Assert.True(cookie.Path is "/app001" || cookie.Path!.StartsWith("/app001/", StringComparison.Ordinal), $"{cookie.Name} has the path {cookie.Path}");
			Assert.True(cookie.Secure, $"{cookie.Name} is not secure");
		});
		Assert.True(signIn.HttpOnly);
		Assert.True(correlation.HttpOnly);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheAntiforgeryCookie_HasAPathInsideThePrefix()
	{
		await using PrefixProxyRig rig = await StartAsync().ConfigureAwait(true);

		SignInRun run = await SignInAsync(rig, "%2Fapp001%2Fx").ConfigureAwait(true);

		Assert.Equal(200, run.SignOutPage.Status);
		ProxyCookie antiforgery = Assert.Single(run.SignOutPage.Cookies, static cookie => cookie.Name.StartsWith(".AspNetCore.Antiforgery.", StringComparison.Ordinal));
		Assert.Equal("/app001", antiforgery.Path);
		Assert.True(antiforgery.HttpOnly);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheAntiforgeryCookie_IsSecure_WhenTheProxyTerminatesTls()
	{
		await using PrefixProxyRig rig = await StartAsync().ConfigureAwait(true);

		SignInRun run = await SignInAsync(rig, "%2Fapp001%2Fx").ConfigureAwait(true);

		ProxyCookie antiforgery = Assert.Single(run.SignOutPage.Cookies, static cookie => cookie.Name.StartsWith(".AspNetCore.Antiforgery.", StringComparison.Ordinal));
		Assert.True(antiforgery.Secure, $"{antiforgery.Name} path={antiforgery.Path} secure={antiforgery.Secure} httponly={antiforgery.HttpOnly} samesite={antiforgery.SameSite}");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheAntiforgeryCookie_IsNotSecure_OnAPlainHttpRequest()
	{
		// A local run over plain http has to keep working: with no forwarded scheme the cookie is the request's own, not secure.
		await using PrefixProxyRig rig = await StartAsync().ConfigureAwait(true);

		SignInRun run = await SignInAsync(rig, "%2F", direct: true).ConfigureAwait(true);

		Assert.Equal(200, run.SignOutPage.Status);
		ProxyCookie antiforgery = Assert.Single(run.SignOutPage.Cookies, static cookie => cookie.Name.StartsWith(".AspNetCore.Antiforgery.", StringComparison.Ordinal));
		Assert.False(antiforgery.Secure);
		Assert.Equal("/", antiforgery.Path);
	}

	[Theory]
	[InlineData("%2Fapp001%2Fx%3Fa%3D1", "/app001/x?a=1")]
	[InlineData("%2Fapp001%2F", "/app001/")]
	[InlineData("%2Fapp002%2Fx", "/app001/")]
	[InlineData("%2Fapp0010%2Fx", "/app001/")]
	[InlineData("%2Fx", "/app001/")]
	[InlineData("%2Fapp001%2F..%2Fapp002%2Fx", "/app001/")]
	[InlineData("https%3A%2F%2Fevil.test%2F", "/app001/")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "The test sends untrusted text exactly as a browser would.")]
	public async Task AReturnAddress_LandsBelowThePrefix_AfterTheWholeSignIn(string returnUrl, string expectedLocation)
	{
		await using PrefixProxyRig rig = await StartAsync().ConfigureAwait(true);

		SignInRun run = await SignInAsync(rig, returnUrl).ConfigureAwait(true);

		Assert.Equal(302, run.Callback.Status);
		Assert.Equal(expectedLocation, run.Callback.Location);
		Assert.Contains(run.Callback.Cookies, static cookie => cookie.Name == ".AspNetCore.Cookies" && !cookie.Expired);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TwoProxiesInARow_TheOuterPrefixAndTheInnerOneAddUp()
	{
		// The outer proxy strips /outer and says so, the inner one keeps /app001 (the host names it) and passes the outer one's
		// headers on; both are loopback addresses, trusted, and two hops are read.
		await using PrefixProxyRig rig = await PrefixProxyRig.StartAsync(
			FrontProxyMode.KeepPrefix,
			configuredPathBase: "/app001",
			forwardLimit: 2,
			outerMode: FrontProxyMode.StripPrefix).ConfigureAwait(true);

		ProxySeen seen = (await rig.SendAsync("GET", "/outer/app001/seen/deep?q=1").ConfigureAwait(true)).Json<ProxySeen>();
		ProxyReply page = await rig.SendAsync("GET", "/outer/app001/prefix-probe").ConfigureAwait(true);
		ProxyReply forwarded = await rig.SendAsync("GET", "/outer/app001/_api/orders/items/a%252Fb", forwarderHeader: true).ConfigureAwait(true);
		ProxyReply outside = await rig.SendAsync("GET", "/app001/seen/deep").ConfigureAwait(true);

		Assert.Equal(new ProxySeen("/outer/app001", "/seen/deep", "https", PUBLIC_HOST, "/outer"), seen);
		Assert.Contains("<base href=\"/outer/app001/\"", page.Body, StringComparison.Ordinal);
		// The forwarder skips what the outer proxy stripped and finds what the inner one kept: it works in this setup.
		Assert.True(forwarded.Status == 200, $"{forwarded.Status} {forwarded.Body}");
		Assert.Equal("/api/items/a%252Fb", Assert.Single(rig.Upstream.Requests).Target);
		Assert.Equal(404, outside.Status);
	}

	[Theory]
	[InlineData(1, "/app001")]
	[InlineData(2, "/outer")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TwoProxiesThatBothStrip_LeaveOnlyOnePrefixInThePathBase_ThisIsAParkedLimit(int forwardLimit, string expectedPathBase)
	{
		// Both proxies strip their prefix and add it to X-Forwarded-Prefix, so the host receives "/outer, /app001". The framework
		// reads one of the two values, whichever the limit picks, and does not add them: the public prefix is /outer/app001,
		// the host believes only a part of it. This pins what happens today; it is not what a deployment needs.
		await using PrefixProxyRig rig = await PrefixProxyRig.StartAsync(
			FrontProxyMode.StripPrefix,
			configuredPathBase: null,
			forwardLimit: forwardLimit,
			outerMode: FrontProxyMode.StripPrefix).ConfigureAwait(true);

		ProxySeen seen = (await rig.SendAsync("GET", "/outer/app001/seen/deep").ConfigureAwait(true)).Json<ProxySeen>();
		ProxyReply forwarded = await rig.SendAsync("GET", "/outer/app001/_api/orders/items/a%252Fb", forwarderHeader: true).ConfigureAwait(true);

		Assert.Equal(expectedPathBase, seen.PathBase);
		Assert.Equal(expectedPathBase, seen.RecordedPrefix);
		// The raw target the host gets is stripped of both, so the forwarder finds the form it expects and works; it does not
		// refuse, because nothing in the request contradicts the stripped form.
		Assert.True(forwarded.Status == 200, $"{forwarded.Status} {forwarded.Body}");
		Assert.Equal("/api/items/a%252Fb", Assert.Single(rig.Upstream.Requests).Target);
	}

	private static Task<PrefixProxyRig> StartAsync()
		=> PrefixProxyRig.StartAsync(FrontProxyMode.StripPrefix, configuredPathBase: null, oidc: true);

	// The sign-in as a browser walks it, one request at a time: the shell starts it, the identity provider approves at once,
	// the shell takes the code at the address the provider was given, and the sign-out page sets the anti-forgery cookie.
	private static async Task<SignInRun> SignInAsync(PrefixProxyRig rig, string returnUrl, bool direct = false)
	{
		// Behind the proxy the addresses carry the prefix; straight to the host, on plain http, they do not.
		string prefix = direct ? string.Empty : "/app001";
		Task<ProxyReply> Send(string target, params (string Name, string Value)[] headers)
			=> direct ? rig.SendToHostAsync(target, headers) : rig.SendAsync("GET", target, extraHeaders: headers);

		ProxyReply start = await Send($"{prefix}/authentication/login?returnUrl={returnUrl}").ConfigureAwait(true);
		Uri authorize = new(start.Location!);
		ProxyReply approved = await PrefixProxyRig.SendToAsync(authorize, "GET", authorize.PathAndQuery).ConfigureAwait(true);
		Uri callbackAddress = new(approved.Location!);
		ProxyReply callback = await Send(callbackAddress.PathAndQuery, ("Cookie", CookieHeader(start.Cookies))).ConfigureAwait(true);
		ProxyReply signOutPage = await Send($"{prefix}/authentication/logout", ("Cookie", CookieHeader(callback.Cookies))).ConfigureAwait(true);

		return new SignInRun(start, callback, signOutPage);
	}

	private static string CookieHeader(IReadOnlyList<ProxyCookie> cookies)
		=> string.Join("; ", cookies.Where(static cookie => !cookie.Expired).Select(static cookie => $"{cookie.Name}={cookie.Value}"));

	private sealed record SignInRun(ProxyReply Start, ProxyReply Callback, ProxyReply SignOutPage);
}
