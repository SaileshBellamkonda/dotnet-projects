// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Claims;
using System.Text.Encodings.Web;

using GoldBull.Ui.Shell.Server;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Dashboards.Ui.Server.Tests;

// The shell's server with the dashboards on it. The sign-in is a header, in place of the cookie the shell would read.
internal sealed class DashboardTestHost : IAsyncDisposable
{
	public const string ISSUER = "https://idp.test";

	private const string SCHEME = "test-header";

	private readonly WebApplication _app;

	private DashboardTestHost(WebApplication app) => _app = app;

	public IServiceProvider Services => _app.Services;

	public static WebApplicationBuilder CreateBuilder(Action<IServiceCollection>? services = null, bool store = true)
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
		{
			EnvironmentName = "Testing",
			ApplicationName = typeof(DashboardTestHost).Assembly.GetName().Name,
			ContentRootPath = AppContext.BaseDirectory,
		});
		builder.Logging.ClearProviders();
		builder.WebHost.UseTestServer();
		builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
		builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
		{
			["Authentication:Mode"] = "Oidc",
			["Authentication:Oidc:Authority"] = "https://idp.test/",
			["Authentication:Oidc:ClientId"] = "ui-test",
			["Authentication:Oidc:ClientSecret"] = "test-secret",
		});
		builder.AddUiShellServer();
		builder.Services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, HeaderSignIn>(SCHEME, configureOptions: null);
		builder.Services.PostConfigure<AuthenticationOptions>(static options => options.DefaultAuthenticateScheme = SCHEME);

		if (store)
		{
			builder.Services.AddSingleton<IDashboardStore, InMemoryDashboardStore>();
		}

		builder.AddDashboardsServer(static options => options.ShareWithEveryoneRole = "publisher");
		services?.Invoke(builder.Services);

		return builder;
	}

	public static async Task<DashboardTestHost> StartAsync(Action<IServiceCollection>? services = null)
	{
		WebApplication app = CreateBuilder(services).Build();
		app.MapGet("/not-found", static () => Results.Text("not-found page"));
		app.MapUiShellServer<TestDocument>();
		app.MapDashboardsEndpoints();
		await app.StartAsync(Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		return new DashboardTestHost(app);
	}

	// A browser of one user, or of nobody.
	public HttpClient Client(string? user, bool antiForgery = true)
	{
		HttpClient client = _app.GetTestClient();

		if (user is not null)
		{
			client.DefaultRequestHeaders.Add("X-Test-User", user);
		}

		if (antiForgery)
		{
			client.DefaultRequestHeaders.Add("X-UI-CSRF", "1");
		}

		return client;
	}

	public ValueTask DisposeAsync() => _app.DisposeAsync();

	[SuppressMessage("Performance", "CA1812", Justification = "Created by the authentication system.")]
	private sealed class HeaderSignIn(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
		: AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
	{
		protected override Task<AuthenticateResult> HandleAuthenticateAsync()
		{
			string user = Request.Headers["X-Test-User"].ToString();

			if (user.Length == 0)
			{
				return Task.FromResult(AuthenticateResult.NoResult());
			}

			ClaimsIdentity identity = new([new Claim("sub", user, ClaimValueTypes.String, ISSUER)], SCHEME, "sub", "role");

			return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SCHEME)));
		}
	}

	[SuppressMessage("Performance", "CA1812", Justification = "A root component of the mapped test host.")]
	private sealed class TestDocument : Microsoft.AspNetCore.Components.IComponent
	{
		public void Attach(RenderHandle renderHandle)
		{
		}

		public Task SetParametersAsync(ParameterView parameters) => Task.CompletedTask;
	}
}
