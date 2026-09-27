// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.CustomHost;

/// <summary>
/// A host of the workflow screens that is not the GoldBull shell. It supplies by hand what a shell would: the Lumeo
/// services, a document, a router, a layout and a look. Users sign in as configured under <c>Authentication</c>.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "WebApplicationFactory<Program> needs to name this type from the test assembly.")]
public sealed class Program
{
	[SuppressMessage("Style", "VSTHRD200:Use \"Async\" suffix for async methods", Justification = "Cannot suffix a Main function with Async")]
	private static async Task Main(string[] args)
	{
		WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

		builder.Services.AddLumeo();
		// Sign-in, the authentication state of the pages and the credential for the API, none of which has a look.
		builder.AddUiShellServer("Authentication");
		// The workflow screens: their API is at WorkflowApi:BaseAddress and takes the signed-in user's token.
		builder.Services.AddWorkflowUi(builder.Configuration);

		WebApplication app = builder.Build();

		// Stops a host that forgot a service here, instead of failing on the first page that needs it, and one whose own pages
		// answer a route that a module's page answers too, naming both.
		app.Services.VerifyUiHost(typeof(Program).Assembly);
		app.UseHttpsRedirection();
		app.MapUiShellServer<HostDocument>();

		await app.RunAsync().ConfigureAwait(false);
	}
}
