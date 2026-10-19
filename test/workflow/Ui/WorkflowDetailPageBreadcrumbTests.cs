// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using AngleSharp.Dom;

using GoldBull.Ui;
using GoldBull.Workflow.Ui.History;
using GoldBull.Workflow.Ui.Live;
using GoldBull.Workflow.Ui.Services;

using Lumeo;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// The breadcrumb of the instance page as a user meets it: through the router, over a chain of workflows in which each one
/// started the next. A click on a link is the click on its anchor followed by the navigation the browser makes, and Back and
/// Forward are navigations to the address that was shown before.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "CA1849:Call async methods when in an async method", Justification = "A click returns while its handler waits for a dialog; the awaited form would wait for the handler.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The responses a held call completes with are handed to the page, as the fake hands out its own.")]
public sealed class WorkflowDetailPageBreadcrumbTests : WorkflowUiTestContext
{
	private const string ROOT = "root";
	private const string CHILD = "child";
	private const string GRANDCHILD = "grandchild";
	private const string TREE = "tree";
	private const string STEP = "step";

	// The step node of the one child a run of these fixtures starts.
	private const int CHILD_STEP = 2;

	private static readonly string[] _chain = [ROOT, CHILD, GRANDCHILD, "fourth", "fifth"];

	private static readonly string[] _names = ["Order", "Shipment", "Label", "Print", "Ink"];

	private static readonly string[] _addressParameters = ["tab", "step", "execution", "name", "status", "id", "tag"];

	private readonly FakeUiPreferenceStore _preferences = new();

