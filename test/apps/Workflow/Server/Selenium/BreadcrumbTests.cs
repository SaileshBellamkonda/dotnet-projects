// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.Apps.Workflow.Server.Selenium;

/// <summary>
/// The trail of workflows above an instance, in a real browser over the circuit: a chain of workflows in which each one
/// started the next is walked by the links of the Overview tree.
/// </summary>
/// <remarks>
/// <para>
/// The trail is held in the memory of the circuit, so what only a browser can show is that the links keep the page and the
/// circuit, that a click and the navigation it makes both reach the trail, and what Back, Forward, a reload, another tab,
/// the keyboard and a narrow window do.
/// </para>
/// </remarks>
[Collection(nameof(SeleniumWorkflowCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BreadcrumbTests
{
	/// <summary>The address of the first workflow of a chain, on the tab that lists its child.</summary>
	internal const string ROOT_OVERVIEW = "/hubs/default/instances/chain-00?tab=overview";

	// The most pages a trail holds is 32: one more than that makes it leave some out.
	private const int LEVELS_THAT_CUT = 33;

	private static readonly string[] _names = ["Order", "Shipment", "Label", "Print", "Ink"];

	private static readonly DateTime _epoch = new(2026, 1, 2, 3, 0, 0, DateTimeKind.Utc);

	private static By OverviewTab { get; } = By.XPath("//*[@role='tab'][normalize-space(.)='Overview']");

	private static By ParentLink { get; } = By.CssSelector("[data-testid='wf-detail-parent'] a");

	[Fact]
	public void WalkingTheTree_ShowsTheWayBack_WhicheverOfTheClickAndTheNavigationArrivesFirst()
	{
		using WorkflowHost host = WorkflowHost.Start(Chain(3), new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress);
		OpenRoot(page);
		MarkThePage(page);
		RecordWhatTheCircuitIsSent(page);

		page.WaitForCrumbs("Workflows", "Order");
		OpenChild(page, 1);
		page.WaitForCrumbs("Workflows", "Order", "Shipment");
		AssertClickAndNavigation(page, "from the root to the child");
		OpenChild(page, 2);
		page.WaitForCrumbs("Workflows", "Order", "Shipment", "Label");
		AssertClickAndNavigation(page, "from the child to the grandchild");

		// A link that loaded the page anew would have lost the trail, and with it this mark.
		Assert.True(IsSamePage(page));
		Assert.EndsWith("/instances/chain-01?execution=e-1", page.Attribute(ParentLink, "href"), StringComparison.Ordinal);
	}

	[Fact]
	public void AReload_AndABareAddress_ShowNoAncestors()
	{
		using WorkflowHost host = WorkflowHost.Start(Chain(3), new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress);
		OpenRoot(page);
		OpenChild(page, 1);
		page.WaitForCrumbs("Workflows", "Order", "Shipment");

		page.Reload();
		page.WaitForHeading("Shipment");
		page.WaitUntilInteractive();
		page.WaitForCrumbs("Workflows", "Shipment");

		page.Open("/hubs/default/instances/chain-02");
		page.WaitForHeading("Label");
		page.WaitUntilInteractive();
		page.WaitForCrumbs("Workflows", "Label");
	}

	[Fact]
	public void TheFirstPaint_ShowsTheCrumbsTheInteractivePageShows()
	{
		using CircuitStartGate gate = new();
		using WorkflowHost host = WorkflowHost.Start(Chain(3), new FakeWorkflowClient(), gate);
		using WorkflowBrowser page = new(host.BaseAddress);

		page.Open("/hubs/default/instances/chain-02");
		Assert.True(gate.WaitForRequest(TimeSpan.FromSeconds(20)), "The browser never asked for a circuit.");
		page.WaitForHeading("Label");
		string[] painted = [.. page.Crumbs];
		gate.Release();
		page.WaitUntilInteractive();
		page.WaitForHeading("Label");

		Assert.Equal(["Workflows", "Label"], painted);
		page.WaitForCrumbs(painted);
	}

	[Fact]
	public void ACrumb_ThenBackAndForward_MoveAlongTheTrail_AndSoDoesTheParentLink()
	{
		using WorkflowHost host = WorkflowHost.Start(Chain(3), new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress);
		OpenRoot(page);
		OpenChild(page, 1);
		OpenChild(page, 2);
		page.WaitForCrumbs("Workflows", "Order", "Shipment", "Label");
		MarkThePage(page);

		page.Click(WorkflowBrowser.Crumb("chain-00"));
		page.WaitForHeading("Order");
		page.WaitForCrumbs("Workflows", "Order");

		page.Back();
		page.WaitForHeading("Label");
		page.WaitForCrumbs("Workflows", "Order", "Shipment", "Label");

		page.Forward();
		page.WaitForHeading("Order");
		page.WaitForCrumbs("Workflows", "Order");

		page.Back();
		page.WaitForHeading("Label");
		page.WaitForCrumbs("Workflows", "Order", "Shipment", "Label");
		page.Click(ParentLink);
		page.WaitForHeading("Shipment");
		page.WaitForCrumbs("Workflows", "Order", "Shipment");
		Assert.True(IsSamePage(page));
	}

	[Fact]
	public void AChildAddressInANewTab_HasNoTrail()
	{
		using WorkflowHost host = WorkflowHost.Start(Chain(3), new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress);
		OpenRoot(page);
		OpenChild(page, 1);
		ShowChildren(page, 2);
		string href = page.Attribute(ChildLink(2), "href")!;

		page.OpenInNewTab(href);

		page.WaitForHeading("Label");
		page.WaitUntilInteractive();
		page.WaitForCrumbs("Workflows", "Label");
	}

	[Fact]
	public void AClickThatOpensAnotherTab_LeavesThisTabsTrailAlone_AndRecordsNothing()
	{
		using WorkflowHost host = WorkflowHost.Start(Chain(3), new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress);
		OpenRoot(page);
		OpenChild(page, 1);
		ShowChildren(page, 2);
		string href = page.Attribute(ChildLink(2), "href")!;
		int tabs = page.TabCount;

		page.ClickWithControl(ChildLink(2));
		page.WaitUntil(() => page.TabCount == tabs + 1, "a tab opened by a click with Control");
		page.ClickWithMiddleButton(ChildLink(2));
		page.WaitUntil(() => page.TabCount == tabs + 2, "a tab opened by the middle button");

		page.WaitForCrumbs("Workflows", "Order", "Shipment");
		Assert.True(page.IsAt("/hubs/default/instances/chain-01"), $"This tab moved to {page.Path}.");

		// Moving this tab to the child by the router, with no click, shows what the two clicks left behind: nothing.
		page.Script("Blazor.navigateTo(arguments[0]);", href);
		page.WaitForHeading("Label");
		page.WaitForCrumbs("Workflows", "Label");
	}

	[Fact]
	public void ACrumb_IsFollowedWithTheKeyboard()
	{
		using WorkflowHost host = WorkflowHost.Start(Chain(3), new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress);
		OpenRoot(page);
		OpenChild(page, 1);
		OpenChild(page, 2);
		page.WaitForCrumbs("Workflows", "Order", "Shipment", "Label");

		page.TabToAndPress(WorkflowBrowser.Crumb("chain-00"), "the crumb of the root", Keys.Enter);

		page.WaitForHeading("Order");
		page.WaitForCrumbs("Workflows", "Order");
	}

	[Fact]
	public void LeavingForTheList_ForgetsTheTrail_ComingBackByBackOrByARow()
	{
		using WorkflowHost host = WorkflowHost.Start(Chain(3), new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress);
		OpenRoot(page);
		OpenChild(page, 1);
		OpenChild(page, 2);
		page.WaitForCrumbs("Workflows", "Order", "Shipment", "Label");
		MarkThePage(page);

		page.Click(WorkflowBrowser.TrailList);
		page.WaitForHeading("Workflows");
		page.Back();
		page.WaitForHeading("Label");
		page.WaitForCrumbs("Workflows", "Label");

		page.Click(WorkflowBrowser.TrailList);
		page.WaitForHeading("Workflows");
		page.Click(By.CssSelector("main a[href$='/instances/chain-02']"));
		page.WaitForHeading("Label");
		page.WaitForCrumbs("Workflows", "Label");
		// The application forgot the trail: nothing was loaded anew.
		Assert.True(IsSamePage(page));
	}

	[Fact]
	public void ExpandingALongTrail_PutsTheFocusOnTheFirstCrumbItShows()
	{
		using WorkflowHost host = WorkflowHost.Start(Chain(5), new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress);
		OpenRoot(page);
		WalkToCollapsed(page);

		page.TabToAndPress(WorkflowBrowser.ExpandTrailButton, "the button that shows the other levels", Keys.Enter);

		page.WaitForCrumbs("Workflows", "Order", "Shipment", "Label", "Print", "Ink");
		page.WaitUntil(() => page.HasFocus(WorkflowBrowser.Crumb("chain-01")), "the focus on the first crumb that was shown");
	}

	[Fact]
	public void ACutTrailWithLongNames_PassesTheScan_AndNeverWidensAPhone()
	{
		// Names without a space, as the names of workflow types are: the trail must cut them rather than grow.
		static string Name(int level) => level is 1 or LEVELS_THAT_CUT - 2 or LEVELS_THAT_CUT - 1
			? $"ReconcileCustomerInvoicesAcrossEveryRegionAndCurrencyOfTheGroupWorkflow{level}"
			: $"Level{level}";
		using WorkflowHost host = WorkflowHost.Start(Chain(LEVELS_THAT_CUT, Name), new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress);
		OpenRoot(page, Name(0));

		for (int level = 1; level < LEVELS_THAT_CUT; level++)
		{
			OpenChild(page, level, Name(level));
		}

		page.WaitForCrumbs(
			"Workflows", "Level0", "… More levels not shown", "Show 28 more levels",
			Name(LEVELS_THAT_CUT - 3), Name(LEVELS_THAT_CUT - 2), Name(LEVELS_THAT_CUT - 1));
		List<string> findings = [.. page.SevereViolations("cut trail at desktop width")];

		page.SetViewport(BrowserViewport.Phone);
		page.WaitUntil(() => !page.IsNavigationOpen, "the navigation to be put away");
		Assert.False(page.ScrollsSideways, "The page with a cut trail is wider than a phone.");
		findings.AddRange(page.SevereViolations("cut trail at phone width"));
		page.Click(WorkflowBrowser.ExpandTrailButton);
		page.WaitUntil(() => !page.IsShown(WorkflowBrowser.ExpandTrailButton), "the trail to be expanded");
		Assert.Equal(34, page.Crumbs.Count);
		Assert.False(page.ScrollsSideways, "The page with an expanded trail is wider than a phone.");
		findings.AddRange(page.SevereViolations("expanded trail at phone width"));

		Assert.True(findings.Count == 0, string.Join(Environment.NewLine, findings));
	}

	/// <summary>Makes a store that holds a chain of finished workflows, each of which started the next.</summary>
	/// <param name="levels">How many there are.</param>
	/// <param name="name">Names the workflow of a level, or <see langword="null"/> for the usual names of a short chain.</param>
	/// <returns>The store, whose list holds every one of them.</returns>
	internal static FakeWorkflowStore Chain(int levels, Func<int, string>? name = null)
	{
		name ??= NameOf;
		Dictionary<string, WorkflowSnapshot> snapshots = new(StringComparer.Ordinal);
		Dictionary<string, IReadOnlyList<WorkflowHistoryEnvelope>> histories = new(StringComparer.Ordinal);

		for (int level = 0; level < levels; level++)
		{
			string id = Id(level);
			snapshots[id] = RunFixtures.Snapshot(WorkflowStatus.Completed, id) with
			{
				Name = name(level),
				Parent = level == 0
					? null
					: new ParentWorkflowInfo { TaskScheduleId = 0, Name = name(level - 1), Instance = new WorkflowInstanceId { InstanceId = Id(level - 1), ExecutionId = "e-1" } },
			};
			histories[id] = History(id, name(level), level + 1 < levels ? (Id(level + 1), name(level + 1)) : null);
		}

		return new FakeWorkflowStore
		{
			SnapshotsById = snapshots,
			HistoriesById = histories,
			QueryResult = new WorkflowQueryResult { Instances = [.. snapshots.OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => pair.Value)] },
		};
	}

	/// <summary>Walks a loaded chain of five levels to its end, where the trail leaves a level out.</summary>
	/// <param name="page">The browser, on the first workflow.</param>
	internal static void WalkToCollapsed(WorkflowBrowser page)
	{
		for (int level = 1; level < 5; level++)
		{
			OpenChild(page, level);
		}

		page.WaitForCrumbs("Workflows", "Order", "Show 1 more level", "Label", "Print", "Ink");
	}

	/// <summary>Walks a loaded chain of five levels to its end and shows the whole trail.</summary>
	/// <param name="page">The browser, on the first workflow.</param>
	internal static void WalkToAndExpand(WorkflowBrowser page)
	{
		WalkToCollapsed(page);
		page.ClickUntil(WorkflowBrowser.ExpandTrailButton, () => !page.IsShown(WorkflowBrowser.ExpandTrailButton), "the whole trail");
		page.WaitForCrumbs("Workflows", "Order", "Shipment", "Label", "Print", "Ink");
	}

	private static string Id(int level) => string.Create(CultureInfo.InvariantCulture, $"chain-{level:00}");

	private static string NameOf(int level) => _names[level];

	private static By ChildLink(int level) => By.CssSelector($".wf-children a[href$='/instances/{Id(level)}']");

	private static void OpenRoot(WorkflowBrowser page, string name = "Order")
	{
		page.Open(ROOT_OVERVIEW);
		page.WaitForHeading(name);
		page.WaitUntilInteractive();
		page.WaitForHeading(name);
	}

	// The tree is on the Overview tab, which a page reached by a link does not start on.
	private static void ShowChildren(WorkflowBrowser page, int level)
		=> page.ClickUntil(OverviewTab, () => page.IsShown(ChildLink(level)), $"the child of level {level} in the tree");

	// Clicks the child once, as a user does, and waits for its page.
	private static void OpenChild(WorkflowBrowser page, int level, string? name = null)
	{
		ShowChildren(page, level);
		page.Click(ChildLink(level));
		page.WaitForHeading(name ?? NameOf(level));
	}

	private static void MarkThePage(WorkflowBrowser page) => page.Script("window.wfSamePage = true;");

	private static bool IsSamePage(WorkflowBrowser page) => (bool)page.Script("return window.wfSamePage === true;")!;

	// The socket of the circuit carries the messages in the order the server gets them, several to a frame at times: an event
	// of the page and a change of the address are two of them.
	private static void RecordWhatTheCircuitIsSent(WorkflowBrowser page) => page.Script(
		"""
		window.wfSent = [];
		const send = WebSocket.prototype.send;
		WebSocket.prototype.send = function (data) {
			const text = typeof data === 'string' ? data : new TextDecoder().decode(data);
			for (const found of text.matchAll(/"eventName":"(\w+)"|OnLocationChanged/g)) {
				window.wfSent.push(found[1] ?? 'navigation');
			}
			return send.call(this, data);
		};
		""");

	// Both the click of the child link and the navigation it makes reach the server. The order is written out and not
	// asserted: the trail is right either way, which the crumbs show.
	private static void AssertClickAndNavigation(WorkflowBrowser page, string step)
	{
		string[] sent = [.. ((System.Collections.ObjectModel.ReadOnlyCollection<object>)page.Script("return window.wfSent.splice(0);")!).Cast<string>()];
		TestContext.Current.TestOutputHelper?.WriteLine($"Sent to the circuit {step}: {string.Join(", ", sent)}");

		Assert.Contains("click", sent);
		Assert.Contains("navigation", sent);
	}

	private static IReadOnlyList<WorkflowHistoryEnvelope> History(string instanceId, string name, (string Id, string Name)? child)
	{
		JsonObject started = Record("ExecutionStarted");
		started["name"] = name;
		started["input"] = "{}";
		started["orchestrationInstance"] = new JsonObject { ["instanceId"] = instanceId, ["executionId"] = "e-1" };
		List<JsonObject> records = [Record("TurnStarted"), started];

		if (child is { } next)
		{
			JsonObject created = Record("SubWorkflowCreated", 0);
			created["instanceId"] = next.Id;
			created["name"] = next.Name;
			created["input"] = "{}";
			records.Add(created);
		}

		return
		[
			.. records.Select(static (record, index) =>
			{
				record["isPlayed"] = false;
				record["timestamp"] = _epoch.AddSeconds(index);

				return new WorkflowHistoryEnvelope { SequenceNumber = index, Payload = record.ToJsonString() };
			}),
		];
	}

	private static JsonObject Record(string eventType, int eventId = -1)
		=> new() { ["eventType"] = eventType, ["eventId"] = eventId };
}
