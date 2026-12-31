// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.DashboardHost.Client;

/// <summary>
/// The start of the application in the browser, used by the WebAssembly render mode. The dashboards are read and saved
/// through the host.
/// </summary>
internal sealed class Program
{
	[SuppressMessage("Style", "VSTHRD200:Use \"Async\" suffix for async methods", Justification = "Cannot suffix a Main function with Async")]
	private static async Task Main(string[] args)
	{
		WebAssemblyHostBuilder builder = WebAssemblyHostBuilder.CreateDefault(args);

		builder.Services.AddUiShell(static o =>
		{
			o.ProductName = "Contoso Insights";
			o.StartPage = "dashboards";
		});
		builder.Services.AddUiShellWebAssembly();
		builder.Services.AddDashboardsUi();
		builder.Services.AddDashboardsBrowserCatalog();
		builder.Services.AddSingleton<IDataSource, SampleDataSource>();

		await builder.Build().RunAsync().ConfigureAwait(false);
	}
}
