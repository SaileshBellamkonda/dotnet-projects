// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Workflow.Wasm.Selenium;

/// <summary>
/// Proves in a real browser that the routes the workflow module builds when it starts are served: the Debug build of the
/// WebAssembly client calls <c>AddWorkflowUi</c> itself, so the browser emits and loads the route assembly.
/// </summary>
[Collection(nameof(WasmSeleniumCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WasmGeneratedRouteTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheGeneratedRoutes_ServeANavigationAndADeepLinkInARealBrowser()
	{
		using WasmWorkflowHost host = WasmWorkflowHost.Start(GeneratedRouteWalk.CreateStore(), new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		GeneratedRouteWalk.Run(page);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheHubIsInTheAddress_AndTheAddressSurvivesAReload()
	{
		using WasmWorkflowHost host = WasmWorkflowHost.Start(HubStore(), new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		// The root address leads through the shell's start page and the entry page to the dashboard of the hub.
		page.Open("/");
		page.WaitForHeading("Dashboard");
		Assert.True(page.IsAt("/hubs/default"), $"The root address ended at {page.AbsolutePath}.");

		// The hub is in the address, not in memory: a reload of the list shows the same address and the same rows.
		page.Open("/hubs/default/instances");
		page.WaitForHeading("Workflows");
		page.WaitForText("order-43");
		page.Reload();
		page.WaitForHeading("Workflows");
		page.WaitForText("order-43");
		Assert.True(page.IsAt("/hubs/default/instances"), $"The list ended at {page.AbsolutePath} after the reload.");

		// An id with slashes is the rest of the address, and its page shows that instance.
		page.Open($"/hubs/default/instances/{SLASH_ID}");
		page.WaitForHeading(RunFixtures.WORKFLOW_NAME);
		page.WaitForText(SLASH_ID);
		Assert.True(page.IsAt($"/hubs/default/instances/{SLASH_ID}"), $"The deep link ended at {page.AbsolutePath}.");

		// The address of before the hubs has no page: the shell says so.
		page.Open("/instances");
		page.WaitForHeading("Page not found");
		page.WaitForText("There is no page here");
		Assert.True(page.IsAt("/instances"), $"The old address ended at {page.AbsolutePath}.");
	}

	// An id with slashes: the route takes them as the rest of the address.
	private const string SLASH_ID = "orders/2026/7";

	private static FakeWorkflowStore HubStore() => new()
	{
		QueryResult = new WorkflowQueryResult
		{
			Instances = [RunFixtures.Snapshot(WorkflowStatus.Failed, "order-43"), RunFixtures.Snapshot(WorkflowStatus.Running, SLASH_ID)],
		},
		Snapshot = RunFixtures.Snapshot(WorkflowStatus.Running, SLASH_ID),
	};
}
