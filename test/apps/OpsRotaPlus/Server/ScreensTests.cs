// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Http.Headers;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;

namespace GoldBull.Apps.OpsRotaPlus.Server;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "The test resumes on the context of the test.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host disposes the clients it created.")]
public sealed class ScreensTests
{
	private const string API = "/opsrotaplus/v1";

	[Fact]
	public async Task WithoutASignIn_AScreenGoesToTheIdentityProvider()
	{
		await using TestSignIn signIn = new();
		await using ServerFactory host = Host(signIn);
		using HttpClient client = Client(host);

		using HttpResponseMessage answer = await client.GetAsync(Relative("/opsrotaplus/alerts"), TestContext.Current.CancellationToken);

		Assert.Equal(HttpStatusCode.Redirect, answer.StatusCode);
		Assert.StartsWith(signIn.Authority.AbsoluteUri + "connect/authorize?", answer.Headers.Location!.AbsoluteUri, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("/opsrotaplus/alerts", TestSignIn.ALL_SCOPES, HttpStatusCode.OK)]
	[InlineData("/opsrotaplus/automation-rules", TestSignIn.ALL_SCOPES, HttpStatusCode.OK)]
	[InlineData("/opsrotaplus/alerts", "opsrotaplus.read", HttpStatusCode.OK)]
	[InlineData("/opsrotaplus/automation-rules", "opsrotaplus.read", HttpStatusCode.Forbidden)]
	[InlineData("/opsrotaplus/alerts", "api://rota/opsrotaplus.read", HttpStatusCode.OK)]
	public async Task ASignedInUser_GetsTheScreensTheirScopesAllow(string screen, string scopes, HttpStatusCode expected)
	{
		await using TestSignIn signIn = new();
		await using ServerFactory host = Host(signIn, scopes);
		using HttpClient browser = await signIn.SignInAsync(host);

		using HttpResponseMessage answer = await browser.GetAsync(Relative(screen), TestContext.Current.CancellationToken);

		Assert.Equal(expected, answer.StatusCode);
	}

	// A cookie travels with requests that other sites make the browser send, so it must open no route of the API.
	[Fact]
	public async Task TheSignInCookieAlone_AuthorizesNoApiRoute()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		await using TestSignIn signIn = new();
		await using ServerFactory host = Host(signIn);
		using HttpClient browser = await signIn.SignInAsync(host);
		RouteEndpoint[] secured = [.. host.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
			.Where(static endpoint => endpoint.RoutePattern.RawText!.StartsWith(API, StringComparison.Ordinal)
				&& endpoint.Metadata.GetMetadata<IAllowAnonymous>() is null)];
		List<string> open = [];

		foreach (RouteEndpoint endpoint in secured)
		{
			string path = string.Join('/', endpoint.RoutePattern.RawText!.Split('/').Select(static segment => segment switch
			{
				_ when segment.StartsWith("{documentName}", StringComparison.Ordinal) => "opsrotaplus.json",
				_ when segment.StartsWith('{') => "11111111-2222-3333-4444-555555555555",
				_ => segment,
			}));
			string method = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods[0] ?? "GET";
			using HttpRequestMessage request = new(new HttpMethod(method), Relative(path));
			request.Headers.Add("X-UiApi", "1");
			using HttpResponseMessage answer = await browser.SendAsync(request, cancellationToken);

			if (answer.StatusCode != HttpStatusCode.Unauthorized)
			{
				open.Add($"{method} {path} answered {(int)answer.StatusCode}");
			}
		}

		Assert.True(secured.Length > 30, $"Only {secured.Length} secured routes were found.");
		Assert.Empty(open);
	}

	[Fact]
	public async Task ABearerToken_StillOpensTheApi()
	{
		await using TestSignIn signIn = new();
		await using ServerFactory host = Host(signIn);
		using HttpClient client = Client(host);
		client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await signIn.TokenAsync("opsrotaplus.read"));

		using HttpResponseMessage answer = await client.GetAsync(Relative(API + "/openapi/opsrotaplus.json"), TestContext.Current.CancellationToken);

		Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
	}

	// The shell shows a page for a failed request. A caller of the API must go on getting problem details.
	[Theory]
	[InlineData(API + "/groups", false, HttpStatusCode.Unauthorized)]
	[InlineData(API + "/nothing", false, HttpStatusCode.NotFound)]
	[InlineData(API + "/groups", true, HttpStatusCode.InternalServerError)]
	public async Task AFailedApiRequest_AnswersProblemDetails(string path, bool authorized, HttpStatusCode expected)
	{
		await using TestSignIn signIn = new();
		await using ServerFactory host = Host(signIn);
		using HttpClient client = Client(host);
		if (authorized)
		{
			client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", await signIn.TokenAsync());
		}

		using HttpResponseMessage answer = await client.GetAsync(Relative(path), TestContext.Current.CancellationToken);

		Assert.Equal(expected, answer.StatusCode);
		Assert.Equal("application/problem+json", answer.Content.Headers.ContentType?.MediaType);
	}

	[Theory]
	[InlineData(API + "/calendar/not-a-token.ics")]
	[InlineData(API + "/ack/not-a-token")]
	public async Task AnAnonymousRoute_IsNotSentToSignIn(string path)
	{
		await using TestSignIn signIn = new();
		await using ServerFactory host = Host(signIn);
		using HttpClient client = Client(host);

		using HttpResponseMessage answer = await client.GetAsync(Relative(path), TestContext.Current.CancellationToken);

		Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode);
		Assert.Null(answer.Headers.Location);
	}

	[Fact]
	public async Task WithTheScreensOff_NothingButTheApiIsServed()
	{
		Dictionary<string, string?> settings = ServerFactory.ValidSettings();
		foreach (string key in settings.Keys.Where(static key => key.StartsWith("Authentication:Oidc", StringComparison.Ordinal)
			|| key.StartsWith("OpsRotaPlusApi:", StringComparison.Ordinal) || key == "Authentication:Mode").ToArray())
		{
			settings.Remove(key);
		}

		settings["OpsRotaPlus:Screens:Enabled"] = "false";
		await using ServerFactory host = new(settings);
		using HttpClient client = Client(host);

		using HttpResponseMessage screen = await client.GetAsync(Relative("/opsrotaplus"), TestContext.Current.CancellationToken);
		using HttpResponseMessage api = await client.GetAsync(Relative(API + "/groups"), TestContext.Current.CancellationToken);

		Assert.Equal(HttpStatusCode.NotFound, screen.StatusCode);
		Assert.Equal(HttpStatusCode.Unauthorized, api.StatusCode);
	}

	private static ServerFactory Host(TestSignIn signIn, string scopes = TestSignIn.ALL_SCOPES)
	{
		Dictionary<string, string?> settings = ServerFactory.ValidSettings();
		signIn.Configure(settings, scopes);

		return new ServerFactory(settings, services: signIn.Configure);
	}

	private static HttpClient Client(ServerFactory host) =>
		host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

	private static Uri Relative(string path) => new(path, UriKind.Relative);
}
