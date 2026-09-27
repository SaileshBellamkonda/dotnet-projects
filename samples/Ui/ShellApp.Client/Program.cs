// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.ShellApp.Client;

/// <summary>
/// The start of the application in the browser, used by the WebAssembly render mode. It registers the shell and the
/// modules as the host does.
/// </summary>
internal sealed class Program
{
	[SuppressMessage("Style", "VSTHRD200:Use \"Async\" suffix for async methods", Justification = "Cannot suffix a Main function with Async")]
	private static async Task Main(string[] args)
	{
		WebAssemblyHostBuilder builder = WebAssemblyHostBuilder.CreateDefault(args);

		builder.Services.AddUiShell(static o =>
		{
			o.ProductName = "Contoso Ops";
			o.StartPage = "workflow";
		});
		builder.Services.AddUiShellWebAssembly();
		builder.Services.AddUiModule(new UiModule("contoso", typeof(Program).Assembly) { NavItems = [new("Reports", "reports")] });
		builder.Services.AddWorkflowUi(builder.Configuration);
		builder.Services.AddWorkflowApprovalsUi();

		await builder.Build().RunAsync().ConfigureAwait(false);
	}
}
