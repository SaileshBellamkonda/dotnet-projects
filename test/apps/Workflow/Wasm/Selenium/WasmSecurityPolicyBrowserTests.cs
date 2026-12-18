// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Workflow.Wasm.Selenium;

/// <summary>
/// A real browser applies the content security policy of the host in the WebAssembly render mode: the runtime starts, the
/// screens work and the console reports no blocked resource.
/// </summary>
/// <remarks>
/// The console is read because a browser blocks a resource silently as far as the page is concerned: only the console says
/// that a policy refused it. The runtime needs <c>'wasm-unsafe-eval'</c> in this mode, which this test proves is enough.
/// </remarks>
[Collection(nameof(WasmSeleniumCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WasmSecurityPolicyBrowserTests
{
	private const string INSTANCE_ID = "order-42";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheScreens_RunUnderThePolicy_WithoutABlockedResource()
	{
		WorkflowSnapshot snapshot = RunFixtures.Snapshot(WorkflowStatus.Running, INSTANCE_ID);
		FakeWorkflowStore store = new()
		{
			QueryResult = new WorkflowQueryResult { Instances = [snapshot] },
			Snapshot = snapshot,
			History = RunFixtures.History(ending: null),
		};
		using WasmWorkflowHost host = WasmWorkflowHost.Start(store, new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		page.Open("/");
		page.WaitUntilInteractive();
		page.WaitUntil(() => page.IsShown(WasmWorkflowBrowser.NavigationLinkTo("hubs/default/instances")), "the menu");
		page.ClickUntil(WasmWorkflowBrowser.NavigationLinkTo("hubs/default/instances"), () => page.IsAt("/hubs/default/instances"), "the instances of the menu");
		page.WaitForText(INSTANCE_ID);
		page.ClickUntil(WasmWorkflowBrowser.LinkTo($"hubs/default/instances/{INSTANCE_ID}"), () => page.IsAt($"/hubs/default/instances/{INSTANCE_ID}"), "the page of the instance");
		page.WaitForHeading(RunFixtures.WORKFLOW_NAME);
		page.WaitForInteractiveGraph();

		string[] violations = [.. page.TakeConsole().Where(static line => line.Contains("Content Security Policy", StringComparison.OrdinalIgnoreCase) || line.Contains("Refused to", StringComparison.OrdinalIgnoreCase))];
		Assert.True(violations.Length == 0, "The browser blocked a resource:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}
}
