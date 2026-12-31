// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ui.DashboardHost.Client;

namespace GoldBull.Ui.DashboardHost;

/// <summary>
/// The host of an application with dashboards only: sign-in as configured under <c>Authentication</c>, the shell, the
/// dashboard screens over the sample data source and a store in memory, in the render mode of <c>Ui:RenderMode</c>.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "WebApplicationFactory<Program> needs to name this type from the test assembly.")]
public sealed class Program
{
	[SuppressMessage("Style", "VSTHRD200:Use \"Async\" suffix for async methods", Justification = "Cannot suffix a Main function with Async")]
	private static async Task Main(string[] args)
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

		// The browser project sets the same shell options.
		builder.Services.AddUiShell(static o =>
		{
			o.ProductName = "Contoso Insights";
			o.StartPage = "dashboards";
		});
		builder.AddUiShellServer("Authentication");
		builder.AddDashboardsServer();
		builder.Services.AddDashboardsUi();
		builder.Services.AddSingleton<IDataSource, SampleDataSource>();
		builder.Services.AddSingleton<IDashboardStore, InMemoryDashboardStore>();

		WebApplication app = builder.Build();

		app.Services.VerifyUiHost();
		app.UseHttpsRedirection();
		app.MapUiShellServer<ShellDocument>();
		// The calls of the screens when they run in the browser.
		app.MapDashboardsEndpoints();

		await app.RunAsync().ConfigureAwait(false);
	}
}
