// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.IdentityModel.Tokens.Jwt;

using GoldBull.Ui.Shell.Server.Forwarding;

using Microsoft.AspNetCore.Http;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// The forwarder of the browser's calls: who may use it, what reaches the API and what comes back.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The test sends each request once.")]
public sealed partial class ForwarderTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ACallWithoutTheAntiForgeryHeader_IsRefused()
	{
		await using UpstreamApi upstream = await UpstreamApi.StartAsync().ConfigureAwait(true);
		await using SignInTestHost host = await SignInTestHost.StartAsync([Orders(upstream)]).ConfigureAwait(true);
		using TestBrowser browser = await SignInAsync(host).ConfigureAwait(true);

		using HttpRequestMessage request = new(HttpMethod.Post, new Uri($"{SignInTestHost.ORIGIN}/_api/orders/items"));
		using HttpResponseMessage response = await browser.SendAsync(request).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
		Assert.Empty(upstream.Requests);
	}

	[Theory]
	[InlineData("cross-site")]
	[InlineData("same-site")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ACallFromAnotherOrigin_IsRefusedEvenWithTheHeader(string site)
	{
		await using UpstreamApi upstream = await UpstreamApi.StartAsync().ConfigureAwait(true);
		await using SignInTestHost host = await SignInTestHost.StartAsync([Orders(upstream)]).ConfigureAwait(true);
		using TestBrowser browser = await SignInAsync(host).ConfigureAwait(true);

		using HttpRequestMessage request = TestBrowser.ForwarderRequest("/_api/orders/items");
		request.Headers.Add("Sec-Fetch-Site", site);
		using HttpResponseMessage response = await browser.SendAsync(request).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
		Assert.Empty(upstream.Requests);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnAnonymousCall_IsUnauthorizedAndNotRedirected()
	{
		await using UpstreamApi upstream = await UpstreamApi.StartAsync().ConfigureAwait(true);
		await using SignInTestHost host = await SignInTestHost.StartAsync([Orders(upstream)]).ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();

		using HttpResponseMessage response = await browser.SendAsync(TestBrowser.ForwarderRequest("/_api/orders/items")).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
		Assert.Null(response.Headers.Location);
		Assert.Empty(upstream.Requests);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnUnregisteredApi_IsNotFoundAndNotReplacedByTheNotFoundPage()
	{
		await using UpstreamApi upstream = await UpstreamApi.StartAsync().ConfigureAwait(true);
		await using SignInTestHost host = await SignInTestHost.StartAsync([Orders(upstream)]).ConfigureAwait(true);
		using TestBrowser browser = await SignInAsync(host).ConfigureAwait(true);

		using HttpResponseMessage response = await browser.SendAsync(TestBrowser.ForwarderRequest("/_api/payroll/items")).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
		Assert.Empty(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Empty(upstream.Requests);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheApi_GetsTheUsersTokenAndNothingTheBrowserSaidAboutWhoItIs()
	{
		await using UpstreamApi upstream = await UpstreamApi.StartAsync().ConfigureAwait(true);
		await using SignInTestHost host = await SignInTestHost.StartAsync([Orders(upstream)]).ConfigureAwait(true);
		host.IdentityProvider.Subject = "alice";
		using TestBrowser browser = await SignInAsync(host).ConfigureAwait(true);

		using HttpRequestMessage request = TestBrowser.ForwarderRequest("/_api/orders/items/7?expand=lines");
		request.Headers.Add("Authorization", "Bearer from-the-browser");
		request.Headers.Add("X-API-Key", "from-the-browser");
		request.Headers.Add("X-Forwarded-For", "10.0.0.1");
		using HttpResponseMessage response = await browser.SendAsync(request).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		(string target, Dictionary<string, string> headers) = Assert.Single(upstream.Requests);
		Assert.Equal("/api/items/7?expand=lines", target);
		// The browser sent its sign-in cookie to the host; none of it travels on.
		Assert.DoesNotContain("Cookie", headers.Keys, StringComparer.OrdinalIgnoreCase);
		Assert.DoesNotContain("X-API-Key", headers.Keys, StringComparer.OrdinalIgnoreCase);
		Assert.DoesNotContain("X-Forwarded-For", headers.Keys, StringComparer.OrdinalIgnoreCase);
		Assert.DoesNotContain(UiHostEndpoints.ANTI_FORGERY_HEADER_NAME, headers.Keys, StringComparer.OrdinalIgnoreCase);
		JwtSecurityToken token = ReadToken(headers);
		Assert.Equal("alice", token.Subject);
		Assert.Equal("orders.read", token.Claims.Single(static claim => claim.Type == "scope").Value);
		Assert.Equal("urn:orders", Assert.Single(token.Audiences));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task OnlyTheRequestHeadersAnApiCallNeeds_ReachTheApi()
	{
		await using UpstreamApi upstream = await UpstreamApi.StartAsync().ConfigureAwait(true);
		await using SignInTestHost host = await SignInTestHost.StartAsync([Orders(upstream)]).ConfigureAwait(true);
		using TestBrowser browser = await SignInAsync(host).ConfigureAwait(true);
		(string Name, string Value)[] listed =
		[
			("Accept", "application/json"),
			("Accept-Encoding", "gzip"),
			("Accept-Language", "de-DE"),
			("If-Match", "\"v1\""),
			("If-None-Match", "\"v0\""),
			("If-Modified-Since", "Wed, 21 Oct 2015 07:28:00 GMT"),
			("If-Unmodified-Since", "Wed, 21 Oct 2015 07:28:00 GMT"),
			("If-Range", "\"v1\""),
			("Range", "bytes=0-10"),
			("Cache-Control", "no-cache"),
			("Pragma", "no-cache"),
			("Last-Event-ID", "42"),
		];
		string[] unlisted = ["X-Real-IP", "X-MS-CLIENT-PRINCIPAL", "X-Client-Cert", "X-HTTP-Method-Override", "User-Agent", "Origin", "Referer", "baggage"];

		using HttpRequestMessage request = TestBrowser.ForwarderRequest("/_api/orders/items", HttpMethod.Post);
		request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
		request.Content.Headers.ContentEncoding.Add("identity");
		request.Content.Headers.ContentLanguage.Add("de");
		request.Content.Headers.Add("X-Content-Claim", "from-the-browser");

		foreach ((string name, string value) in listed)
		{
			Assert.True(request.Headers.TryAddWithoutValidation(name, value));
		}

		foreach (string name in unlisted)
		{
			Assert.True(request.Headers.TryAddWithoutValidation(name, "from-the-browser"));
		}

		using HttpResponseMessage response = await browser.SendAsync(request).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Dictionary<string, string> headers = Assert.Single(upstream.Requests).Headers;

		foreach ((string name, string value) in listed)
		{
			Assert.Equal(value, headers[name]);
		}

		Assert.StartsWith("application/json", headers["Content-Type"], StringComparison.Ordinal);
		Assert.Equal("2", headers["Content-Length"]);
		Assert.Equal("identity", headers["Content-Encoding"]);
		Assert.Equal("de", headers["Content-Language"]);

		foreach (string name in unlisted.Append("X-Content-Claim"))
		{
			Assert.DoesNotContain(name, headers.Keys, StringComparer.OrdinalIgnoreCase);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AHeaderTheHostAdds_ReachesTheApiToo()
	{
		await using UpstreamApi upstream = await UpstreamApi.StartAsync().ConfigureAwait(true);
		await using SignInTestHost host = await SignInTestHost.StartAsync(
			[Orders(upstream)],
			options: static options => options.ForwarderAdditionalRequestHeaders.Add("X-Tenant-Id")).ConfigureAwait(true);
		using TestBrowser browser = await SignInAsync(host).ConfigureAwait(true);

		using HttpRequestMessage request = TestBrowser.ForwarderRequest("/_api/orders/items");
		request.Headers.Add("x-tenant-id", "blue");
		request.Headers.Add("X-Other-Id", "green");
		using HttpResponseMessage response = await browser.SendAsync(request).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Dictionary<string, string> headers = Assert.Single(upstream.Requests).Headers;
		Assert.Equal("blue", headers["X-Tenant-Id"]);
		Assert.DoesNotContain("X-Other-Id", headers.Keys, StringComparer.OrdinalIgnoreCase);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AHostThatTraces_DoesNotSendOnTheBaggageOfTheBrowser()
	{
		// Without a listener the test host starts no activity, and nothing would write a trace into the forwarded call.
		using ActivityListener listener = new()
		{
			ShouldListenTo = static source => string.Equals(source.Name, "Microsoft.AspNetCore", StringComparison.Ordinal),
			Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
		};
		ActivitySource.AddActivityListener(listener);
		await using UpstreamApi upstream = await UpstreamApi.StartAsync().ConfigureAwait(true);
		await using SignInTestHost host = await SignInTestHost.StartAsync([Orders(upstream)]).ConfigureAwait(true);
		using TestBrowser browser = await SignInAsync(host).ConfigureAwait(true);

		using HttpRequestMessage request = TestBrowser.ForwarderRequest("/_api/orders/items");
		request.Headers.Add("baggage", "tenant=from-the-browser");
		using HttpResponseMessage response = await browser.SendAsync(request).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Dictionary<string, string> headers = Assert.Single(upstream.Requests).Headers;
		Assert.Contains("traceparent", headers.Keys, StringComparer.OrdinalIgnoreCase);
		Assert.DoesNotContain("baggage", headers.Keys, StringComparer.OrdinalIgnoreCase);
		Assert.DoesNotContain("Correlation-Context", headers.Keys, StringComparer.OrdinalIgnoreCase);
	}

	// Asked of the transformer itself: on the way through a host, the pipeline that sends may write a trace of its own.
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheTraceContextGoesOn_AndWhatSaysWhoCallsDoesNotEvenWhenAskedFor()
	{
		DefaultHttpContext context = new();
		context.Request.Headers.TraceParent = "00-0af7651916cd43dd8448eb211c80319c-b7ad6b7169203331-01";
		context.Request.Headers.TraceState = "vendor=1";
		context.Request.Headers.Cookie = "session=1";
		context.Request.Headers.Authorization = "Bearer from-the-browser";
		context.Request.Headers.Host = "app.test";
		context.Request.Headers["X-Forwarded-For"] = "10.0.0.1";
		context.Request.Headers[UiHostEndpoints.ANTI_FORGERY_HEADER_NAME] = UiHostEndpoints.ANTI_FORGERY_HEADER_VALUE;
		HashSet<string> asked = new(StringComparer.OrdinalIgnoreCase) { "Cookie", "Authorization", "Host", "X-Forwarded-For", UiHostEndpoints.ANTI_FORGERY_HEADER_NAME };
		UiForwarderTransformer transformer = new(new Uri("http://api.test/items"), credential: null, asked);
		using HttpRequestMessage forwarded = new();

		await transformer.TransformRequestAsync(context, forwarded, "http://api.test/", TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(["traceparent", "tracestate"], forwarded.Headers.NonValidated.Select(static header => header.Key).Order(StringComparer.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TwoUsers_NeverGetEachOthersToken()
	{
		await using UpstreamApi upstream = await UpstreamApi.StartAsync().ConfigureAwait(true);
		await using SignInTestHost host = await SignInTestHost.StartAsync([Orders(upstream)]).ConfigureAwait(true);
		host.IdentityProvider.Subject = "alice";
		using TestBrowser alice = await SignInAsync(host).ConfigureAwait(true);
		host.IdentityProvider.Subject = "bob";
		using TestBrowser bob = await SignInAsync(host).ConfigureAwait(true);

		foreach (TestBrowser browser in new[] { alice, bob, alice, bob })
		{
			using HttpResponseMessage response = await browser.SendAsync(TestBrowser.ForwarderRequest("/_api/orders/items")).ConfigureAwait(true);
			Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		}

		Assert.Equal(["alice", "bob", "alice", "bob"], upstream.Requests.Select(static request => ReadToken(request.Headers).Subject));
		// Refreshed in the later requests, each with its own refresh token.
		Assert.Equal(4, host.IdentityProvider.RefreshCount);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WhenTheIdentityProviderEndsTheGrant_TheCallAsksToSignInAgain()
	{
		await using UpstreamApi upstream = await UpstreamApi.StartAsync().ConfigureAwait(true);
		await using SignInTestHost host = await SignInTestHost.StartAsync([Orders(upstream)]).ConfigureAwait(true);
		using TestBrowser browser = await SignInAsync(host).ConfigureAwait(true);
		host.IdentityProvider.RevokeAllRefreshTokens();

		using HttpResponseMessage first = await browser.SendAsync(TestBrowser.ForwarderRequest("/_api/orders/items")).ConfigureAwait(true);
		(_, string whoami, _) = await browser.NavigateAsync("/test/whoami").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Unauthorized, first.StatusCode);
		Assert.Equal("anonymous", whoami);
		Assert.Empty(upstream.Requests);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task PagingHeaders_PassThrough_ButTheLocationCookiesAndCorsOfTheApiDoNot()
	{
		await using UpstreamApi upstream = await UpstreamApi.StartAsync().ConfigureAwait(true);
		await using SignInTestHost host = await SignInTestHost.StartAsync([Orders(upstream)]).ConfigureAwait(true);
		using TestBrowser browser = await SignInAsync(host).ConfigureAwait(true);

		using HttpResponseMessage response = await browser.SendAsync(TestBrowser.ForwarderRequest("/_api/orders/page")).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Created, response.StatusCode);
		Assert.Equal("42", Assert.Single(response.Headers.GetValues("X-Total-Count")));
		Assert.Equal("7", Assert.Single(response.Headers.GetValues("X-Next-Sequence")));
		Assert.Null(response.Headers.Location);
		Assert.False(response.Headers.Contains("Clear-Site-Data"));
		Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
		Assert.False(response.Headers.TryGetValues("Set-Cookie", out IEnumerable<string>? cookies) && cookies.Any(static cookie => cookie.StartsWith("stolen=", StringComparison.Ordinal)));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ARedirectOfTheApi_KeepsItsStatus_AndNamesNoAddressToTheCaller()
	{
		await using UpstreamApi upstream = await UpstreamApi.StartAsync().ConfigureAwait(true);
		await using SignInTestHost host = await SignInTestHost.StartAsync([Orders(upstream)]).ConfigureAwait(true);
		using TestBrowser browser = await SignInAsync(host).ConfigureAwait(true);

		using HttpResponseMessage response = await browser.SendAsync(TestBrowser.ForwarderRequest("/_api/orders/moved")).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Found, response.StatusCode);
		Assert.Null(response.Headers.Location);
		Assert.False(response.Headers.Contains("Refresh"));
		Assert.Null(response.Content.Headers.ContentLocation);
		// What describes the answer itself still passes.
		Assert.Equal("\"v1\"", response.Headers.ETag?.Tag);
		Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
		Assert.Equal("moved", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Theory]
	[InlineData("/_api/orders/%252E%252E/secret")]
	[InlineData("/_api/orders/..%2F..%2Fsecret")]
	[InlineData("/_api/orders/a%5C..%5C..%5Csecret")]
	[InlineData("/_api/orders/..;/secret")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task APathThatCouldLeaveTheBaseAddress_IsRefused(string path)
	{
		await using UpstreamApi upstream = await UpstreamApi.StartAsync().ConfigureAwait(true);
		await using SignInTestHost host = await SignInTestHost.StartAsync([Orders(upstream)]).ConfigureAwait(true);
		using TestBrowser browser = await SignInAsync(host).ConfigureAwait(true);

		using HttpResponseMessage response = await browser.SendAsync(TestBrowser.ForwarderRequest(path)).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		Assert.Empty(upstream.Requests);
	}

	[Theory]
	[InlineData("/_api/orders/items/a%2Fb", "/api/items/a%2Fb")]
	[InlineData("/_api/orders/items/a%252Fb", "/api/items/a%252Fb")]
	[InlineData("/_api/orders/items/a%2541b", "/api/items/a%2541b")]
	[InlineData("/_api/orders/items/a%20b", "/api/items/a%20b")]
	[InlineData("/_api/orders/items/a%25b", "/api/items/a%25b")]
	[InlineData("/_api/orders/items/a%2Fb/lines", "/api/items/a%2Fb/lines")]
	[InlineData("/_api/orders/items/%C3%A9%2F%C3%BC", "/api/items/%C3%A9%2F%C3%BC")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnEncodedPath_ReachesTheApiAsTheBrowserSentIt(string path, string expectedTarget)
	{
		await using UpstreamApi upstream = await UpstreamApi.StartAsync().ConfigureAwait(true);
		await using SignInTestHost host = await SignInTestHost.StartAsync([Orders(upstream)]).ConfigureAwait(true);
		using TestBrowser browser = await SignInAsync(host).ConfigureAwait(true);

		using HttpResponseMessage response = await browser.SendAsync(TestBrowser.ForwarderRequest(path)).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		(string target, _) = Assert.Single(upstream.Requests);
		Assert.Equal(expectedTarget, target);
	}

	internal static UiDownstreamApi Orders(UpstreamApi upstream) => new("orders")
	{
		ServerBaseAddress = upstream.Address,
		Scopes = ["orders.read"],
		Resource = "urn:orders",
	};

	internal static async Task<TestBrowser> SignInAsync(SignInTestHost host)
	{
		TestBrowser browser = host.CreateBrowser();
		(_, string whoami, _) = await browser.NavigateAsync("/authentication/login?returnUrl=%2Ftest%2Fwhoami").ConfigureAwait(true);
		Assert.NotEqual("anonymous", whoami);

		return browser;
	}

	private static JwtSecurityToken ReadToken(Dictionary<string, string> headers)
	{
		string authorization = headers["Authorization"];
		Assert.StartsWith("Bearer ", authorization, StringComparison.Ordinal);

		return new JwtSecurityTokenHandler().ReadJwtToken(authorization["Bearer ".Length..]);
	}
}
