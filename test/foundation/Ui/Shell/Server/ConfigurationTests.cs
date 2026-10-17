// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ui.Shell.Server.SignIn;

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// The configuration of the sign-in: what stops a host from starting, and the fixed user of development.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The browser owns the handler it is given.")]
public sealed class ConfigurationTests
{
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("None")]
	[InlineData("1")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AMissingOrUnknownMode_StopsTheHost(string? mode)
	{
		WebApplicationBuilder builder = Builder(Environments.Development, ("Authentication:Mode", mode));

		InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => builder.AddUiShellServer());

		Assert.Contains("Authentication:Mode", error.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Production")]
	[InlineData("Staging")]
	[InlineData("Testing")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheDevelopmentMode_StopsAHostOutsideDevelopment(string environment)
	{
		WebApplicationBuilder builder = Builder(environment, ("Authentication:Mode", "Development"));

		InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => builder.AddUiShellServer());

		Assert.Contains("Development environment only", error.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Authentication:Oidc:Authority")]
	[InlineData("Authentication:Oidc:ClientId")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnIncompleteIdentityProvider_StopsTheHost(string missing)
	{
		(string Key, string? Value)[] settings =
		[
			("Authentication:Mode", "Oidc"),
			("Authentication:Oidc:Authority", "https://identity.test"),
			("Authentication:Oidc:ClientId", "ui"),
		];
		WebApplicationBuilder builder = Builder(Environments.Production, [.. settings.Where(setting => setting.Key != missing)]);

		InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => builder.AddUiShellServer());

		Assert.Contains(missing, error.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnUnknownRenderMode_StopsTheHost()
	{
		WebApplicationBuilder builder = Builder(Environments.Development, ("Authentication:Mode", "Development"), ("Ui:RenderMode", "Auto"));

		InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => builder.AddUiShellServer());

		Assert.Contains("Ui:RenderMode", error.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AddingTheServerTwice_Fails()
	{
		WebApplicationBuilder builder = Builder(Environments.Development, ("Authentication:Mode", "Development"));
		builder.AddUiShellServer();

		Assert.Throws<InvalidOperationException>(() => builder.AddUiShellServer());
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheDevelopmentMode_SignsInAFixedUserAndForwardsWithoutAToken()
	{
		await using UpstreamApi upstream = await UpstreamApi.StartAsync().ConfigureAwait(true);
		WebApplicationBuilder builder = Builder(Environments.Development, ("Authentication:Mode", "Development"));
		builder.AddUiShellServer();
		builder.Services.AddSingleton(new UiDownstreamApi("orders") { ServerBaseAddress = upstream.Address });
		await using WebApplication app = builder.Build();
		app.MapGet("/test/whoami", static (HttpContext context) => Results.Text(context.User.Identity?.Name ?? "anonymous"));
		app.MapUiShellServer<TestDocument>();
		await app.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		TestServer server = app.GetTestServer();
		server.BaseAddress = new Uri(SignInTestHost.ORIGIN);
		using TestBrowser browser = new(server.CreateHandler());

		(_, string whoami, _) = await browser.NavigateAsync("/test/whoami").ConfigureAwait(true);
		using HttpRequestMessage request = TestBrowser.ForwarderRequest("/_api/orders/items");
		using HttpResponseMessage response = await browser.SendAsync(request).ConfigureAwait(true);
		(_, _, List<Uri> visited) = await browser.NavigateAsync("/authentication/login?returnUrl=%2F%2Fevil.test").ConfigureAwait(true);

		Assert.Equal("Developer", whoami);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);
		Assert.DoesNotContain("Authorization", Assert.Single(upstream.Requests).Headers.Keys, StringComparer.OrdinalIgnoreCase);
		Assert.All(visited, static address => Assert.Equal("app.test", address.Host));
		Assert.Equal("/", visited[^1].AbsolutePath);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WithSeveralApisBehindSignIn_OneWithoutScopesOrAResource_StopsTheHost()
	{
		await using WebApplication app = BuildBehindSignIn(
			new UiDownstreamApi("orders") { Scopes = ["orders.read"] },
			new UiDownstreamApi("reports"));

		InvalidOperationException error = Assert.Throws<InvalidOperationException>(() => app.MapUiShellServer<TestDocument>());

		Assert.Contains("'reports'", error.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("'orders'", error.Message, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task OneApiWithoutScopes_AndSeveralThatEachNarrowTheirToken_AreAllowed()
	{
		await using WebApplication single = BuildBehindSignIn(new UiDownstreamApi("orders"));
		await using WebApplication several = BuildBehindSignIn(
			new UiDownstreamApi("orders") { Scopes = ["orders.read"] },
			new UiDownstreamApi("reports") { Resource = "urn:reports" });

		Assert.Null(Record.Exception(() => single.MapUiShellServer<TestDocument>()));
		Assert.Null(Record.Exception(() => several.MapUiShellServer<TestDocument>()));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheDevelopmentMode_HasNoTokenAndAllowsSeveralApisWithoutScopes()
	{
		WebApplicationBuilder builder = Builder(Environments.Development, ("Authentication:Mode", "Development"));
		builder.AddUiShellServer();
		builder.Services.AddSingleton(new UiDownstreamApi("orders"));
		builder.Services.AddSingleton(new UiDownstreamApi("reports"));
		await using WebApplication app = builder.Build();

		Assert.Null(Record.Exception(() => app.MapUiShellServer<TestDocument>()));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheSettings_NeverPrintTheClientSecret()
	{
		WebApplicationBuilder builder = Builder(
			Environments.Production,
			("Authentication:Mode", "Oidc"),
			("Authentication:Oidc:Authority", "https://identity.test"),
			("Authentication:Oidc:ClientId", "ui"),
			("Authentication:Oidc:ClientSecret", "the-client-secret"));

		UiShellServerSettings settings = UiShellServerSettings.Read(builder.Configuration, "Authentication");

		Assert.DoesNotContain("the-client-secret", settings.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("the-client-secret", settings.Oidc!.ToString(), StringComparison.Ordinal);
		Assert.Contains("https://identity.test", settings.Oidc.ToString(), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Cookie")]
	[InlineData("authorization")]
	[InlineData("Proxy-Authorization")]
	[InlineData("X-API-Key")]
	[InlineData("Forwarded")]
	[InlineData("Host")]
	[InlineData("X-UI-CSRF")]
	[InlineData("X-Forwarded-User")]
	[InlineData("X-Original-URL")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AHostThatAsksToForwardWhoCalls_DoesNotStart(string header)
	{
		WebApplicationBuilder builder = Builder(Environments.Development, ("Authentication:Mode", "Development"));
		builder.AddUiShellServer();
		builder.Services.Configure<UiShellServerOptions>(options => options.ForwarderAdditionalRequestHeaders.Add(header));
		await using WebApplication app = builder.Build();

		OptionsValidationException error = await Assert
			.ThrowsAsync<OptionsValidationException>(() => app.StartAsync(TestContext.Current.CancellationToken))
			.ConfigureAwait(true);

		Assert.Contains(nameof(UiShellServerOptions.ForwarderAdditionalRequestHeaders), error.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("Development")]
	[InlineData("Oidc")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheAntiforgeryCookie_IsSecureWhenTheRequestIs(string mode)
	{
		ArgumentNullException.ThrowIfNull(mode);

		// Not "always", so that a local run over plain http works; not "none", the framework's default, which never marks it.
		WebApplicationBuilder builder = mode == "Oidc"
			? Builder(Environments.Production, ("Authentication:Mode", "Oidc"), ("Authentication:Oidc:Authority", "https://identity.test"), ("Authentication:Oidc:ClientId", "ui"))
			: Builder(Environments.Development, ("Authentication:Mode", "Development"));
		builder.AddUiShellServer();
		using WebApplication app = builder.Build();

		CookieSecurePolicy policy = app.Services.GetRequiredService<IOptions<AntiforgeryOptions>>().Value.Cookie.SecurePolicy;

		Assert.Equal(CookieSecurePolicy.SameAsRequest, policy);
	}

	private static WebApplication BuildBehindSignIn(params UiDownstreamApi[] apis)
	{
		WebApplicationBuilder builder = Builder(
			Environments.Production,
			("Authentication:Mode", "Oidc"),
			("Authentication:Oidc:Authority", "https://identity.test"),
			("Authentication:Oidc:ClientId", "ui"));
		builder.AddUiShellServer();

		foreach (UiDownstreamApi api in apis)
		{
			builder.Services.AddSingleton(api);
		}

		return builder.Build();
	}

	private static WebApplicationBuilder Builder(string environment, params (string Key, string? Value)[] settings)
	{
		WebApplicationBuilder builder = SignInTestHost.CreateBuilder(environment);
		builder.Configuration.AddInMemoryCollection(settings.Select(static setting => new KeyValuePair<string, string?>(setting.Key, setting.Value)));

		return builder;
	}
}
