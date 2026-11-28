// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.Apps.Workflow.Server.Selenium;

/// <summary>
/// Drives real Chrome, Firefox and Edge instances against a real Blazor Server host talking to a real,
/// fake-store-backed API - both started fresh on dynamically assigned Kestrel ports and torn down per test, so
/// tests never collide on a fixed port and can run alongside every other test project in the solution.
/// </summary>
/// <remarks>
/// <c>Workflow.Ui.Tests</c> proves each page renders correctly against a fake client in isolation, and
/// <c>Apps.Workflow.Server.Tests</c> proves the host's own wiring end to end over plain <see cref="HttpClient"/>
/// requests. Neither drives a real browser, so neither can prove the one thing only a browser can: that a click
/// actually fires the Blazor Server SignalR circuit's event handler, not just that the handler's logic is correct
/// in isolation or that the markup it produces is well-formed.
/// <para>
/// <strong>Every interaction repeats until it has its effect.</strong> A Blazor Server response arrives prerendered
/// (static, from the initial HTTP response) and is then reconciled again once the SignalR circuit finishes connecting -
/// a real, empirically observed window in which an element found (or even a value typed) against the prerendered DOM
/// goes stale, or a click lands on a node the reconciliation already replaced, silently doing nothing in at least one
/// browser rather than throwing. Waiting once for "the element exists" is not enough; <see cref="WorkflowBrowser"/>
/// re-finds the target and re-checks the outcome until the actually-observable end state (a heading's text, an address)
/// is reached.
/// </para>
/// </remarks>
[Collection(nameof(SeleniumWorkflowCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WorkflowBrowserTests
{
	private const string INSTANCES_PATH = "/hubs/default/instances/";

	[Theory]
	[InlineData(BrowserKind.Chrome)]
	[InlineData(BrowserKind.Firefox)]
	[InlineData(BrowserKind.Edge)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Workflows_RendersTheListInARealBrowser(BrowserKind browser)
	{
		using WorkflowHost host = WorkflowHost.Start(
			new FakeWorkflowStore { QueryResult = new WorkflowQueryResult { Instances = [] } },
			new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress, browser);

		page.Open("/hubs/default/instances");

		page.WaitForHeading("Workflows");
		page.WaitForText("No workflow instances found.");
	}

	[Theory]
	[InlineData(BrowserKind.Chrome)]
	[InlineData(BrowserKind.Firefox)]
	[InlineData(BrowserKind.Edge)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void StartWorkflow_ClickThroughNavigatesToTheNewInstancesDetailPage(BrowserKind browser)
	{
		const string Name = "SeleniumStart";

		FakeWorkflowClient client = new();
		using WorkflowHost host = WorkflowHost.Start(new FakeWorkflowStore { Snapshot = RunFixtures.Snapshot(WorkflowStatus.Running) }, client);
		using WorkflowBrowser page = new(host.BaseAddress, browser);

		page.Open("/hubs/default/start");

		// Typing the name and starting repeats until the address changes, as a page that is not interactive yet loses both.
		page.DoUntil(
			() => page.TryType("Name", Name) && page.TryClick(WorkflowBrowser.Button("Start")),
			() => page.AbsolutePath.StartsWith(INSTANCES_PATH, StringComparison.Ordinal),
			"the page of the new instance");

		// The API gives an instance started without an id one of its own, so the address names whatever the start answered.
		string instanceId = Uri.UnescapeDataString(page.AbsolutePath[INSTANCES_PATH.Length..]);
		Assert.Contains(client.Calls, call => call.StartsWith($"start:{instanceId}:", StringComparison.Ordinal));
		Assert.Equal(Name, client.LastStart?.Name);
		page.WaitForHeading(RunFixtures.WORKFLOW_NAME);
	}

	[Theory]
	[InlineData(BrowserKind.Chrome)]
	[InlineData(BrowserKind.Firefox)]
	[InlineData(BrowserKind.Edge)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Terminate_ClickThroughShowsConfirmationInARealBrowser(BrowserKind browser)
	{
		FakeWorkflowClient client = new();
		using WorkflowHost host = WorkflowHost.Start(RunningInstance(), client);
		using WorkflowBrowser page = new(host.BaseAddress, browser);

		page.Open($"{INSTANCES_PATH}{RunFixtures.INSTANCE_ID}");

		Terminate(page);

		Assert.Contains(client.Calls, call => call.StartsWith($"terminate:{RunFixtures.INSTANCE_ID}:", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData(BrowserKind.Chrome)]
	[InlineData(BrowserKind.Firefox)]
	[InlineData(BrowserKind.Edge)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Design", "CA1030:Use events where appropriate",
		Justification = "Names a durable workflow event raised over HTTP, mirroring IWorkflowApiClient.RaiseWorkflowEventAsync; not a CLR event.")]
	public void RaiseEventThenTerminate_ClickThroughRecordsBothCallsInARealBrowser(BrowserKind browser)
	{
		const string EventName = "SeleniumEvent";

		FakeWorkflowClient client = new();
		using WorkflowHost host = WorkflowHost.Start(RunningInstance(), client);
		using WorkflowBrowser page = new(host.BaseAddress, browser);
		By raiseButton = WorkflowBrowser.Button("Raise event");

		page.Open($"{INSTANCES_PATH}{RunFixtures.INSTANCE_ID}");

		// The button stays disabled until the field has handed its value to the page, which takes a round trip, so the
		// field is typed into until the button takes a click, and only then is the button clicked.
		page.DoUntil(() => page.TryType("Event name", EventName), () => page.IsEnabled(raiseButton), "the button that raises the event");
		page.ClickUntil(raiseButton, () => page.MainText.Contains($"Event '{EventName}' raised.", StringComparison.Ordinal), "the event to be raised");

		Assert.Contains(client.Calls, call => call.StartsWith($"raise:{EventName}:{RunFixtures.INSTANCE_ID}:", StringComparison.Ordinal));

		// Raising the event shows an alert that re-renders the page: Terminate must still be there afterwards, which
		// proves that two real clicks in a row both reach the circuit.
		Terminate(page);

		Assert.Contains(client.Calls, call => call.StartsWith($"terminate:{RunFixtures.INSTANCE_ID}:", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData(BrowserKind.Chrome)]
	[InlineData(BrowserKind.Firefox)]
	[InlineData(BrowserKind.Edge)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Entities_ClickThroughNavigatesFromListToDetailInARealBrowser(BrowserKind browser)
	{
		const string ExpectedPath = "/hubs/default/entities/counter/selenium-key";

		WorkflowEntityMetadata entity = new()
		{
			InstanceId = EntityInstanceId.Format("counter", "selenium-key"),
			LastModifiedTime = DateTime.UtcNow,
			State = "{\"count\":42}",
		};
		using WorkflowHost host = WorkflowHost.Start(
			new FakeWorkflowStore
			{
				EntityQueryResult = new WorkflowEntityQueryResult { Entities = [entity] },
				EntityCount = 1,
				Entity = entity,
			},
			new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress, browser);

		page.Open("/hubs/default/entities");

		page.ClickUntil(WorkflowBrowser.LinkTo(ExpectedPath.TrimStart('/')), () => page.IsAt(ExpectedPath), "the page of the entity");

		// The state is a tree, which writes a property and its value apart: `count: 42`, not the JSON it was kept as.
		page.WaitUntil(() => Regex.IsMatch(page.Text(WorkflowBrowser.EntityState), @"count\W+42"), "the state of the entity");
	}

	[Theory]
	[InlineData(BrowserKind.Chrome)]
	[InlineData(BrowserKind.Firefox)]
	[InlineData(BrowserKind.Edge)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Entities_ALinkFollowedBeforeTheCircuitStartedStillLeadsToItsPage(BrowserKind browser)
	{
		const string ExpectedPath = "/hubs/default/entities/counter/selenium-key";

		WorkflowEntityMetadata entity = new()
		{
			InstanceId = EntityInstanceId.Format("counter", "selenium-key"),
			LastModifiedTime = DateTime.UtcNow,
			State = "{\"count\":42}",
		};
		using CircuitStartGate gate = new();
		using WorkflowHost host = WorkflowHost.Start(
			new FakeWorkflowStore
			{
				EntityQueryResult = new WorkflowEntityQueryResult { Entities = [entity] },
				EntityCount = 1,
				Entity = entity,
			},
			new FakeWorkflowClient(),
			gate);
		using WorkflowBrowser page = new(host.BaseAddress, browser);

		page.Open("/hubs/default/entities");

		// The browser has asked for its circuit, which knows the address of the list and no other, and has not got it yet:
		// the link is followed now, once, and not again.
		Assert.True(gate.WaitForRequest(TimeSpan.FromSeconds(20)), "The browser never asked for a circuit.");
		page.Click(WorkflowBrowser.LinkTo(ExpectedPath.TrimStart('/')));
		page.WaitUntil(() => page.IsAt(ExpectedPath), "the address of the entity");
		gate.Release();

		// A circuit that takes the page over must show the page of the address, not the one it was started on.
		page.WaitUntilInteractive();
		page.WaitUntil(() => Regex.IsMatch(page.Text(WorkflowBrowser.EntityState), @"count\W+42"), "the state of the entity");
		Assert.True(page.IsAt(ExpectedPath), $"The page ended at {page.Path}.");
	}

	[Theory]
	[InlineData(BrowserKind.Chrome)]
	[InlineData(BrowserKind.Firefox)]
	[InlineData(BrowserKind.Edge)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheHubIsInTheAddress_AndTheAddressSurvivesAReload(BrowserKind browser)
	{
		using WorkflowHost host = WorkflowHost.Start(HubStore(), new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress, browser);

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

	private static FakeWorkflowStore RunningInstance() => new()
	{
		Snapshot = RunFixtures.Snapshot(WorkflowStatus.Running),
		History = RunFixtures.History(ending: null),
	};

	// Terminating asks first: the first click opens the dialog, and its own button, not the page's, confirms.
	private static void Terminate(WorkflowBrowser page)
	{
		page.ClickUntil(WorkflowBrowser.Button("Terminate"), () => page.IsShown(WorkflowBrowser.DialogButton("Terminate")), "the confirmation of the termination");
		page.ClickUntil(WorkflowBrowser.DialogButton("Terminate"), () => page.MainText.Contains("Termination requested.", StringComparison.Ordinal), "the termination to be requested");
	}
}
