// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Workflow.Wasm.Selenium;

/// <summary>
/// Runs axe-core against every screen of the host in the WebAssembly render mode, at desktop and at phone width, in light and in dark, and fails on a serious or
/// critical finding, or on a page that is wider than a phone.
/// </summary>
/// <remarks>
/// <para>
/// A real browser is required: axe-core inspects the live accessibility tree (not the server-side markup bUnit sees), and
/// a phone width and a colour mode are only a matter of the computed style in a browser. Chrome only: the structure
/// Blazor renders is the same in every browser, and the screens run in the browser here, with no circuit to differ.
/// </para>
/// <para>
/// One test per screen, and inside it one browser that visits the four combinations, so that a screen costs one host and
/// one browser, and a failure names the screen, the width and the mode. Each combination is proved to be what it says: the
/// width of the page and the background the mode gives it are asserted before the scan, so a "phone" or "dark" scan can
/// never run on a desktop or a light page. The mode is the cookie the shell keeps for a user's choice, which makes it
/// work on a page that is not interactive too (an address with no page); <see cref="ShellScreenTests"/> chooses it in the
/// menu.
/// </para>
/// </remarks>
[Collection(nameof(WasmSeleniumCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WasmScreenAccessibilityTests
{
	private const string LIGHT_BACKGROUND = "rgb(248, 250, 252)";
	private const string DARK_BACKGROUND = "rgb(11, 17, 32)";

	// An id with slashes: the route takes them as the rest of the address.
	private const string SLASH_ID = "orders/2026/7";

	private const string ORDER_PATH = "/hubs/default/instances/" + RunFixtures.INSTANCE_ID;

	private static readonly Screen[] _screens =
	[
		new("dashboard", "/hubs/default", "Dashboard", "Failed in the last 24 hours", Graph: false, static () => RunFixtures.FinishedRun()),
		new("entry", "/", "Dashboard", "Failed in the last 24 hours", Graph: false, static () => RunFixtures.FinishedRun(), Lands: "/hubs/default"),
		new("instances", "/hubs/default/instances", "Workflows", "order-43", Graph: false, static () => Instances()),
		new("start", "/hubs/default/start", "Start workflow", "Reuse if status", Graph: false, static () => new FakeWorkflowStore()),
		new("run-completed", ORDER_PATH, "Order", null, Graph: true, static () => RunFixtures.FinishedRun()),
		new("run-running", ORDER_PATH, "Order", null, Graph: true, static () => Run(WorkflowStatus.Running, ending: null)),
		new("run-running-live", ORDER_PATH, "Order", null, Graph: true, static () => RunFixtures.RunningRunWithFeed()),
		new("run-suspended", ORDER_PATH, "Order", null, Graph: true, static () => Run(WorkflowStatus.Suspended, ending: null)),
		new("run-failed", ORDER_PATH, "Order", "The card was declined.", Graph: true, static () => RunFixtures.FinishedRun(WorkflowStatus.Failed)),
		new("run-slash-id", "/hubs/default/instances/" + SLASH_ID, "Order", null, Graph: false, static () => SlashRun(), Lands: "/hubs/default/instances/" + SLASH_ID),
		new("run-step", $"{ORDER_PATH}?step=5", "Order", "Charging the card", Graph: true, static () => RunFixtures.FinishedRunWithLogs()),
		new("run-logs", $"{ORDER_PATH}?tab=logs", "Order", "Reserving stock", Graph: false, static () => RunFixtures.FinishedRunWithLogs()),
		new("run-timeline", $"{ORDER_PATH}?tab=timeline", "Order", "Reserve", Graph: false, static () => RunFixtures.FinishedRun()),
		new("run-history", $"{ORDER_PATH}?tab=history", "Order", "StepScheduled", Graph: false, static () => RunFixtures.FinishedRun()),
		new("run-overview", $"{ORDER_PATH}?tab=overview", "Order", "Execution", Graph: false, static () => RunFixtures.FinishedRun()),
		new("run-trail", WasmBreadcrumbTests.ROOT_OVERVIEW, "Order", null, Graph: false, static () => WasmBreadcrumbTests.Chain(5), Walk: WasmBreadcrumbTests.WalkToCollapsed),
		new("run-trail-expanded", WasmBreadcrumbTests.ROOT_OVERVIEW, "Order", null, Graph: false, static () => WasmBreadcrumbTests.Chain(5), Walk: WasmBreadcrumbTests.WalkToAndExpand),
		new("runs", $"/hubs/default/runs?name={RunFixtures.WORKFLOW_NAME}", "Runs", RunFixtures.INSTANCE_ID, Graph: false, static () => Runs()),
		new("entities", "/hubs/default/entities", "Entities", "@counter@a11y-key", Graph: false, static () => Entities()),
		new("entity", "/hubs/default/entities/counter/a11y-key", "@counter@a11y-key", "count", Graph: false, static () => Entities()),
		new("entity-cleanup", "/hubs/default/entities/cleanup", "Cleanup scan", "Scan", Graph: false, static () => new FakeWorkflowStore()),
		new("workers", "/hubs/default/workers", "Workers", "Feature not available", Graph: false, static () => new FakeWorkflowStore()),
		new("admin", "/admin/hubs", "Task hubs", "Feature not available", Graph: false, static () => new FakeWorkflowStore()),
		new("not-found", "/hubs/default/approvals", "Page not found", "There is no page here", Graph: false, static () => new FakeWorkflowStore(), Interactive: false),
	];

	/// <summary>Gets the names of the screens, one test case each.</summary>
	public static TheoryData<string> ScreenNames => [.. _screens.Select(static screen => screen.Name)];

	[Theory]
	[MemberData(nameof(ScreenNames))]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Screen_HasNoSeriousOrCriticalViolations_AtPhoneAndDesktopWidth_InLightAndDark(string name)
	{
		Screen screen = _screens.Single(candidate => candidate.Name == name);

		using WasmWorkflowHost host = WasmWorkflowHost.Start(screen.Store(), new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);
		List<string> findings = [];

		// Desktop, light: the mode a browser starts in.
		Visit(page, screen);
		Scan(page, screen, BrowserViewport.Desktop, dark: false, findings);

		// Desktop, dark: the choice a user made before, which the shell keeps in a cookie and starts from.
		page.UseMode("Dark");
		Visit(page, screen);
		Scan(page, screen, BrowserViewport.Desktop, dark: true, findings);

		// Phone, dark: the page is loaded again at the new width, still dark.
		page.SetViewport(BrowserViewport.Phone);
		Visit(page, screen);
		Scan(page, screen, BrowserViewport.Phone, dark: true, findings);

		page.UseMode("Light");
		Visit(page, screen);
		Scan(page, screen, BrowserViewport.Phone, dark: false, findings);

		Assert.True(findings.Count == 0, string.Join(Environment.NewLine, [$"{findings.Count} finding(s) on {screen.Name}:", .. findings]));
	}

	private static FakeWorkflowStore Run(WorkflowStatus status, WorkflowStatus? ending) => new()
	{
		Snapshot = RunFixtures.Snapshot(status),
		History = RunFixtures.History(ending),
	};

	private static FakeWorkflowStore SlashRun() => new()
	{
		Snapshot = RunFixtures.Snapshot(WorkflowStatus.Completed, SLASH_ID),
		History = RunFixtures.History(WorkflowStatus.Completed),
	};

	private static FakeWorkflowStore Instances() => new()
	{
		QueryResult = new WorkflowQueryResult
		{
			Instances =
			[
				RunFixtures.Snapshot(WorkflowStatus.Completed),
				RunFixtures.Snapshot(WorkflowStatus.Failed, "order-43"),
				RunFixtures.Snapshot(WorkflowStatus.Running, "order-44"),
			],
		},
		Counts = new Dictionary<WorkflowStatus, long> { [WorkflowStatus.Completed] = 1, [WorkflowStatus.Failed] = 1, [WorkflowStatus.Running] = 1 },
	};

	private static FakeWorkflowStore Runs() => new()
	{
		Snapshot = RunFixtures.Snapshot(WorkflowStatus.Completed),
		RecentRuns = [RunFixtures.Snapshot(WorkflowStatus.Completed)],
		HistoriesById = new Dictionary<string, IReadOnlyList<WorkflowHistoryEnvelope>> { [RunFixtures.INSTANCE_ID] = RunFixtures.History(WorkflowStatus.Completed) },
	};

	private static FakeWorkflowStore Entities()
	{
		WorkflowEntityMetadata entity = new()
		{
			InstanceId = EntityInstanceId.Format("counter", "a11y-key"),
			LastModifiedTime = DateTime.UtcNow,
			State = "{\"count\":42}",
			LockedBy = EntityInstanceId.Format("caller", "1"),
		};

		return new FakeWorkflowStore
		{
			EntityQueryResult = new WorkflowEntityQueryResult { Entities = [entity] },
			EntityCount = 1,
			Entity = entity,
		};
	}

	// Loads the screen and waits until what it is for is there and the page is interactive, as a page that is not yet is
	// replaced by the one that is.
	private static void Visit(WasmWorkflowBrowser page, Screen screen)
	{
		page.Open(screen.Path);
		page.WaitForHeading(screen.Heading);

		// A redirect, or an id with slashes, must end where it is meant to: a page that answers elsewhere proves nothing.
		if (screen.Lands is not null)
		{
			Assert.True(page.IsAt(screen.Lands), $"{screen.Name} ended at {page.AbsolutePath}, not at {screen.Lands}.");
		}

		if (screen.Text is not null)
		{
			page.WaitForText(screen.Text);
		}

		if (screen.Graph)
		{
			page.WaitForInteractiveGraph();
		}

		// The page that was rendered ahead can be replaced by one that reads its data again, and shows a spinner meanwhile.
		if (screen.Interactive)
		{
			page.WaitUntilInteractive();

			// The new page can be without what it is for, and without a spinner, before it starts to read.
			if (screen.Text is not null)
			{
				page.WaitForText(screen.Text);
			}
		}

		// A trail comes from the links followed, so the screen is reached by following them again after every load.
		screen.Walk?.Invoke(page);
	}

	private static void Scan(WasmWorkflowBrowser page, Screen screen, BrowserViewport viewport, bool dark, List<string> findings)
	{
		string context = $"{screen.Name} at {viewport} in {(dark ? "dark" : "light")}";

		// What the combination says it is, before it is scanned.
		page.WaitUntil(() => string.Equals(page.BackgroundColor, dark ? DARK_BACKGROUND : LIGHT_BACKGROUND, StringComparison.Ordinal), $"the {(dark ? "dark" : "light")} page");

		if (viewport == BrowserViewport.Phone)
		{
			// The navigation is a drawer over the page on a phone, which is put away once the shell's script has run.
			if (screen.Interactive)
			{
				page.WaitUntil(() => !page.IsNavigationOpen, "the navigation to be put away");
			}

			if (page.ScrollsSideways)
			{
				findings.Add($"{context}: the page is wider than the window");
			}
		}

		findings.AddRange(page.SevereViolations(context));
	}

	/// <summary>One screen: where it is, what proves it has loaded, and what stands behind the API for it.</summary>
	/// <param name="Name">What the test case is called.</param>
	/// <param name="Path">The path and query.</param>
	/// <param name="Heading">The heading of the page.</param>
	/// <param name="Text">Text that is there once the page has what it shows, or <see langword="null"/>.</param>
	/// <param name="Graph">Whether the page has a run graph, which is interactive when it is marked ready.</param>
	/// <param name="Store">Makes the store behind the API.</param>
	/// <param name="Lands">The path the address ends at when it is not the one opened, or <see langword="null"/>.</param>
	/// <param name="Interactive">
	/// Whether the page has the shell's script, which puts the navigation away on a phone. An address with no page is
	/// rendered without a circuit, so there the navigation stays where it was drawn.
	/// </param>
	/// <param name="Walk">What leads from the loaded page to the one that is scanned, or <see langword="null"/>.</param>
	private sealed record Screen(string Name, string Path, string Heading, string? Text, bool Graph, Func<FakeWorkflowStore> Store, bool Interactive = true, string? Lands = null, Action<WasmWorkflowBrowser>? Walk = null);
}
