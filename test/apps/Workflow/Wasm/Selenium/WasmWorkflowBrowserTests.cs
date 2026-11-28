// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.Apps.Workflow.Wasm.Selenium;

/// <summary>
/// Drives a real Chrome instance against the host in the WebAssembly render mode talking to a real,
/// fake-store-backed API - both started fresh on dynamically assigned ports and torn down per test.
/// </summary>
/// <remarks>
/// <para>
/// The WASM counterpart to <c>Apps.Workflow.Server.Selenium.Tests</c>' <c>WorkflowBrowserTests</c>: the same host and
/// the same screens, which here run in the browser and call the API through the host's forwarder.
/// </para>
/// <para>
/// <strong>A page is shown before it is interactive</strong>: the host renders it ahead, and the runtime takes it over
/// once downloaded. Every interaction repeats (find, act, re-check) until it has an effect, which
/// <see cref="WasmWorkflowBrowser"/> does.
/// </para>
/// </remarks>
[Collection(nameof(WasmSeleniumCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WasmWorkflowBrowserTests
{
	private const string INSTANCES_PATH = "/hubs/default/instances/";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Workflows_RendersTheListInARealBrowser()
	{
		using WasmWorkflowHost host = WasmWorkflowHost.Start(new FakeWorkflowStore { QueryResult = new WorkflowQueryResult { Instances = [] } }, new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		page.Open("/hubs/default/instances");

		page.WaitForHeading("Workflows");
		page.WaitForText("No workflow instances found.");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void StartWorkflow_ClickThroughNavigatesToTheNewInstancesDetailPage()
	{
		const string Name = "SeleniumWasmStart";

		FakeWorkflowClient client = new();
		using WasmWorkflowHost host = WasmWorkflowHost.Start(new FakeWorkflowStore { Snapshot = RunFixtures.Snapshot(WorkflowStatus.Running) }, client);
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		page.Open("/hubs/default/start");

		// Typing the name and starting repeats until the address changes, as a page that is not interactive yet loses both.
		page.DoUntil(
			() => page.TryType("Name", Name) && page.TryClick(WasmWorkflowBrowser.Button("Start")),
			() => page.AbsolutePath.StartsWith(INSTANCES_PATH, StringComparison.Ordinal),
			"the page of the new instance");

		// The API gives an instance started without an id one of its own, so the address names whatever the start answered.
		string instanceId = Uri.UnescapeDataString(page.AbsolutePath[INSTANCES_PATH.Length..]);
		Assert.Contains(client.Calls, call => call.StartsWith($"start:{instanceId}:", StringComparison.Ordinal));
		Assert.Equal(Name, client.LastStart?.Name);
		page.WaitForHeading(RunFixtures.WORKFLOW_NAME);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1030:Use events where appropriate",
		Justification = "Names a durable workflow event raised over HTTP, mirroring IWorkflowApiClient.RaiseWorkflowEventAsync; not a CLR event.")]
	public void ObserveHistoryRaiseEventTerminateThenPurge_ClickThroughCompletesTheFullRoundTripInARealBrowser()
	{
		const string EventName = "SeleniumWasmEvent";

		FakeWorkflowStore store = new()
		{
			Snapshot = RunFixtures.Snapshot(WorkflowStatus.Running),
			History = RunFixtures.History(ending: null),
		};
		FakeWorkflowClient client = new();
		using WasmWorkflowHost host = WasmWorkflowHost.Start(store, client);
		using WasmWorkflowBrowser page = new(host.BaseAddress);
		By raiseButton = WasmWorkflowBrowser.Button("Raise event");

		page.Open($"{INSTANCES_PATH}{RunFixtures.INSTANCE_ID}?tab=history");

		// Observe: the real instance and its real history rendered, not a placeholder.
		page.WaitForHeading(RunFixtures.WORKFLOW_NAME);
		page.WaitForText("StepScheduled");

		// Raise the event. The button stays disabled until the field has handed its value to the page.
		page.DoUntil(() => page.TryType("Event name", EventName), () => page.IsEnabled(raiseButton), "the button that raises the event");
		page.ClickUntil(raiseButton, () => page.MainText.Contains($"Event '{EventName}' raised.", StringComparison.Ordinal), "the event to be raised");
		Assert.Contains(client.Calls, call => call.StartsWith($"raise:{EventName}:{RunFixtures.INSTANCE_ID}:", StringComparison.Ordinal));

		// Terminate. Raising the event shows an alert that re-renders the page: Terminate must still be there afterwards.
		Confirm(page, "Terminate", "Termination requested.");
		Assert.Contains(client.Calls, call => call.StartsWith($"terminate:{RunFixtures.INSTANCE_ID}:", StringComparison.Ordinal));

		// The fake never changes its own snapshot when a call arrives: make the termination have taken effect by the time an
		// operator comes back to purge. Purge is only offered for a status that is over, so the page is loaded again.
		store.Snapshot = RunFixtures.Snapshot(WorkflowStatus.Terminated);
		store.PurgeCount = 1;
		page.Open($"{INSTANCES_PATH}{RunFixtures.INSTANCE_ID}");

		Confirm(page, "Purge", "Purged 1 instance(s).");
		Assert.NotNull(store.LastPurgeFilter);
		Assert.Equal([RunFixtures.INSTANCE_ID], store.LastPurgeFilter.InstanceIds);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Rewind_ClickThroughRecordsTheCallInARealBrowser()
	{
		FakeWorkflowClient client = new();
		using WasmWorkflowHost host = WasmWorkflowHost.Start(RunFixtures.FinishedRun(WorkflowStatus.Failed), client);
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		page.Open($"{INSTANCES_PATH}{RunFixtures.INSTANCE_ID}");

		Confirm(page, "Rewind", "Rewind requested.");

		Assert.Contains(client.Calls, call => call.StartsWith($"rewind:{RunFixtures.INSTANCE_ID}:", StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Entities_ClickThroughNavigatesFromListToDetailInARealBrowser()
	{
		const string ExpectedPath = "/hubs/default/entities/counter/selenium-wasm-key";

		WorkflowEntityMetadata entity = new()
		{
			InstanceId = EntityInstanceId.Format("counter", "selenium-wasm-key"),
			LastModifiedTime = DateTime.UtcNow,
			State = """{"count":42}""",
		};
		using WasmWorkflowHost host = WasmWorkflowHost.Start(
			new FakeWorkflowStore
			{
				EntityQueryResult = new WorkflowEntityQueryResult { Entities = [entity] },
				EntityCount = 1,
				Entity = entity,
			},
			new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		page.Open("/hubs/default/entities");

		page.ClickUntil(WasmWorkflowBrowser.LinkTo(ExpectedPath.TrimStart('/')), () => page.IsAt(ExpectedPath), "the page of the entity");

		// The state is a tree, which writes a property and its value apart: `count: 42`, not the JSON it was kept as.
		page.WaitUntil(() => Regex.IsMatch(page.Text(WasmWorkflowBrowser.EntityState), @"count\W+42"), "the state of the entity");
	}

	// A control action asks first: the page's button opens the dialog, and the dialog's own button carries it out.
	private static void Confirm(WasmWorkflowBrowser page, string action, string outcome)
	{
		page.ClickUntil(WasmWorkflowBrowser.Button(action), () => page.IsShown(WasmWorkflowBrowser.DialogButton(action)), $"the confirmation of '{action}'");
		page.ClickUntil(WasmWorkflowBrowser.DialogButton(action), () => page.MainText.Contains(outcome, StringComparison.Ordinal), $"the text '{outcome}'");
	}
}
