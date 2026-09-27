// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Workflow.Server;

/// <summary>
/// The host's entry point, exposed so <c>WebApplicationFactory&lt;Program&gt;</c> can host it in tests: the workflow
/// screens in the UI shell, with sign-in as configured under <c>Authentication</c>, in the render mode of
/// <c>Ui:RenderMode</c>.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "WebApplicationFactory<Program> needs to name this type from the test assembly.")]
public sealed class Program
{
	[SuppressMessage("Style", "VSTHRD200:Use \"Async\" suffix for async methods", Justification = "Cannot suffix a Main function with Async")]
	private static async Task Main(string[] args)
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

		// The start page is the entry page of the screens, which moves with WorkflowUi:BasePath.
		string startPage = new WorkflowUiUrls(builder.Configuration.GetSection(WorkflowUiOptions.SECTION_NAME)[nameof(WorkflowUiOptions.BasePath)] ?? string.Empty).Dashboard;

		// The browser project sets the same shell options, for the pages it renders itself.
		builder.Services.AddUiShell(options =>
		{
			options.ProductName = "Workflow";
			options.StartPage = startPage;
		});
		builder.AddUiShellServer("Authentication");
		builder.Services.AddWorkflowUi(builder.Configuration);

		WebApplication app = builder.Build();

		app.Services.VerifyUiHost();
		app.UseHttpsRedirection();
		app.MapUiShellServer<ShellDocument>();

		await app.RunAsync().ConfigureAwait(false);
	}
}
