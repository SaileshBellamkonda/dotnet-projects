// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ui.ShellApp.Client.Pages;

namespace GoldBull.Ui.ShellApp;

/// <summary>
/// The host of an application built on the UI shell: sign-in as configured under <c>Authentication</c>, the shell's own
/// document, the application's pages and the workflow screens with the approval inbox beside them, in the render mode of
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

		// The root address leads to the workflow dashboard. The browser project sets the same shell options.
		builder.Services.AddUiShell(static o =>
		{
			o.ProductName = "Contoso Ops";
			o.StartPage = "workflow";
		});
		builder.AddUiShellServer("Authentication");
		// The pages are in the browser project, so that they can also run in the browser.
		builder.Services.AddUiModule(new UiModule("contoso", typeof(ReportsPage).Assembly) { NavItems = [new("Reports", "reports")] });
		// The workflow screens: their API is at WorkflowApi:BaseAddress and takes the signed-in user's token.
		builder.Services.AddWorkflowUi(builder.Configuration);
		// Opt-in: the approval inbox. It shows where the API serves approvals, as Web.WorkflowApi does for the demo.
		builder.Services.AddWorkflowApprovalsUi();

		WebApplication app = builder.Build();

		// Stops a host that forgot a service here, instead of failing on the first page that needs it.
		app.Services.VerifyUiHost();
		app.UseHttpsRedirection();
		app.MapUiShellServer<ShellDocument>();

		await app.RunAsync().ConfigureAwait(false);
	}
}
