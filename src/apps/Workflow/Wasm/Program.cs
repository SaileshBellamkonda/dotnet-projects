// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Workflow.Wasm;

/// <summary>
/// The start of the application in the browser, used by the WebAssembly render mode. It registers the shell and the
/// workflow screens as the host does; who is signed in comes from the host, and API calls go through it.
/// </summary>
internal sealed class Program
{
	[SuppressMessage("Style", "VSTHRD200:Use \"Async\" suffix for async methods", Justification = "Cannot suffix a Main function with Async")]
	private static async Task Main(string[] args)
	{
		WebAssemblyHostBuilder builder = WebAssemblyHostBuilder.CreateDefault(args);

		// The start page is the entry page of the screens, which moves with WorkflowUi:BasePath of this project's own settings.
		string startPage = new WorkflowUiUrls(builder.Configuration.GetSection(WorkflowUiOptions.SECTION_NAME)[nameof(WorkflowUiOptions.BasePath)] ?? string.Empty).Dashboard;

		builder.Services.AddUiShell(options =>
		{
			options.ProductName = "Workflow";
			options.StartPage = startPage;
		});
		builder.Services.AddUiShellWebAssembly();
		builder.Services.AddWorkflowUi(builder.Configuration);

		await builder.Build().RunAsync().ConfigureAwait(false);
	}
}
