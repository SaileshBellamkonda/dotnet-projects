// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Workflow.Wasm.Selenium;

/// <summary>
/// Proves in a real browser that the routes the workflow module builds when it starts survive the trimmer: the browser runs
/// the client as the Release publish of the Server host carries it.
/// </summary>
/// <remarks>
/// <para>
/// Opt-in: <c>WORKFLOW_TRIMMED_SERVER_PUBLISH</c> names the folder of the published host, an absolute path or one relative to
/// the repository root. Publish it first with
/// <c>dotnet publish src/apps/Workflow/Server/Apps.Workflow.Server.csproj -c Release -f net10.0 -o artifacts/workflow-trim/server</c>.
/// </para>
/// </remarks>
[Collection(nameof(WasmSeleniumCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WasmTrimmedPublishTests
{
	private const string FOLDER_VARIABLE = "WORKFLOW_TRIMMED_SERVER_PUBLISH";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheGeneratedRoutes_SurviveTheTrimmedPublishInARealBrowser()
	{
		string? configured = Environment.GetEnvironmentVariable(FOLDER_VARIABLE);

		Assert.SkipWhen(
			string.IsNullOrWhiteSpace(configured),
			$"Set {FOLDER_VARIABLE} to the folder of the published Server host (publish it with: dotnet publish src/apps/Workflow/Server/Apps.Workflow.Server.csproj -c Release -f net10.0 -o artifacts/workflow-trim/server).");

		using PublishedServerHost host = PublishedServerHost.Start(PublishedServerHost.ResolveFolder(configured!), GeneratedRouteWalk.CreateStore(), new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		try
		{
			GeneratedRouteWalk.Run(page);
		}
		catch (Exception exception) when (exception is not OperationCanceledException)
		{
			throw new InvalidOperationException($"The walk failed on the published host. Its last output:{Environment.NewLine}{host.LastOutput()}", exception);
		}
	}
}
