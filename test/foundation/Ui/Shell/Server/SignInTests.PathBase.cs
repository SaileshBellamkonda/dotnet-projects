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

public sealed partial class SignInTests
{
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
}
