// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography.X509Certificates;

using GoldBull.Dashboards;
using GoldBull.Dashboards.PostgreSQL;
using GoldBull.Dashboards.Ui;
using GoldBull.Dashboards.Ui.Server;
using GoldBull.Ui.Shell;
using GoldBull.Ui.Shell.Server;
using GoldBull.Workflow.Ui;
using GoldBull.Workflow.Ui.Dashboards;

using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

using Npgsql;

namespace GoldBull.Ui.DashboardHost.Selenium;

/// <summary>
/// A host with the workflow screens and the dashboards over a signed-in user's own token, in the Server render mode.
/// </summary>
internal sealed class SecurityHost : IAsyncDisposable
{
	private readonly WebApplication _app;
	private readonly X509Certificate2 _certificate;

	private SecurityHost(WebApplication app, X509Certificate2 certificate)
	{
		_app = app;
		_certificate = certificate;
	}

	public Uri BaseAddress => new(_app.Urls.First());

	public IDashboardStore Store => _app.Services.GetRequiredService<IDashboardStore>();

	/// <summary>Starts a host whose sign-in asks for the given scopes of the workflow API.</summary>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The returned host owns what is created here.")]
	public static async Task<SecurityHost> StartAsync(SecurityStack stack, string scopes, CancellationToken cancellationToken)
	{
		X509Certificate2 certificate = TestCertificate.CreateForLoopback();
		WebApplicationBuilder builder = WebApplication.CreateBuilder(new WebApplicationOptions
		{
			// Names the static web assets of this test project, which hold the script and the styles of the screens.
			ApplicationName = typeof(SecurityHost).Assembly.GetName().Name,
			ContentRootPath = AppContext.BaseDirectory,
			EnvironmentName = "Development",
		});
		builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
		{
			["Ui:RenderMode"] = "Server",
			["Ui:UseFontCdn"] = "false",
			["Authentication:Mode"] = "Oidc",
			["Authentication:Oidc:Authority"] = stack.Authority.AbsoluteUri,
			["Authentication:Oidc:ClientId"] = "dashboards",
			["Authentication:Oidc:ClientSecret"] = "unused-in-tests",
			["Authentication:Oidc:Scope"] = "openid profile",
			["WorkflowApi:BaseAddress"] = stack.ApiAddress.AbsoluteUri,
			["WorkflowApi:Scopes"] = scopes,
			["WorkflowUi:DefaultTaskHub"] = SecurityStack.HUB,
			["WorkflowUi:BasePath"] = "workflow",
		});
		builder.Logging.SetMinimumLevel(Microsoft.Extensions.Logging.LogLevel.Warning);
		builder.WebHost.ConfigureKestrel(kestrel => kestrel.Listen(IPAddress.Loopback, 0, listen => listen.UseHttps(certificate)));

		builder.Services.AddUiShell(static o =>
		{
			o.ProductName = "Contoso Insights";
			o.StartPage = "dashboards";
		});
		builder.AddUiShellServer("Authentication");
		// The local identity provider listens on plain http, which a real one must not.
		builder.Services.Configure<OpenIdConnectOptions>(OpenIdConnectDefaults.AuthenticationScheme, static oidc => oidc.RequireHttpsMetadata = false);
		builder.Services.AddWorkflowUi(builder.Configuration);
		builder.AddDashboardsServer();
		builder.Services.AddNpgsqlDataSource(stack.ConnectionString);
		builder.Services.AddPostgreSqlDashboardStore(static options => options.Tenant = "security");
		builder.Services.AddDashboardsUi();
		builder.Services.AddWorkflowDashboards();

		WebApplication app = builder.Build();
		app.Services.VerifyUiHost();
		app.MapUiShellServer<ShellDocument>();
		await app.StartAsync(cancellationToken).ConfigureAwait(false);

		return new SecurityHost(app, certificate);
	}

	public async ValueTask DisposeAsync()
	{
		await _app.StopAsync(CancellationToken.None).ConfigureAwait(false);
		await _app.DisposeAsync().ConfigureAwait(false);
		_certificate.Dispose();
	}
}
