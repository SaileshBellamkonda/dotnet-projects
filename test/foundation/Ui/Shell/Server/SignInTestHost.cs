// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;
using System.Security.Cryptography;
using System.Threading.Channels;

using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.Tokens;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// A host of the server half of the shell on an in-memory server, signing in against a real identity provider that
/// listens on a local port.
/// </summary>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host, or the browser it creates, owns what is created here.")]
internal sealed class SignInTestHost : IAsyncDisposable
{
	/// <summary>The origin of the hosted application; https, so that its secure cookies travel.</summary>
	public const string ORIGIN = "https://app.test";

	private readonly RSA _rsa;

	private SignInTestHost(RSA rsa, LocalTestIdentityProvider identityProvider, WebApplication app)
	{
		_rsa = rsa;
		IdentityProvider = identityProvider;
		App = app;
	}

	/// <summary>Gets the identity provider.</summary>
	public LocalTestIdentityProvider IdentityProvider { get; }

	/// <summary>Gets the hosted application.</summary>
	public WebApplication App { get; }

	/// <summary>Gets the user of the latest request to <c>/test/whoami</c>.</summary>
	public ClaimsPrincipal? LastUser { get; private set; }

	/// <summary>Gets what the application logged at warning level or above.</summary>
	public WarningLog Warnings { get; private init; } = new();

	/// <summary>Gets the paths of the requests the application has finished, in order of finishing.</summary>
	public Channel<string> FinishedRequests { get; } = Channel.CreateUnbounded<string>();

	/// <summary>Starts an application in OpenID Connect mode.</summary>
	/// <param name="apis">The downstream APIs to register.</param>
	/// <param name="pathBase">The path base, or empty for none.</param>
	/// <param name="options">Changes the timings of the server half.</param>
	/// <param name="accessTokenLifetime">The lifetime of the access tokens; short ones are refreshed on every call.</param>
	/// <param name="clock">The clock of the host, or <see langword="null"/> for the system clock.</param>
	/// <param name="services">Changes the registrations of the host after the shell's own, or <see langword="null"/>.</param>
	/// <returns>The started host.</returns>
	public static async Task<SignInTestHost> StartAsync(
		IReadOnlyList<UiDownstreamApi>? apis = null,
		string pathBase = "",
		Action<UiShellServerOptions>? options = null,
		TimeSpan? accessTokenLifetime = null,
		TimeProvider? clock = null,
		Action<IServiceCollection>? services = null)
	{
		RSA rsa = RSA.Create(2048);
		LocalTestIdentityProvider identityProvider = new() { AccessTokenLifetime = accessTokenLifetime ?? TimeSpan.FromSeconds(30), RequireProofKey = true };
		Uri authority = identityProvider.StartOnRealKestrelServer(new RsaSecurityKey(rsa) { KeyId = "test-key" }, "https://local-test-idp", "default-api");

		WebApplicationBuilder builder = CreateBuilder("Testing");
		builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
		{
			["Authentication:Mode"] = "Oidc",
			["Authentication:Oidc:Authority"] = authority.AbsoluteUri,
			["Authentication:Oidc:ClientId"] = "ui-test",
			["Authentication:Oidc:ClientSecret"] = "test-secret",
			["Authentication:Oidc:Scope"] = "openid profile",
		});
		builder.AddUiShellServer();
		WarningLog warnings = new();
		builder.Logging.AddProvider(warnings);
		// The test identity provider listens on plain http.
		builder.Services.Configure<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme, static oidc => oidc.RequireHttpsMetadata = false);

		foreach (UiDownstreamApi api in apis ?? [])
		{
			builder.Services.AddSingleton(api);
		}

		if (options is not null)
		{
			builder.Services.Configure(options);
		}

		if (clock is not null)
		{
			builder.Services.AddSingleton(clock);
		}

		services?.Invoke(builder.Services);

		WebApplication app = builder.Build();

		if (pathBase.Length > 0)
		{
			app.UsePathBase(pathBase);
			app.UseRouting();
		}

		SignInTestHost host = new(rsa, identityProvider, app) { Warnings = warnings };

		app.Use(async (context, next) =>
		{
			try
			{
				await next(context).ConfigureAwait(false);
			}
			finally
			{
				host.FinishedRequests.Writer.TryWrite(context.Request.Path.Value ?? string.Empty);
			}
		});
		app.MapGet("/test/whoami", (HttpContext context) =>
		{
			host.LastUser = context.User;
			return Results.Text(context.User.Identity?.IsAuthenticated == true ? context.User.Identity.Name ?? "unnamed" : "anonymous");
		});
		// A sign-out of the host's own, past the shell's endpoint.
		app.MapGet("/test/sign-out", static async (HttpContext context) =>
		{
			await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme).ConfigureAwait(false);
			return Results.Text("signed out");
		});
		// Stand-ins for the pages a shell has at these addresses, so that a replaced error response shows.
		app.MapGet("/not-found", static () => Results.Text("not-found page"));
		app.MapGet("/error", static () => Results.Text("error page"));
		app.MapUiShellServer<TestDocument>();

		await app.StartAsync(Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		return host;
	}

	/// <summary>Creates the builder of an application on an in-memory server.</summary>
	/// <param name="environment">The environment name.</param>
	/// <returns>The builder.</returns>
	public static WebApplicationBuilder CreateBuilder(string environment)
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
		{
			EnvironmentName = environment,
			ApplicationName = typeof(SignInTestHost).Assembly.GetName().Name,
			ContentRootPath = AppContext.BaseDirectory,
		});
		builder.Logging.ClearProviders();
		builder.WebHost.UseTestServer();
		builder.Services.AddSingleton<IStartupFilter, RawTargetStartupFilter>();
		builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();

		return builder;
	}

	/// <summary>Creates a browser with cookies of its own.</summary>
	/// <returns>The browser.</returns>
	public TestBrowser CreateBrowser()
	{
		TestServer server = App.GetTestServer();
		server.BaseAddress = new Uri(ORIGIN);

		return new TestBrowser(server.CreateHandler());
	}

	/// <inheritdoc/>
	/// <summary>Sets the raw request target of a request that carries it in a header, as Kestrel sets it for every request.</summary>
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the host from the service registration.")]
	private sealed class RawTargetStartupFilter : IStartupFilter
	{
		public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
		{
			ArgumentNullException.ThrowIfNull(next);

			return app =>
			{
				app.Use(static (context, following) =>
				{
					string? target = context.Request.Headers[TestBrowser.RAW_TARGET_HEADER];
					if (target is not null && context.Features.Get<IHttpRequestFeature>() is { } feature)
					{
						feature.RawTarget = target;
					}

					return following();
				});

				next(app);
			};
		}
	}

	public async ValueTask DisposeAsync()
	{
		await App.DisposeAsync().ConfigureAwait(true);
		await IdentityProvider.DisposeAsync().ConfigureAwait(true);
		_rsa.Dispose();
	}
}
