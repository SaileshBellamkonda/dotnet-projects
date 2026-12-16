// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Security.Claims;

using GoldBull.Ui.Shell.Server.Tokens;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// The OpenID Connect sign-in against a real identity provider: the code flow, the return address, signing out, and the
/// tokens in a later request and in a circuit.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The request owns its content and the test disposes the request.")]
public sealed class SignInTests
{
	private const string SIGN_IN = "/authentication/login?returnUrl=%2Ftest%2Fwhoami";

	private static readonly UiDownstreamApi _api = new("orders") { ServerBaseAddress = new Uri("http://127.0.0.1:1/api/"), Scopes = ["orders.read"] };

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheCodeFlow_SignsTheUserInWithNameAndRoles()
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync().ConfigureAwait(true);
		host.IdentityProvider.DisplayName = "Alice";
		host.IdentityProvider.Roles = ["operator", "admin"];
		using TestBrowser browser = host.CreateBrowser();

		(HttpStatusCode status, string body, List<Uri> visited) = await browser.NavigateAsync("/authentication/login?returnUrl=%2Ftest%2Fwhoami").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, status);
		Assert.Equal("Alice", body);
		Assert.Contains(visited, static address => address.AbsolutePath == "/connect/authorize");
		Assert.Contains("offline_access", Uri.UnescapeDataString(visited.Single(static address => address.AbsolutePath == "/connect/authorize").Query), StringComparison.Ordinal);
		Assert.True(host.LastUser!.IsInRole("admin"));
		Assert.True(host.LastUser.IsInRole("operator"));
		Assert.DoesNotContain(host.LastUser.Claims, static claim => claim.Type is "access_token" or "refresh_token");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheSignIn_RequestsTheScopesOfTheRegisteredApis()
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync([_api]).ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();

		(_, _, List<Uri> visited) = await browser.NavigateAsync("/authentication/login?returnUrl=%2Ftest%2Fwhoami").ConfigureAwait(true);

		string query = Uri.UnescapeDataString(visited.Single(static address => address.AbsolutePath == "/connect/authorize").Query.Replace('+', ' '));
		Assert.Contains("orders.read", query, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("https%3A%2F%2Fevil.test%2F")]
	[InlineData("%2F%2Fevil.test%2Fpath")]
	[InlineData("%2F%5Cevil.test")]
	[InlineData("%252F%252Fevil.test")]
	[InlineData("javascript%3Aalert(1)")]
	[InlineData("%2F%252Fevil.test")]
	[InlineData("evil.test")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "The test sends untrusted text exactly as a browser would; a System.Uri would normalize away what is under test.")]
	public async Task AReturnAddressOutsideTheApplication_IsReplacedByTheStartPage(string returnUrl)
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync().ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();

		(_, _, List<Uri> visited) = await browser.NavigateAsync($"/authentication/login?returnUrl={returnUrl}").ConfigureAwait(true);

		Assert.DoesNotContain(visited, static address => address.Host.Contains("evil", StringComparison.OrdinalIgnoreCase));
		Assert.DoesNotContain(visited, static address => address.Scheme == "javascript");
		// The last address of the application is its start page.
		Uri last = visited.Last(static address => address.Host == "app.test");
		Assert.Equal("/", last.AbsolutePath);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task BehindAPathBase_SigningInStaysBelowIt()
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync(pathBase: "/ops").ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();

		(HttpStatusCode status, string body, List<Uri> visited) = await browser.NavigateAsync("/ops/authentication/login?returnUrl=%2Fops%2Ftest%2Fwhoami").ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, status);
		Assert.NotEqual("anonymous", body);
		Assert.Contains(visited, static address => address.Host == "app.test" && address.AbsolutePath == "/ops/signin-oidc");
		Assert.Equal("/ops/test/whoami", visited[^1].AbsolutePath);
	}

	// Where a browser ends up after the sign-in, for a return address the user chose, in a host under /app001. The test
	// helper SignInTestHost.StartAsync(pathBase:) sets the path base for the OpenID Connect host; the browser resolves dot
	// segments of a Location as System.Uri does, so a return that climbs out of the path base shows where it would land.
	[Theory]
	[InlineData("%2Fapp001%2Ftest%2Fwhoami", "/app001/test/whoami")]
	[InlineData("%2Fapp001%2Ftest%2Fwhoami%3Fx%3D1%26y%3D%252F", "/app001/test/whoami")]
	[InlineData("%2Fapp001%2Ftest%2Fwhoami%23frag", "/app001/test/whoami")]
	[InlineData("%2Fapp001", "/app001")]
	[InlineData("%2Fapp001%2F", "/app001/")]
	[InlineData("%2Fapp001%3Fx%3D1", "/app001")]
	[InlineData("%2FAPP001%2Ftest%2Fwhoami", "/APP001/test/whoami")]
	[InlineData("%2Fapp002%2Fx", "/app001/")]
	[InlineData("%2Fapp0010%2Fx", "/app001/")]
	[InlineData("%2Fapp001x%2Fx", "/app001/")]
	[InlineData("%2Fapp00", "/app001/")]
	[InlineData("%2Fx", "/app001/")]
	[InlineData("%2F", "/app001/")]
	[InlineData("%2Fapp002", "/app001/")]
	[InlineData("%2Fapp001%2F..%2Fapp002%2Fx", "/app001/")]
	[InlineData("%2Fapp001%2F%2E%2E%2Fapp002%2Fx", "/app001/")]
	[InlineData("%2Fapp001%2F%2e%2e%2Fapp002%2Fx", "/app001/")]
	[InlineData("%2Fapp001%2Fx%5C..%5C..%5Capp002", "/app001/")]
	[InlineData("%2Fapp001%2F..%3Bq%2Fapp002", "/app001/")]
	[InlineData("%2Fapp001%2Fa%2F..%2Fb", "/app001/")]
	[InlineData("%2Fapp001%2F.%2Fb", "/app001/")]
	[InlineData("%2Fapp001%252F..%252Fapp002", "/app001/")]
	[InlineData("%2Fapp001%2F%252E%252E%2Fapp002", "/app001/")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "The test sends untrusted text exactly as a browser would; a System.Uri would normalize away what is under test.")]
	public async Task BehindAPathBase_AReturnAddressStaysBelowIt(string returnUrl, string expectedPath)
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync(pathBase: "/app001").ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();

		(_, _, List<Uri> visited) = await browser.NavigateAsync($"/app001/authentication/login?returnUrl={returnUrl}").ConfigureAwait(true);

		Assert.Equal(expectedPath, visited.Last(static address => address.Host == "app.test").AbsolutePath);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task BehindAPathBase_TheQueryOfAReturnAddressIsKept()
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync(pathBase: "/app001").ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();

		(_, _, List<Uri> visited) = await browser.NavigateAsync("/app001/authentication/login?returnUrl=%2Fapp001%2Ftest%2Fwhoami%3Fx%3D1%26y%3D%252F").ConfigureAwait(true);

		Assert.Equal("/app001/test/whoami?x=1&y=%2F", visited[^1].PathAndQuery);
	}

	// The Development mode signs in with no identity provider and redirects at once; the path base is set here with UsePathBase,
	// as SignInTestHost does for the OpenID Connect host, on a host of its own because that helper starts the OpenID Connect mode.
	[Theory]
	[InlineData("%2Fapp001%2Fx%3Fa%3D1", "/app001/x?a=1")]
	[InlineData("%2Fapp001", "/app001")]
	[InlineData("%2Fapp001%2F", "/app001/")]
	[InlineData("%2FAPP001%2Fx", "/APP001/x")]
	[InlineData("%2Fapp002%2Fx", "/app001/")]
	[InlineData("%2Fapp0010%2Fx", "/app001/")]
	[InlineData("%2Fx", "/app001/")]
	[InlineData("%2Fapp001%2F..%2Fapp002%2Fx", "/app001/")]
	[InlineData("%2Fapp001%252F..%252Fapp002", "/app001/")]
	[InlineData("%2Fapp001%2Fx%5C..%5C..%5Capp002", "/app001/")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "The test sends untrusted text exactly as a browser would; a System.Uri would normalize away what is under test.")]
	public async Task InDevelopmentMode_BehindAPathBase_AReturnAddressStaysBelowIt(string returnUrl, string expectedLocation)
	{
		await using WebApplication app = await StartDevelopmentAsync("/app001").ConfigureAwait(true);
		using HttpClient client = app.GetTestServer().CreateClient();

		using HttpResponseMessage response = await client.GetAsync(new Uri($"/app001/authentication/login?returnUrl={returnUrl}", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
		Assert.Equal(expectedLocation, response.Headers.Location?.OriginalString);
	}

	[Theory]
	[InlineData("%2Fx%2F..%2Fy", "/x/../y")]
	[InlineData("%2Fapp002%2Fx", "/app002/x")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "The test sends untrusted text exactly as a browser would; a System.Uri would normalize away what is under test.")]
	public async Task InDevelopmentMode_WithoutAPathBase_NothingChanges(string returnUrl, string expectedLocation)
	{
		await using WebApplication app = await StartDevelopmentAsync(string.Empty).ConfigureAwait(true);
		using HttpClient client = app.GetTestServer().CreateClient();

		using HttpResponseMessage response = await client.GetAsync(new Uri($"/authentication/login?returnUrl={returnUrl}", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(expectedLocation, response.Headers.Location?.OriginalString);
	}

	// The path base is sent percent-encoded, and so is the return address the browser was sent from.
	[Theory]
	[InlineData("/my app", "%2Fmy%2520app%2Ftest%2Fwhoami", "/my%20app/test/whoami")]
	[InlineData("/my app", "%2Fmy%2520app", "/my%20app")]
	[InlineData("/b\u00fcro", "%2Fb%25C3%25BCro%2Fx%3Fa%3D1", "/b%C3%BCro/x?a=1")]
	[InlineData("/my app", "%2Fmy%2520apps%2Fx", "/my%20app/")]
	[InlineData("/my app", "%2Fother%2Fx", "/my%20app/")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "The test sends untrusted text exactly as a browser would; a System.Uri would normalize away what is under test.")]
	public async Task InDevelopmentMode_BehindAPathBaseThatNeedsEncoding_AReturnAddressIsKept(string pathBase, string returnUrl, string expectedLocation)
	{
		ArgumentNullException.ThrowIfNull(pathBase);
		await using WebApplication app = await StartDevelopmentAsync(pathBase).ConfigureAwait(true);
		using HttpClient client = app.GetTestServer().CreateClient();

		using HttpResponseMessage response = await client.GetAsync(new Uri($"{new PathString(pathBase).ToUriComponent()}/authentication/login?returnUrl={returnUrl}", UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
		Assert.Equal(expectedLocation, response.Headers.Location?.OriginalString);
	}

	// A prefix a trusted proxy passes on from its client must not turn the redirect of the sign-in into another origin.
	[Theory]
	[InlineData("//evil.test")]
	[InlineData("/\\evil.test")]
	[InlineData("/app/../../evil.test")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task InDevelopmentMode_AForwardedPrefixThatWouldLeaveTheOrigin_IsIgnored(string prefix)
	{
		await using WebApplication app = await StartDevelopmentAsync(string.Empty).ConfigureAwait(true);

		HttpContext context = await app.GetTestServer().SendAsync(
			request =>
			{
				request.Request.Method = "GET";
				request.Request.Scheme = "http";
				request.Request.Host = new HostString("app.test");
				request.Request.Path = "/authentication/login";
				request.Request.QueryString = new QueryString("?returnUrl=%2Ftest%2Fwhoami");
				request.Connection.RemoteIpAddress = IPAddress.Loopback;
				request.Request.Headers["X-Forwarded-Prefix"] = prefix;
			},
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal("/test/whoami", context.Response.Headers.Location.ToString());
	}

	// The host's own pipeline can set a path base that no check of the shell has seen; a redirect must not be built on one that names a host.
	[Theory]
	[InlineData("//evil.test", "authentication/login")]
	[InlineData("//evil.test", "authentication/logout")]
	[InlineData("/\\evil.test", "authentication/login")]
	[InlineData("/%2Fevil.test", "authentication/logout")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task InDevelopmentMode_APathBaseThatNamesAHost_IsNotRedirectedTo(string pathBase, string endpoint)
	{
		WebApplicationBuilder builder = SignInTestHost.CreateBuilder("Development");
		builder.Configuration.AddInMemoryCollection([new KeyValuePair<string, string?>("Authentication:Mode", "Development")]);
		builder.AddUiShellServer();
		await using WebApplication app = builder.Build();
		app.Use((context, next) =>
		{
			context.Request.PathBase = new PathString(pathBase);
			return next(context);
		});
		app.MapUiShellServer<TestDocument>();
		await app.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		using HttpClient client = app.GetTestServer().CreateClient();

		using HttpResponseMessage response = await client.GetAsync(new Uri(endpoint, UriKind.Relative), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
		Assert.Equal("/", response.Headers.Location?.OriginalString);
	}

	private static async Task<WebApplication> StartDevelopmentAsync(string pathBase)
	{
		WebApplicationBuilder builder = SignInTestHost.CreateBuilder("Development");
		builder.Configuration.AddInMemoryCollection([new KeyValuePair<string, string?>("Authentication:Mode", "Development")]);
		builder.AddUiShellServer();
		WebApplication app = builder.Build();

		if (pathBase.Length > 0)
		{
			app.UsePathBase(pathBase);
			app.UseRouting();
		}

		app.MapUiShellServer<TestDocument>();
		await app.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		return app;
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task InACircuit_ATokenIsRefreshedWithoutAnHttpRequest()
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync([_api]).ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();
		await browser.NavigateAsync("/authentication/login?returnUrl=%2Ftest%2Fwhoami").ConfigureAwait(true);

		await using AsyncServiceScope circuit = host.App.Services.CreateAsyncScope();
		Authenticate(circuit, host.LastUser!);
		IApiCredentialProvider credentials = circuit.ServiceProvider.GetRequiredService<IApiCredentialProvider>();

		ApiCredentialResult first = await credentials.GetCredentialAsync(_api, TestContext.Current.CancellationToken).ConfigureAwait(true);
		ApiCredentialResult second = await credentials.GetCredentialAsync(_api, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// The tokens last half a minute, less than the margin of a refresh, so each call gets a new one.
		Assert.False(first.SignInRequired);
		Assert.StartsWith("Bearer ", first.Credential!.HeaderValue, StringComparison.Ordinal);
		Assert.NotEqual(first.Credential.HeaderValue, second.Credential!.HeaderValue);
		Assert.Equal(2, host.IdentityProvider.RefreshCount);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ConcurrentCallsOfOneSignIn_NeverPresentARotatedRefreshTokenAgain()
	{
		UiDownstreamApi reports = new("reports") { ServerBaseAddress = new Uri("http://127.0.0.1:1/reports/"), Scopes = ["reports.read"] };
		await using SignInTestHost host = await SignInTestHost.StartAsync([_api, reports]).ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();
		await browser.NavigateAsync("/authentication/login?returnUrl=%2Ftest%2Fwhoami").ConfigureAwait(true);

		await using AsyncServiceScope circuit = host.App.Services.CreateAsyncScope();
		Authenticate(circuit, host.LastUser!);
		IApiCredentialProvider credentials = circuit.ServiceProvider.GetRequiredService<IApiCredentialProvider>();

		ApiCredentialResult[] results = await Task.WhenAll(Enumerable.Range(0, 8).Select(index
			=> credentials.GetCredentialAsync(index % 2 == 0 ? _api : reports, TestContext.Current.CancellationToken).AsTask())).ConfigureAwait(true);

		// The identity provider revokes the whole sign-in when a rotated token comes back.
		Assert.All(results, static result => Assert.False(result.SignInRequired));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ACallThatWaitedWhileTheSignInEnded_GetsNoToken()
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync([_api]).ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();
		await browser.NavigateAsync("/authentication/login?returnUrl=%2Ftest%2Fwhoami").ConfigureAwait(true);

		await using AsyncServiceScope circuit = host.App.Services.CreateAsyncScope();
		Authenticate(circuit, host.LastUser!);
		IApiCredentialProvider credentials = circuit.ServiceProvider.GetRequiredService<IApiCredentialProvider>();
		// From here on the sign-in holds an access token of the API that is still valid.
		ApiCredentialResult before = await credentials.GetCredentialAsync(_api, TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.False(before.SignInRequired);

		UiUserSessionStore sessions = host.App.Services.GetRequiredService<UiUserSessionStore>();
		Assert.True(sessions.TryGet(host.LastUser!, out UiUserSession? session));
		// As while another call of the same sign-in has its turn, during which the sign-in ends.
		await session.RefreshGate.WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		Task<ApiCredentialResult> waiting = credentials.GetCredentialAsync(_api, TestContext.Current.CancellationToken).AsTask();
		sessions.Remove(session);
		session.RefreshGate.Release();

		Assert.True((await waiting.ConfigureAwait(true)).SignInRequired);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AfterSigningOutElsewhere_AnOpenCircuitTurnsAnonymous()
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync(
			options: static options => options.SessionRevalidationInterval = TimeSpan.FromMilliseconds(100)).ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();
		await browser.NavigateAsync("/authentication/login?returnUrl=%2Ftest%2Fwhoami").ConfigureAwait(true);

		await using AsyncServiceScope circuit = host.App.Services.CreateAsyncScope();
		AuthenticationStateProvider provider = circuit.ServiceProvider.GetRequiredService<AuthenticationStateProvider>();
		TaskCompletionSource<ClaimsPrincipal> changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Authenticate(circuit, host.LastUser!);
		provider.AuthenticationStateChanged += state => _ = ReportAsync(state, changed);

		await SignOutAsync(browser).ConfigureAwait(true);

		ClaimsPrincipal user = await changed.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.NotEqual(true, user.Identity?.IsAuthenticated);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheSignOutConfirmation_IsNotCachedAndLogsNoWarning()
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync().ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();
		await browser.NavigateAsync("/authentication/login?returnUrl=%2Ftest%2Fwhoami").ConfigureAwait(true);
		int before = host.Warnings.Entries.Count;

		using HttpRequestMessage request = new(HttpMethod.Get, new Uri($"{SignInTestHost.ORIGIN}/authentication/logout"));
		using HttpResponseMessage response = await browser.SendAsync(request).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.True(response.Headers.CacheControl?.NoStore);
		Assert.Empty(host.Warnings.Entries.Skip(before));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SigningOutWithoutAnAntiForgeryToken_IsRefused()
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync().ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();
		await browser.NavigateAsync("/authentication/login?returnUrl=%2Ftest%2Fwhoami").ConfigureAwait(true);

		using HttpRequestMessage request = new(HttpMethod.Post, new Uri($"{SignInTestHost.ORIGIN}/authentication/logout"))
		{
			Content = new FormUrlEncodedContent([]),
		};
		using HttpResponseMessage response = await browser.SendAsync(request).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
		(_, string body, _) = await browser.NavigateAsync("/test/whoami").ConfigureAwait(true);
		Assert.NotEqual("anonymous", body);
		Assert.Equal(0, host.IdentityProvider.RevocationCount);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SigningOut_RevokesTheRefreshTokenAndEndsTheSessionAtTheIdentityProvider()
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync([_api]).ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();
		await browser.NavigateAsync("/authentication/login?returnUrl=%2Ftest%2Fwhoami").ConfigureAwait(true);
		ClaimsPrincipal user = host.LastUser!;

		List<Uri> visited = await SignOutAsync(browser).ConfigureAwait(true);

		Assert.Contains(visited, static address => address.AbsolutePath == "/connect/endsession");
		Assert.Equal(1, host.IdentityProvider.RevocationCount);
		Assert.NotEmpty(Assert.Single(host.IdentityProvider.EndSessionHints));
		(_, string body, _) = await browser.NavigateAsync("/test/whoami").ConfigureAwait(true);
		Assert.Equal("anonymous", body);

		// Nor does anything that still holds the principal get a token.
		await using AsyncServiceScope circuit = host.App.Services.CreateAsyncScope();
		Authenticate(circuit, user);
		ApiCredentialResult credential = await circuit.ServiceProvider.GetRequiredService<IApiCredentialProvider>()
			.GetCredentialAsync(_api, TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.True(credential.SignInRequired);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WhenTheSignInEnds_AnOpenCircuitTurnsAnonymousAtOnce()
	{
		// With the default interval of a minute between two checks.
		await using SignInTestHost host = await SignInTestHost.StartAsync().ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();
		await browser.NavigateAsync(SIGN_IN).ConfigureAwait(true);

		await using AsyncServiceScope circuit = host.App.Services.CreateAsyncScope();
		AuthenticationStateProvider provider = circuit.ServiceProvider.GetRequiredService<AuthenticationStateProvider>();
		TaskCompletionSource<ClaimsPrincipal> changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Authenticate(circuit, host.LastUser!);
		provider.AuthenticationStateChanged += state => _ = ReportAsync(state, changed);

		await SignOutAsync(browser).ConfigureAwait(true);

		ClaimsPrincipal user = await changed.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.NotEqual(true, user.Identity?.IsAuthenticated);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SigningInAgain_EndsTheEarlierSignInAndRevokesItsRefreshToken()
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync([_api]).ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();
		await browser.NavigateAsync(SIGN_IN).ConfigureAwait(true);
		ClaimsPrincipal earlier = host.LastUser!;

		(_, string whoami, _) = await browser.NavigateAsync(SIGN_IN).ConfigureAwait(true);

		Assert.NotEqual("anonymous", whoami);
		Assert.Equal(1, host.IdentityProvider.RevocationCount);
		Assert.True(await RequiresSignInAsync(host, earlier).ConfigureAwait(true));
		Assert.False(await RequiresSignInAsync(host, host.LastUser!).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ASignInOlderThanTheMaximumLifetime_MustSignInAgainHoweverActiveItWas()
	{
		ShiftedClock clock = new();
		await using SignInTestHost host = await SignInTestHost.StartAsync([_api], accessTokenLifetime: TimeSpan.FromDays(1), clock: clock).ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();
		await browser.NavigateAsync(SIGN_IN).ConfigureAwait(true);
		ClaimsPrincipal user = host.LastUser!;

		clock.Advance(TimeSpan.FromHours(5));
		// A request that renews the cookie, and a call of a circuit.
		(_, string halfway, _) = await browser.NavigateAsync("/test/whoami").ConfigureAwait(true);
		Assert.NotEqual("anonymous", halfway);
		Assert.False(await RequiresSignInAsync(host, user).ConfigureAwait(true));

		// Nine hours after signing in, past the default of eight; the last use is four hours old, within the idle timeout.
		clock.Advance(TimeSpan.FromHours(4));

		Assert.True(await RequiresSignInAsync(host, user).ConfigureAwait(true));
		(_, string after, _) = await browser.NavigateAsync("/test/whoami").ConfigureAwait(true);
		Assert.Equal("anonymous", after);

		// Revoked without anybody waiting for it.
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(30));

		while (host.IdentityProvider.RevocationCount == 0)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(50), limit.Token).ConfigureAwait(true);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WhenTheHostSignsTheUserOutItself_TheSignInEnds()
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync([_api]).ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();
		await browser.NavigateAsync(SIGN_IN).ConfigureAwait(true);
		ClaimsPrincipal user = host.LastUser!;

		await browser.NavigateAsync("/test/sign-out").ConfigureAwait(true);

		Assert.Equal(1, host.IdentityProvider.RevocationCount);
		Assert.True(await RequiresSignInAsync(host, user).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AFrontChannelSignOutThatCarriesTheCookie_EndsTheSignIn()
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync([_api]).ConfigureAwait(true);
		using TestBrowser browser = host.CreateBrowser();
		await browser.NavigateAsync(SIGN_IN).ConfigureAwait(true);
		ClaimsPrincipal user = host.LastUser!;

		await browser.NavigateAsync("/signout-oidc").ConfigureAwait(true);

		Assert.Equal(1, host.IdentityProvider.RevocationCount);
		Assert.True(await RequiresSignInAsync(host, user).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AFrontChannelSignOutWithoutACookie_EndsOnlyTheSignInOfTheNamedProviderSession()
	{
		await using SignInTestHost host = await SignInTestHost.StartAsync([_api]).ConfigureAwait(true);
		host.IdentityProvider.SessionId = "provider-session";
		using TestBrowser browser = host.CreateBrowser();
		await browser.NavigateAsync(SIGN_IN).ConfigureAwait(true);
		ClaimsPrincipal user = host.LastUser!;
		// As a frame of an identity provider on another site, which sends none of the application's cookies.
		using TestBrowser frame = host.CreateBrowser();

		await frame.NavigateAsync("/signout-oidc?iss=https%3A%2F%2Flocal-test-idp&sid=another-session").ConfigureAwait(true);
		await frame.NavigateAsync("/signout-oidc?iss=https%3A%2F%2Fanother-idp&sid=provider-session").ConfigureAwait(true);
		bool endedByOthers = await RequiresSignInAsync(host, user).ConfigureAwait(true);
		await frame.NavigateAsync("/signout-oidc?iss=https%3A%2F%2Flocal-test-idp&sid=provider-session").ConfigureAwait(true);

		Assert.False(endedByOthers);
		Assert.True(await RequiresSignInAsync(host, user).ConfigureAwait(true));
		Assert.Equal(1, host.IdentityProvider.RevocationCount);
	}

	internal static async Task<List<Uri>> SignOutAsync(TestBrowser browser)
	{
		(HttpStatusCode status, string page, _) = await browser.NavigateAsync("/authentication/logout").ConfigureAwait(true);
		Assert.Equal(HttpStatusCode.OK, status);
		Match field = Regex.Match(page, "<input type=\"hidden\" name=\"(?<name>[^\"]+)\" value=\"(?<value>[^\"]+)\"", RegexOptions.None, TimeSpan.FromSeconds(5));
		Assert.True(field.Success, page);

		using HttpRequestMessage request = new(HttpMethod.Post, new Uri($"{SignInTestHost.ORIGIN}/authentication/logout"))
		{
			Content = new FormUrlEncodedContent(
			[
				new KeyValuePair<string?, string?>(WebUtility.HtmlDecode(field.Groups["name"].Value), WebUtility.HtmlDecode(field.Groups["value"].Value)),
			]),
		};
		(HttpResponseMessage response, List<Uri> visited) = await browser.FollowAsync(request).ConfigureAwait(true);
		response.Dispose();

		return visited;
	}

	// Whether a circuit that still holds this principal gets no token any more.
	private static async Task<bool> RequiresSignInAsync(SignInTestHost host, ClaimsPrincipal user)
	{
		await using AsyncServiceScope circuit = host.App.Services.CreateAsyncScope();
		Authenticate(circuit, user);
		ApiCredentialResult credential = await circuit.ServiceProvider.GetRequiredService<IApiCredentialProvider>()
			.GetCredentialAsync(_api, TestContext.Current.CancellationToken).ConfigureAwait(true);

		return credential.SignInRequired;
	}

	private static void Authenticate(AsyncServiceScope circuit, ClaimsPrincipal user)
		=> ((IHostEnvironmentAuthenticationStateProvider)circuit.ServiceProvider.GetRequiredService<AuthenticationStateProvider>())
			.SetAuthenticationState(Task.FromResult(new AuthenticationState(user)));

	private static async Task ReportAsync(Task<AuthenticationState> state, TaskCompletionSource<ClaimsPrincipal> changed)
		=> changed.TrySetResult((await state.ConfigureAwait(true)).User);
}