	public WorkflowDetailPageBreadcrumbTests()
	{
		Services.AddScoped<IUiPreferenceStore>(_ => _preferences);
		// The user may use a second hub, so that a switch of the hub has somewhere to go.
		ApiClient.ListHubsResponse = FakeWorkflowApiClient.Ok(new HubListResponse { Hubs = [new HubResponse { Name = "default" }, new HubResponse { Name = "other" }] });
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_CHILDREN, WorkflowApiFeatureNames.WORKFLOW_RESTART]);
	}

	private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

	private WorkflowTrail Trail => Services.GetRequiredService<WorkflowTrail>();

	[Fact]
	public void ADirectAddress_ShowsTheListAndThePageAlone()
	{
		Serve(GRANDCHILD);

		IRenderedComponent<Router> cut = this.RenderRoute(Of(GRANDCHILD));

		Expect(cut, "Workflows", "Label");
		Assert.Equal($"{Of(CHILD)}?execution=e-{CHILD}", ParentLink(cut));
	}

	[Theory]
	[InlineData(TREE)]
	[InlineData(STEP)]
	public async Task AChildOpenedFromTheTreeOrFromTheStepDetails_ShowsItsParent(string way)
	{
		IRenderedComponent<Router> cut = StartAt(ROOT);

		await OpenChildAsync(cut, way, CHILD).ConfigureAwait(true);

		Expect(cut, "Workflows", "Order", "Shipment");
		Assert.Equal(["workflow/hubs/default/instances", Of(ROOT)], CrumbLinks(cut));
		IElement navigation = cut.Find("nav.wf-breadcrumb");
		Assert.Equal("Workflow trail", navigation.GetAttribute("aria-label"));
		Assert.Equal("Shipment", Assert.Single(navigation.QuerySelectorAll("[aria-current=page]")).TextContent.Trim());
		Assert.Equal($"{Of(ROOT)}?execution=e-{ROOT}", ParentLink(cut));
	}

	[Fact]
	public async Task AGrandchildOpenedFromTheTreeOfTheRoot_ShowsTheChildBetween()
	{
		IRenderedComponent<Router> cut = StartAt(ROOT);
		ApiClient.ChildPages[(CHILD, string.Empty)] = FakeWorkflowApiClient.Ok(new WorkflowPageResponse { Instances = [Instance(GRANDCHILD)] });
		await TabAsync(cut, "overview").ConfigureAwait(true);
		cut.WaitForElement(".wf-children a");

		await cut.Find(".wf-children [role=treeitem]").Children[0].QuerySelector("button")!.ClickAsync(new MouseEventArgs()).ConfigureAwait(true);
		await FollowAsync(cut, ".wf-children a", GRANDCHILD).ConfigureAwait(true);

		Expect(cut, "Workflows", "Order", "Shipment", "Label");
		Assert.Equal(["workflow/hubs/default/instances", Of(ROOT), Of(CHILD)], CrumbLinks(cut));
	}

	[Fact]
	public async Task ACrumbEndsTheTrailThere_AndBackAndForwardGiveTheLongerOneAgain()
	{
		IRenderedComponent<Router> cut = await WalkToGrandchildAsync().ConfigureAwait(true);

		// The crumb of the root is a link of the page like any other.
		await GoAsync(cut, CrumbLinks(cut)[1]).ConfigureAwait(true);
		Expect(cut, "Workflows", "Order");

		// Back of the browser to the page the crumb was on, then Forward to the root, then two entries back to the child.
		await GoAsync(cut, Of(GRANDCHILD)).ConfigureAwait(true);
		Expect(cut, "Workflows", "Order", "Shipment", "Label");
		await GoAsync(cut, Of(ROOT)).ConfigureAwait(true);
		Expect(cut, "Workflows", "Order");
		await GoAsync(cut, Of(CHILD)).ConfigureAwait(true);
		Expect(cut, "Workflows", "Order", "Shipment");
	}

	[Fact]
	public async Task TheParentLinkOfAWalkedPage_EndsTheTrailAtTheParent()
	{
		IRenderedComponent<Router> cut = await WalkToGrandchildAsync().ConfigureAwait(true);

		await GoAsync(cut, ParentLink(cut)).ConfigureAwait(true);

		Expect(cut, "Workflows", "Order", "Shipment");
	}

	[Fact]
	public async Task TheParentLinkOfADirectVisit_StartsAtTheParent()
	{
		Serve(GRANDCHILD);
		IRenderedComponent<Router> cut = this.RenderRoute(Of(GRANDCHILD));
		Expect(cut, "Workflows", "Label");

		await GoAsync(cut, ParentLink(cut)).ConfigureAwait(true);

		Expect(cut, "Workflows", "Shipment");
	}

	[Fact]
	public async Task AWorkflowIsNeverInTheTrailTwice()
	{
		IRenderedComponent<Router> cut = StartAt(ROOT);
		await OpenChildAsync(cut, TREE, CHILD).ConfigureAwait(true);
		// The grandchild's run names the root as the workflow it started.
		await ClickAsync(cut, ".wf-children a", GRANDCHILD, "overview").ConfigureAwait(true);
		await cut.InvokeAsync(() =>
		{
			Serve(GRANDCHILD, starts: ROOT);
			Navigation.NavigateTo(Of(GRANDCHILD));
		}).ConfigureAwait(true);
		Expect(cut, "Workflows", "Order", "Shipment", "Label");

		await TabAsync(cut, "overview").ConfigureAwait(true);
		await FollowAsync(cut, ".wf-children a", ROOT).ConfigureAwait(true);

		Expect(cut, "Workflows", "Order");

		// What lay after the root left the trail with that, so Back finds the page alone.
		await GoAsync(cut, Of(GRANDCHILD)).ConfigureAwait(true);
		Expect(cut, "Workflows", "Label");
	}

	[Fact]
	public async Task AChangeOfStepTabOrExecution_KeepsTheTrail()
	{
		IRenderedComponent<Router> cut = StartAt(ROOT);
		await OpenChildAsync(cut, TREE, CHILD).ConfigureAwait(true);
		await cut.InvokeAsync(() => ApiClient.ListWorkflowExecutionsResponse = FakeWorkflowApiClient.Ok<IReadOnlyList<WorkflowInstanceResponse>>(
			[Instance(CHILD), Instance(CHILD) with { ExecutionId = "e-before" }])).ConfigureAwait(true);

		foreach ((string name, object value) in new (string, object)[] { ("tab", "history"), ("step", CHILD_STEP), ("execution", "e-before"), ("tab", "overview") })
		{
			await cut.InvokeAsync(() => Navigation.NavigateTo(Navigation.GetUriWithQueryParameters(new Dictionary<string, object?>(StringComparer.Ordinal) { [name] = value }))).ConfigureAwait(true);

			Expect(cut, "Workflows", "Order", "Shipment");
		}

		// The crumb of the page then leads to the execution it showed last.
		await OpenChildAsync(cut, TREE, GRANDCHILD).ConfigureAwait(true);
		Expect(cut, "Workflows", "Order", "Shipment", "Label");
		Assert.Equal($"{Of(CHILD)}?execution=e-before", CrumbLinks(cut)[2]);
	}

	[Fact]
	public async Task ALiveRefresh_KeepsTheTrail_AndTheBreadcrumbReadsNothing()
	{
		IRenderedComponent<Router> cut = await WalkToGrandchildAsync().ConfigureAwait(true);
		// One read for each page that was shown, none for what the crumbs name.
		string[] walked = [$"get:default:{ROOT}", $"get:default:{CHILD}", $"get:default:{GRANDCHILD}"];
		Assert.Equal(walked, Reads());
		cut.WaitForAssertion(() => Assert.Equal([$"default:{GRANDCHILD}"], LiveService.Following));

		await LiveService.NotifyAsync(WorkflowLiveRefreshReason.Change).ConfigureAwait(true);

		Expect(cut, "Workflows", "Order", "Shipment", "Label");
		Assert.Equal([.. walked, $"get:default:{GRANDCHILD}"], Reads());
	}

	[Fact]
	public async Task TheTrail_ShowsWhileThePageLoads()
	{
		IRenderedComponent<Router> cut = StartAt(ROOT);
		await ClickAsync(cut, ".wf-children a", CHILD, "overview").ConfigureAwait(true);
		TaskCompletionSource<ApiResponse<WorkflowInstanceResponse>> held = new();

		await cut.InvokeAsync(() =>
		{
			ApiClient.GetWorkflowPending = held.Task;
			Navigation.NavigateTo(Of(CHILD));
		}).ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Equal(["Workflows", "Order", CHILD], Crumbs(cut)));
		NoHeadingFromTheTrail(cut);
		held.SetResult(FakeWorkflowApiClient.Ok(Instance(CHILD)));
		Expect(cut, "Workflows", "Order", "Shipment");
	}

	[Fact]
	public async Task TheTrail_ShowsOnAPageThatIsNotFound()
	{
		IRenderedComponent<Router> cut = StartAt(ROOT);
		await ClickAsync(cut, ".wf-children a", CHILD, "overview").ConfigureAwait(true);

		await cut.InvokeAsync(() =>
		{
			ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.NotFound<WorkflowInstanceResponse>();
			Navigation.NavigateTo(Of(CHILD));
		}).ConfigureAwait(true);

		cut.WaitForElement("[data-testid=wf-alert]");
		Assert.Equal(["Workflows", "Order", CHILD], Crumbs(cut));
		NoHeadingFromTheTrail(cut);
	}

	[Fact]
	public async Task TheTrail_ShowsAfterAPurge()
	{
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<Router> cut = StartAt(ROOT);
		await OpenChildAsync(cut, TREE, CHILD, status: "Completed").ConfigureAwait(true);
		Expect(cut, "Workflows", "Order", "Shipment");

		Button(cut, "Purge").Click();
		dialogHost.WaitForElement("[data-testid=confirm-ok]").Click();

		cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid=wf-detail-header]")));
		Assert.Contains($"purge:default:{CHILD}", ApiClient.Calls);
		Assert.Equal(["Workflows", "Order", "Shipment"], Crumbs(cut));
		NoHeadingFromTheTrail(cut);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task LeavingToTheList_ForgetsTheTrail_ByARowAndByBack(bool byRow)
	{
		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse { Instances = [Instance(GRANDCHILD)] });
		IRenderedComponent<Router> cut = await WalkToGrandchildAsync().ConfigureAwait(true);

		await cut.InvokeAsync(() => Navigation.NavigateTo("workflow/hubs/default/instances?status=Running")).ConfigureAwait(true);
		cut.WaitForElement("tbody a");

		// A row of the list, or Back of the browser to the page that was left.
		string address = byRow ? cut.Find("tbody a").GetAttribute("href")! : Of(GRANDCHILD);
		Assert.Equal(Of(GRANDCHILD), address);
		await GoAsync(cut, address).ConfigureAwait(true);

		// Either way: the list and the page, and the list crumb leads to the list as it was filtered. The header still says
		// whose child the page is.
		Expect(cut, "Workflows", "Label");
		Assert.Equal(["workflow/hubs/default/instances?status=Running"], CrumbLinks(cut));
		Assert.Equal($"{Of(CHILD)}?execution=e-{CHILD}", ParentLink(cut));
	}

	[Fact]
	public async Task SwitchingTheHub_ForgetsTheTrail()
	{
		IRenderedComponent<Router> cut = await WalkToGrandchildAsync().ConfigureAwait(true);

		// The switcher leads from an instance page to the list of the other hub.
		await cut.InvokeAsync(() => Navigation.NavigateTo("workflow/hubs/other/instances")).ConfigureAwait(true);
		cut.WaitForAssertion(() =>
		{
			Assert.Equal("Workflows", Assert.Single(cut.FindAll("h1")).TextContent.Trim());
			Assert.Empty(cut.FindAll(".wf-breadcrumb"));
		});
		await GoAsync(cut, Of(GRANDCHILD)).ConfigureAwait(true);

		Expect(cut, "Workflows", "Label");
	}

	[Fact]
	public async Task TheSameInstanceIdInAnotherHub_HasNoTrail_AndEndsTheOneThereWas()
	{
		IRenderedComponent<Router> cut = await WalkToGrandchildAsync().ConfigureAwait(true);

		await GoAsync(cut, "workflow/hubs/other/instances/" + GRANDCHILD).ConfigureAwait(true);
		Expect(cut, "Workflows", "Label");
		Assert.Contains($"get:other:{GRANDCHILD}", ApiClient.Calls);

		await GoAsync(cut, Of(GRANDCHILD)).ConfigureAwait(true);
		Expect(cut, "Workflows", "Label");
	}

	[Fact]
	public async Task ARestart_StartsANewTrail()
	{
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<Router> cut = StartAt(ROOT);
		// Only an instance that no other one started is restarted.
		await OpenChildAsync(cut, TREE, CHILD, status: "Failed", ofItsOwn: true).ConfigureAwait(true);
		Expect(cut, "Workflows", "Order", "Shipment");

		Button(cut, "Restart").Click();
		await cut.InvokeAsync(() => ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance(CHILD) with { InstanceId = "restarted", ParentInstanceId = null }))
			.ConfigureAwait(true);
		dialogHost.WaitForElement("[data-testid=wf-restart-ok]").Click();

		cut.WaitForAssertion(() => Assert.EndsWith("/instances/restarted", Navigation.Uri, StringComparison.Ordinal));
		Expect(cut, "Workflows", "Shipment");
		Assert.Equal(["workflow/hubs/default/instances"], CrumbLinks(cut));
	}

	[Theory]
	[InlineData(TREE, 0, true, false, false, false)]
	[InlineData(TREE, 0, false, true, false, false)]
	[InlineData(TREE, 0, false, false, true, false)]
	[InlineData(TREE, 0, false, false, false, true)]
	[InlineData(TREE, 1, false, false, false, false)]
	[InlineData(STEP, 0, true, false, false, false)]
	[InlineData(STEP, 0, false, true, false, false)]
	[InlineData(STEP, 0, false, false, true, false)]
	[InlineData(STEP, 0, false, false, false, true)]
	[InlineData(STEP, 1, false, false, false, false)]
	public async Task AClickWithAModifierOrTheMiddleButton_AddsNothing(string way, int button, bool ctrl, bool meta, bool shift, bool alt)
	{
		IRenderedComponent<Router> cut = StartAt(ROOT);

		await ClickAsync(cut, Selector(way), CHILD, TabOf(way), new MouseEventArgs { Button = button, CtrlKey = ctrl, MetaKey = meta, ShiftKey = shift, AltKey = alt })
			.ConfigureAwait(true);
		// The click opens the child elsewhere. This tab goes there afterwards by some other way.
		await GoAsync(cut, Of(CHILD)).ConfigureAwait(true);

		Expect(cut, "Workflows", "Shipment");
	}

	[Theory]
	[InlineData(TREE, true)]
	[InlineData(TREE, false)]
	[InlineData(STEP, true)]
	[InlineData(STEP, false)]
	public async Task TheClickAndTheNavigation_GiveOneResult_InEitherOrder(string way, bool clickFirst)
	{
		IRenderedComponent<Router> cut = StartAt(ROOT);
		await TabAsync(cut, TabOf(way)).ConfigureAwait(true);
		cut.WaitForElement(Selector(way));
		// What the anchor was drawn with, so that it can be called after the page has shown the child as well.
		EventCallback<MouseEventArgs> click = (EventCallback<MouseEventArgs>)cut.FindComponents<Lumeo.Link>()
			.First(link => link.Instance.Href == Of(CHILD) && link.Instance.AdditionalAttributes?.ContainsKey("onclick") == true)
			.Instance.AdditionalAttributes!["onclick"];

		if (clickFirst)
		{
			await cut.InvokeAsync(() => click.InvokeAsync(new MouseEventArgs())).ConfigureAwait(true);
		}

		await GoAsync(cut, Of(CHILD)).ConfigureAwait(true);
		Expect(cut, clickFirst ? ["Workflows", "Order", "Shipment"] : ["Workflows", "Shipment"]);

		if (!clickFirst)
		{
			await cut.InvokeAsync(() => click.InvokeAsync(new MouseEventArgs())).ConfigureAwait(true);
		}

		Expect(cut, "Workflows", "Order", "Shipment");
	}

	[Fact]
	public async Task TheListCrumb_KeepsTheFiltersOfTheList_AlongTheWholeWalk()
	{
		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse { Instances = [Instance(ROOT)] });
		Serve(ROOT);
		IRenderedComponent<Router> cut = this.RenderRoute("workflow/hubs/default/instances?name=Order&status=Running");
		cut.WaitForElement("tbody a");

		await GoAsync(cut, cut.Find("tbody a").GetAttribute("href")!).ConfigureAwait(true);
		await OpenChildAsync(cut, TREE, CHILD).ConfigureAwait(true);

		Expect(cut, "Workflows", "Order", "Shipment");
		Assert.Equal("workflow/hubs/default/instances?name=Order&status=Running", cut.Find("[data-testid=wf-detail-back]").GetAttribute("href"));
	}

	[Fact]
	public async Task ALongWalk_ShowsItsEnds_AndTheRestOnRequest()
	{
		IRenderedComponent<Router> cut = StartAt(ROOT);

		foreach (string next in _chain.Skip(1))
		{
			await OpenChildAsync(cut, STEP, next).ConfigureAwait(true);
		}

		Expect(cut, "Workflows", "Order", "Show 1 more level", "Label", "Print", "Ink");
		await cut.Find("[data-testid=wf-breadcrumb-expand]").ClickAsync(new MouseEventArgs()).ConfigureAwait(true);

		Expect(cut, "Workflows", "Order", "Shipment", "Label", "Print", "Ink");
	}

	[Fact]
	public async Task AChildWithoutAPageOfItsOwn_AddsNothing()
	{
		const string DOTTED = "a/../b";
		Serve(ROOT, starts: DOTTED);
		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse { Instances = [Instance(CHILD) with { InstanceId = DOTTED }] });
		IRenderedComponent<Router> cut = this.RenderRoute(Of(ROOT) + "?tab=overview");
		cut.WaitForElement(".wf-children a");
		IElement link = cut.Find(".wf-children a");
		string address = link.GetAttribute("href")!;
		Assert.Equal("workflow/hubs/default/instances?id=a%2F..%2Fb", address);

		await link.ClickAsync(new MouseEventArgs()).ConfigureAwait(true);
		await cut.InvokeAsync(() => Navigation.NavigateTo(address)).ConfigureAwait(true);

		// The list, filtered to that id; there is no instance page and so no breadcrumb.
		cut.WaitForElement("tbody a");
		Assert.Empty(cut.FindAll(".wf-breadcrumb"));
		await GoAsync(cut, Of(ROOT)).ConfigureAwait(true);
		Expect(cut, "Workflows", "Order");
	}

	[Fact]
	public async Task NothingOfTheTrail_IsWrittenAnywhere()
	{
		// Every script module the screens load, so that what is called on one is seen too.
		BunitJSModuleInterop modules = JSInterop.SetupModule(static _ => true);
		modules.Mode = JSRuntimeMode.Loose;
		List<string> addresses = [];
		IRenderedComponent<Router> cut = StartAt(ROOT);
		Navigation.LocationChanged += (_, change) => addresses.Add(change.Location);

		await OpenChildAsync(cut, TREE, CHILD).ConfigureAwait(true);
		await OpenChildAsync(cut, STEP, GRANDCHILD).ConfigureAwait(true);
		await GoAsync(cut, CrumbLinks(cut)[1]).ConfigureAwait(true);
		Expect(cut, "Workflows", "Order");

		// The address says which instance and what of it is shown, and holds nothing of the way there.
		Assert.All(addresses, address => Assert.All(
			new Uri(address).Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries),
			pair => Assert.Contains(pair.Split('=')[0], _addressParameters)));
		Assert.NotEmpty(addresses);
		// No script writes to the storage of the browser or to a cookie, and none is handed an instance of the walk.
		JSRuntimeInvocation[] scripts = [.. JSInterop.Invocations, .. modules.Invocations];
		Assert.NotEmpty(scripts);
		Assert.DoesNotContain(scripts, static call => call.Identifier.Contains("storage", StringComparison.OrdinalIgnoreCase)
			|| call.Identifier.Contains("cookie", StringComparison.OrdinalIgnoreCase)
			|| call.Identifier == "eval");
		Assert.All(scripts.SelectMany(static call => call.Arguments).OfType<string>(), static argument =>
		{
			Assert.DoesNotContain(ROOT, argument, StringComparison.Ordinal);
			Assert.DoesNotContain(CHILD, argument, StringComparison.Ordinal);
		});
		// The preferences of the user hold the hub used last, which the gate of the screen writes, and nothing else.
		cut.WaitForAssertion(() => Assert.NotEmpty(_preferences.Writes));
		Assert.All(_preferences.Writes, static write =>
		{
			Assert.StartsWith("workflow.last-hub-", write.Key, StringComparison.Ordinal);
			Assert.Equal("\"default\"", write.Json);
		});
	}

	private static string Of(string instanceId) => "workflow/hubs/default/instances/" + instanceId;

	private static string Selector(string way) => way == TREE ? ".wf-children a" : ".wf-step a";

	private static string TabOf(string way) => way == TREE ? "overview" : "step";

	private static WorkflowInstanceResponse Instance(string instanceId)
	{
		int level = Array.IndexOf(_chain, instanceId);

		return new()
		{
			InstanceId = instanceId,
			ExecutionId = "e-" + instanceId,
			Name = level < 0 ? "Other" : _names[level],
			Status = "Running",
			ParentInstanceId = level > 0 ? _chain[level - 1] : null,
			ParentExecutionId = level > 0 ? "e-" + _chain[level - 1] : null,
			CreatedTime = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
			LastUpdatedTime = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
		};
	}

	private static string[] Crumbs(IRenderedComponent<Router> cut)
		=> [.. cut.FindAll(".wf-breadcrumb ol > li:not([aria-hidden=true])").Select(static item => item.TextContent.Trim())];

	private static string[] CrumbLinks(IRenderedComponent<Router> cut)
		=> [.. cut.FindAll(".wf-breadcrumb a").Select(static link => link.GetAttribute("href")!)];

	private static string ParentLink(IRenderedComponent<Router> cut) => cut.Find("[data-testid=wf-detail-parent] a").GetAttribute("href")!;

	private static IElement Button(IRenderedComponent<Router> cut, string text)
		=> cut.FindAll("[data-testid=wf-detail-actions] button").Single(button => button.TextContent.Trim() == text);

	// A page that is not shown whole, on which the breadcrumb must not bring a heading of its own.
	private static void NoHeadingFromTheTrail(IRenderedComponent<Router> cut)
	{
		Assert.InRange(cut.FindAll("h1").Count, 0, 1);
		Assert.Empty(cut.FindAll(".wf-breadcrumb h1, .wf-breadcrumb h2, .wf-breadcrumb h3, .wf-breadcrumb [role=heading]"));
	}

	// The crumbs of a page that has been read, which has one heading.
	private static void Expect(IRenderedComponent<Router> cut, params string[] crumbs)
		=> cut.WaitForAssertion(() =>
		{
			Assert.Equal(crumbs, Crumbs(cut));
			Assert.Single(cut.FindAll("h1"));
		});

	// What the API answers from now on: the instance, and a run of it that started one child, the next of the chain unless
	// another one is named.
	private void Serve(string instanceId, string? starts = null)
	{
		int level = Array.IndexOf(_chain, instanceId);
		string? child = starts ?? (level >= 0 && level + 1 < _chain.Length ? _chain[level + 1] : null);
		int childLevel = child is null ? -1 : Array.IndexOf(_chain, child);
		JsonObject[] records = child is null
			? [RunGraphFixtures.Turn(), RunGraphFixtures.Started("{}")]
			: [RunGraphFixtures.Turn(), RunGraphFixtures.Started("{}"), RunGraphFixtures.SubWorkflowCreated(0, childLevel < 0 ? "Other" : _names[childLevel], child)];
		IReadOnlyList<WorkflowHistoryEventResponse> history = RunGraphFixtures.History(records);

		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance(instanceId));
		ApiClient.GetWorkflowHistoryPageResponse = FakeWorkflowApiClient.Ok(RunGraphSummaryRows.Of(history));

		foreach (WorkflowHistoryEventResponse row in history)
		{
			ApiClient.HistoryEvents[row.SequenceNumber] = row;
		}
	}

	private IRenderedComponent<Router> StartAt(string instanceId)
	{
		Serve(instanceId);
		IRenderedComponent<Router> cut = this.RenderRoute(Of(instanceId));
		cut.WaitForAssertion(() => Assert.Single(cut.FindAll("h1")));

		return cut;
	}

	// A navigation to an address, with the API answering for the instance the address names.
	private Task GoAsync(IRenderedComponent<Router> cut, string address)
		=> cut.InvokeAsync(() =>
		{
			Serve(address.Split('?')[0].Split('/')[^1]);
			Navigation.NavigateTo(address);
		});

	private Task TabAsync(IRenderedComponent<Router> cut, string tab)
		=> cut.InvokeAsync(() => Navigation.NavigateTo(tab == "step"
			? Navigation.GetUriWithQueryParameter("step", CHILD_STEP)
			: Navigation.GetUriWithQueryParameter("tab", tab)));

	// Clicks the link of the page that leads to an instance, on the tab that has it.
	private async Task ClickAsync(IRenderedComponent<Router> cut, string selector, string instanceId, string? tab = null, MouseEventArgs? click = null)
	{
		if (tab is not null)
		{
			await TabAsync(cut, tab).ConfigureAwait(true);
		}

		cut.WaitForAssertion(() => Assert.Contains(cut.FindAll(selector), link => link.GetAttribute("href") == Of(instanceId)));
		await cut.FindAll(selector).First(link => link.GetAttribute("href") == Of(instanceId)).ClickAsync(click ?? new MouseEventArgs()).ConfigureAwait(true);
	}

	private async Task FollowAsync(IRenderedComponent<Router> cut, string selector, string instanceId)
	{
		await ClickAsync(cut, selector, instanceId).ConfigureAwait(true);
		await GoAsync(cut, Of(instanceId)).ConfigureAwait(true);
	}

	private async Task OpenChildAsync(IRenderedComponent<Router> cut, string way, string instanceId, string? status = null, bool ofItsOwn = false)
	{
		await ClickAsync(cut, Selector(way), instanceId, TabOf(way)).ConfigureAwait(true);
		await cut.InvokeAsync(() =>
		{
			Serve(instanceId);
			WorkflowInstanceResponse child = Instance(instanceId) with { Status = status ?? "Running" };
			ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(ofItsOwn ? child with { ParentInstanceId = null, ParentExecutionId = null } : child);
			Navigation.NavigateTo(Of(instanceId));
		}).ConfigureAwait(true);
		cut.WaitForAssertion(() => Assert.Single(cut.FindAll("h1")));
	}

	// From the root to the grandchild by the tree of each page.
	private async Task<IRenderedComponent<Router>> WalkToGrandchildAsync()
	{
		IRenderedComponent<Router> cut = StartAt(ROOT);
		await OpenChildAsync(cut, TREE, CHILD).ConfigureAwait(true);
		await OpenChildAsync(cut, TREE, GRANDCHILD).ConfigureAwait(true);
		Expect(cut, "Workflows", "Order", "Shipment", "Label");

		return cut;
	}

	private string[] Reads() => [.. ApiClient.Calls.Where(static call => call.StartsWith("get:", StringComparison.Ordinal))];
}
