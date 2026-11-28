// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Workflow.Wasm.Selenium;

/// <summary>
/// What a browser does to prove that the pages of the workflow module, whose routes are built when the application
/// starts, are routed: a click on a menu link and a deep link, both below a hub.
/// </summary>
/// <remarks>
/// <para>
/// The one place that names the addresses of the walk, so that a change of the addresses is made once.
/// </para>
/// </remarks>
internal static class GeneratedRouteWalk
{
	/// <summary>The id of the instance the deep link opens; it holds slashes, which the route takes as the rest of the address.</summary>
	public const string INSTANCE_ID = "orders/2026/7";

	/// <summary>Creates the store that the walk reads: an empty list of instances and one instance whose id holds slashes.</summary>
	/// <returns>The store behind the API.</returns>
	public static FakeWorkflowStore CreateStore() => new()
	{
		QueryResult = new WorkflowQueryResult { Instances = [] },
		Snapshot = RunFixtures.Snapshot(WorkflowStatus.Running, INSTANCE_ID),
	};

	/// <summary>Walks the generated routes in a browser on a host in the WebAssembly render mode.</summary>
	/// <param name="page">The browser; the walk opens its own addresses.</param>
	public static void Run(WasmWorkflowBrowser page)
	{
		ArgumentNullException.ThrowIfNull(page);

		page.Open("/hubs/default/instances");
		page.WaitForHeading("Workflows");
		page.WaitUntilInteractive();

		// A page load would drop the marker: it proves that the router of the browser took the click.
		page.Script("window.routeProbe = 1;");
		page.Click(WasmWorkflowBrowser.NavigationLinkTo("hubs/default/runs"));
		page.WaitForHeading("Runs");

		Assert.Equal("/hubs/default/runs", page.AbsolutePath);
		Assert.Equal(1L, page.Script("return window.routeProbe;"));
		Assert.False(page.IsShown(By.XPath("//h1[normalize-space(.)='Page not found']")), "The shell's page for an unknown address is shown.");

		page.Open($"/hubs/default/instances/{INSTANCE_ID}");
		page.WaitForHeading(RunFixtures.WORKFLOW_NAME);

		Assert.Equal($"/hubs/default/instances/{INSTANCE_ID}", page.AbsolutePath);
		Assert.False(page.IsShown(By.XPath("//h1[normalize-space(.)='Page not found']")), "The shell's page for an unknown address is shown.");
	}
}
