// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Workflow.Wasm.Selenium;

/// <summary>
/// The run of an instance in a real browser, with the screens running in it: the graph with the payloads of the selected step, and the logs of the
/// execution and of a step.
/// </summary>
/// <remarks>
/// The API reports that it keeps logs because the store behind it does (<see cref="FakeLogWorkflowStore"/>), and the screen
/// offers them because the user holds the permission to read them; a store that keeps none leaves the tab out.
/// </remarks>
[Collection(nameof(WasmSeleniumCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WasmRunScreenTests
{
	private const string RUN_PATH = "/hubs/default/instances/" + RunFixtures.INSTANCE_ID;
	private const string STEP_PANEL_LOGS = ".wf-step";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SelectingAStepOfTheGraph_ShowsItsInputAndOutput()
	{
		using WasmWorkflowHost host = WasmWorkflowHost.Start(RunFixtures.FinishedRun(), new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		page.Open(RUN_PATH);
		page.WaitForInteractiveGraph();

		page.ClickUntil(
			WasmWorkflowBrowser.GraphNode("Step Reserve, completed"),
			() => page.Text(WasmWorkflowBrowser.StepInput).Contains("Reserve input", StringComparison.Ordinal),
			"the input of the Reserve step");

		Assert.Contains("done", page.Text(By.CssSelector(".wf-step-output")), StringComparison.Ordinal);
		Assert.Contains("step=2", page.Path, StringComparison.Ordinal);
		page.WaitUntil(() => page.Attribute(WasmWorkflowBrowser.GraphNode("Step Reserve, completed"), "aria-label") == "Step Reserve, completed, selected", "the name of the node to say that it is selected");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ARunningInstance_IsReadAgainByItself_UntilItHasEnded()
	{
		// Where the API reports that it keeps logs the page is offering them, and reads again by itself while the run goes on.
		FakeLogWorkflowStore store = RunFixtures.FinishedRunWithLogs();
		store.Snapshot = RunFixtures.Snapshot(WorkflowStatus.Running);
		store.History = RunFixtures.History(ending: null);
		using WasmWorkflowHost host = WasmWorkflowHost.Start(store, new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		page.Open(RUN_PATH);
		page.WaitForInteractiveGraph();
		Assert.True(page.IsShown(WasmWorkflowBrowser.Button("Terminate")));
		Assert.False(page.IsShown(WasmWorkflowBrowser.Button("Purge")));

		// The run ends behind the page's back, as the fake never changes its own snapshot: the store has no change feed, so the
		// live service reads the instance on a timer, every five seconds in the browser, while it runs, and the page offers what
		// an ended one allows once it has. The push has its own tests (WasmLiveUpdateTests).
		store.Snapshot = RunFixtures.Snapshot(WorkflowStatus.Completed);
		store.History = RunFixtures.History(WorkflowStatus.Completed);

		page.WaitUntil(() => page.IsShown(WasmWorkflowBrowser.Button("Purge")), "the page to read that the instance has ended");
		Assert.False(page.IsShown(WasmWorkflowBrowser.Button("Terminate")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheLogsTab_ShowsWhatTheExecutionLogged()
	{
		using WasmWorkflowHost host = WasmWorkflowHost.Start(RunFixtures.FinishedRunWithLogs(), new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		page.Open($"{RUN_PATH}?tab=logs");

		// The page rendered ahead already lists the lines, and the interactive page takes them away while it reads them again.
		page.WaitUntilInteractive();
		string text = page.WaitForTextOf(
			By.TagName("main"),
			static text => text.Contains("Order accepted", StringComparison.Ordinal)
				&& text.Contains("Reserving stock", StringComparison.Ordinal)
				&& text.Contains("Charging the card", StringComparison.Ordinal),
			"the three lines of the log");
		Assert.Contains("Order accepted", text, StringComparison.Ordinal);
		Assert.Contains("Reserving stock", text, StringComparison.Ordinal);
		Assert.Contains("Charging the card", text, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheStepPanel_ShowsTheLogsOfThatStepOnly()
	{
		using WasmWorkflowHost host = WasmWorkflowHost.Start(RunFixtures.FinishedRunWithLogs(), new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		page.Open($"{RUN_PATH}?step=5");

		string panel = page.WaitForTextOf(
			By.CssSelector(STEP_PANEL_LOGS),
			static text => text.Contains("Charging the card", StringComparison.Ordinal),
			"the log of the Charge step");
		Assert.DoesNotContain("Reserving stock", panel, StringComparison.Ordinal);
		Assert.DoesNotContain("Order accepted", panel, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AStoreThatKeepsNoLogs_LeavesTheLogsTabOut()
	{
		using WasmWorkflowHost host = WasmWorkflowHost.Start(RunFixtures.FinishedRun(), new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		page.Open(RUN_PATH);
		page.WaitForInteractiveGraph();

		Assert.False(page.IsShown(By.XPath("//*[@role='tab'][normalize-space(.)='Logs']")));
		Assert.DoesNotContain("tab=logs", page.Path, StringComparison.Ordinal);
	}
}
