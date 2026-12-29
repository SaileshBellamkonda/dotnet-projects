// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using GoldBull.Workflow.Ui.Services;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers what <see cref="WorkflowDetailPage"/> says about an execution besides its graph: the overview tab, the failure
/// panel, the history tab, the copy into the start form, and that no payload shows before a node is selected.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowDetailPageOverviewTests : WorkflowUiTestContext
{
	private static readonly DateTimeOffset _created = new(2026, 1, 2, 3, 0, 0, TimeSpan.Zero);

	[Fact]
	public void TheOverview_ShowsCustomStatusTagsParentAndChildren()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("Failed") with
		{
			CustomStatus = "{\"stage\":\"packing\"}",
			Tags = new Dictionary<string, string>(StringComparer.Ordinal) { ["env"] = "prod" },
			ParentInstanceId = "parent-1",
			ParentExecutionId = "p-e1",
		});
		ApiClient.GetWorkflowHistoryPageResponse = FakeWorkflowApiClient.Ok(RunGraphSummaryRows.Of(RunGraphFixtures.SubWorkflow));
		Navigation.NavigateTo("?tab=overview");

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		Assert.Contains("env:prod", cut.Find(".wf-tags").TextContent, StringComparison.Ordinal);
		Assert.Contains("packing", cut.Find(".wf-custom-status").TextContent, StringComparison.Ordinal);
		Assert.Contains(cut.FindAll("a"), static link => link.GetAttribute("href") == "workflow/hubs/default/instances/parent-1?execution=p-e1");
		Assert.Equal(
			["workflow/hubs/default/instances/order-42%3A0", "workflow/hubs/default/instances/order-42%3A1"],
			cut.FindAll(".wf-children a").Select(static link => link.GetAttribute("href")!));
	}

	[Fact]
	public void TheOverview_ListsTheTimersHistoryHasNoEndFor()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("Running"));
		ApiClient.GetWorkflowHistoryPageResponse = FakeWorkflowApiClient.Ok(RunGraphSummaryRows.Of(RunGraphFixtures.History(
			RunGraphFixtures.Turn(),
			RunGraphFixtures.Started("{}", deadline: "2026-01-02T05:00:00Z"),
			RunGraphFixtures.Timer(0),
			RunGraphFixtures.Timer(1, eventName: "Receipt"))));
		Navigation.NavigateTo("?tab=overview");

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		string[] timers = [.. cut.FindAll(".wf-timers li").Select(static item => item.TextContent)];
		Assert.Equal(3, timers.Length);
		Assert.Contains("Execution deadline", timers[0], StringComparison.Ordinal);
		Assert.Contains("Timer", timers[1], StringComparison.Ordinal);
		Assert.Contains("Time limit of event 'Receipt'", timers[2], StringComparison.Ordinal);
	}

	[Fact]
	public void NoInputAndNoOutput_ShowBeforeANodeIsSelected()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("Completed") with { Input = "\"secret-input\"", Output = "\"secret-output\"" });
		ApiClient.GetWorkflowHistoryPageResponse = FakeWorkflowApiClient.Ok<IReadOnlyList<WorkflowHistoryEventResponse>>([]);
		Navigation.NavigateTo("?tab=overview");

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		Assert.DoesNotContain("secret-input", cut.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain("secret-output", cut.Markup, StringComparison.Ordinal);

		Navigation.NavigateTo("?tab=overview&step=-1");

		cut.WaitForAssertion(() => Assert.Contains("secret-input", cut.Find(".wf-step-input").TextContent, StringComparison.Ordinal));
	}

	[Fact]
	public void AFailedExecution_SaysWhyAndLeadsToTheFailedStep()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("Failed"));
		ApiClient.GetWorkflowHistoryPageResponse = FakeWorkflowApiClient.Ok(RunGraphSummaryRows.Of(RunGraphFixtures.SubWorkflow));
		foreach (WorkflowHistoryEventResponse row in RunGraphFixtures.SubWorkflow)
		{
			ApiClient.HistoryEvents[row.SequenceNumber] = row;
		}

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		Assert.Contains("System.InvalidOperationException: The workflow failed.", cut.Find("[data-testid=wf-detail-failure]").TextContent, StringComparison.Ordinal);

		cut.FindAll("[data-testid=wf-detail-failure] button").Single(static button => button.TextContent.Contains("Invoice", StringComparison.Ordinal)).Click();

		cut.WaitForAssertion(() => Assert.Contains("no stock", cut.Find(".wf-step-failure").TextContent, StringComparison.Ordinal));
	}

	[Fact]
	public void ACompletedExecution_HasNoFailurePanel()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("Completed"));
		ApiClient.GetWorkflowHistoryPageResponse = FakeWorkflowApiClient.Ok(RunGraphSummaryRows.Of(RunGraphFixtures.Sequential));

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		Assert.Empty(cut.FindAll("[data-testid=wf-detail-failure]"));
	}

	[Fact]
	public void TheHistoryTab_ListsEveryEvent()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("Completed"));
		ApiClient.GetWorkflowHistoryPageResponse = FakeWorkflowApiClient.Ok(RunGraphSummaryRows.Of(RunGraphFixtures.Sequential));
		Navigation.NavigateTo("?tab=history");

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		Assert.Equal(RunGraphFixtures.Sequential.Count, cut.FindAll("[data-testid=wf-history] tbody tr").Count);

		// The kit's record table stacks into cards on a phone: it names its role and labels each cell with its column.
		AngleSharp.Dom.IElement table = cut.Find("[data-testid=wf-history] [data-testid=record-table]");
		Assert.Equal("table", table.GetAttribute("role"));
		Assert.Equal("History events", table.GetAttribute("aria-label"));
		Assert.Equal(
			["#", "Event", "Event id", "Timestamp"],
			cut.Find("[data-testid=wf-history] tbody tr").QuerySelectorAll("td").Select(static cell => cell.GetAttribute("data-label")));
	}

	[Fact]
	public void TheCopyIntoTheStartForm_IsALinkForAUserWhoMayStart()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("Completed"));

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		IElement link = cut.FindAll("a").Single(static candidate => candidate.TextContent.Contains("Clone with input", StringComparison.Ordinal));
		Assert.Equal("workflow/hubs/default/start?from=i-1", link.GetAttribute("href"));
	}

	[Fact]
	public void AUserWhoMayNotStart_IsOfferedNoCopy()
	{
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Ok(new EntrypointResponse
		{
			TaskHub = "default",
			Features = new Dictionary<string, bool>(StringComparer.Ordinal),
			Authorized = WorkflowApiPolicyNames.All.ToDictionary(
				static policy => policy,
				static policy => policy != WorkflowApiPolicyNames.WORKFLOWS_CREATE,
				StringComparer.Ordinal),
		});
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("Completed"));

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		Assert.DoesNotContain("Clone with input", cut.Markup, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void OnlyAHiddenInstance_IsMarkedInTheHeader_WithoutAnyCapability(bool hidden)
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("Completed") with { IsHidden = hidden });

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		IReadOnlyList<IElement> badges = cut.FindAll("[data-testid=wf-detail-header] [data-testid=wf-hidden-badge]");
		Assert.Equal(hidden ? ["Hidden"] : [], badges.Select(static badge => badge.TextContent.Trim()));
		Assert.Equal("Order", Assert.Single(cut.FindAll("h1")).TextContent.Trim());
	}

	[Fact]
	public void AHiddenInstance_LinksBackToItsParent()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("Completed") with { IsHidden = true, ParentInstanceId = "parent-1" });

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		Assert.Equal("workflow/hubs/default/instances/parent-1", cut.Find("[data-testid=wf-detail-parent] a").GetAttribute("href"));
	}

	[Fact]
	public void TheChildrenOfARun_AreListedThoughTheyAreHidden_AndTheirHiddenChildrenAreMarked()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_CHILDREN, WorkflowApiFeatureNames.WORKFLOW_HIDDEN]);
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("Failed"));
		ApiClient.GetWorkflowHistoryPageResponse = FakeWorkflowApiClient.Ok(RunGraphSummaryRows.Of(RunGraphFixtures.SubWorkflow));
		ApiClient.ChildPages[("order-42:0", string.Empty)] = FakeWorkflowApiClient.Ok(new WorkflowPageResponse
		{
			Instances = [Instance("Completed") with { InstanceId = "grandchild", IsHidden = true }],
		});
		Navigation.NavigateTo("?tab=overview");

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		Assert.Equal(
			["workflow/hubs/default/instances/order-42%3A0", "workflow/hubs/default/instances/order-42%3A1"],
			cut.FindAll(".wf-children a").Select(static link => link.GetAttribute("href")!));

		cut.FindAll(".wf-children [role=treeitem]")[0].Children[0].QuerySelector("button")!.Click();

		cut.WaitForAssertion(() => Assert.Contains(cut.FindAll(".wf-children a"), static link => link.GetAttribute("href") == "workflow/hubs/default/instances/grandchild"));
		Assert.Equal("Hidden", Assert.Single(cut.FindAll(".wf-children [data-testid=wf-hidden-badge]")).TextContent.Trim());
		// The children are asked for with no choice about hidden ones: the API returns them all, and nothing else asks.
		Assert.Contains(ApiClient.Calls, static call => call.StartsWith("children:default:order-42:0:", StringComparison.Ordinal));
		Assert.Null(ApiClient.LastListWorkflowsIncludeHidden);
	}

	[Theory]
	[InlineData("tree", "?tab=overview", ".wf-children a")]
	[InlineData("step", "?step=2", ".wf-step a")]
	public async Task AChildOpenedByAClick_ShowsItsParentFirstOnItsPage(string way, string query, string link)
	{
		ArgumentNullException.ThrowIfNull(way);
		OfferSubWorkflows(RunGraphFixtures.SubWorkflow);
		IRenderedComponent<Router> cut = this.RenderRoute("workflow/hubs/default/instances/i-1" + query);
		cut.WaitForElement(link);

		string href = cut.FindAll(link)[0].GetAttribute("href")!;
		Assert.Equal("workflow/hubs/default/instances/order-42%3A0", href);
		await cut.FindAll(link)[0].ClickAsync(new MouseEventArgs()).ConfigureAwait(true);
		// The child is never read, so what is known of it is what the click said.
		ApiClient.GetWorkflowPending = new TaskCompletionSource<ApiResponse<WorkflowInstanceResponse>>().Task;
		await cut.InvokeAsync(() => Navigation.NavigateTo(href)).ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Equal(["Workflows", "Order", "order-42:0"], Crumbs(cut)));
		await cut.InvokeAsync(() =>
		{
			Trail.Opened("default", "order-42:0", [], new TrailEntry("further", Name: null, ExecutionId: null));
			Trail.Arrived("default", "further", executionId: null);
		}).ConfigureAwait(true);
		// The tree and the step panel record the same entry, the name of the child included.
		Assert.Equal("Ship", Trail.Ancestors[^1].Name);
	}

	[Theory]
	[InlineData("?tab=overview", ".wf-children a")]
	[InlineData("?step=2", ".wf-step a")]
	public async Task AClickHandledAfterTheChildArrived_IsStillRecorded(string query, string link)
	{
		OfferSubWorkflows(RunGraphFixtures.SubWorkflow);
		IRenderedComponent<Router> cut = this.RenderRoute("workflow/hubs/default/instances/i-1" + query);
		cut.WaitForElement(link);
		string href = cut.FindAll(link)[0].GetAttribute("href")!;
		// What the anchor was drawn with, which the browser may report once the page already shows the child.
		EventCallback<MouseEventArgs> click = (EventCallback<MouseEventArgs>)cut.FindComponents<Lumeo.Link>()
			.First(component => component.Instance.Href == href && component.Instance.AdditionalAttributes!.ContainsKey("onclick"))
			.Instance.AdditionalAttributes!["onclick"];

		ShowTheChild();
		await cut.InvokeAsync(() => Navigation.NavigateTo(href)).ConfigureAwait(true);
		cut.WaitForAssertion(() => Assert.Equal(["Workflows", "Ship"], Crumbs(cut)));
		await cut.InvokeAsync(() => click.InvokeAsync(new MouseEventArgs())).ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Equal(["Workflows", "Order", "Ship"], Crumbs(cut)));
	}

	[Fact]
	public async Task AStepTargetWithoutAPageOfItsOwn_IsNotRecorded()
	{
		OfferSubWorkflows(RunGraphFixtures.History(
			RunGraphFixtures.Turn(),
			RunGraphFixtures.Started("{}"),
			RunGraphFixtures.SubWorkflowCreated(0, "Ship", "a/../b")));
		Navigation.NavigateTo("?step=2");
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();
		cut.WaitForElement(".wf-step a");

		await cut.Find(".wf-step a").ClickAsync(new MouseEventArgs()).ConfigureAwait(true);
		await cut.InvokeAsync(() => Trail.Arrived("default", "a/../b", executionId: null)).ConfigureAwait(true);

		Assert.Empty(Trail.Ancestors);
	}

	private WorkflowTrail Trail => Services.GetRequiredService<WorkflowTrail>();

	private void OfferSubWorkflows(IReadOnlyList<WorkflowHistoryEventResponse> history)
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("Failed"));
		ApiClient.GetWorkflowHistoryPageResponse = FakeWorkflowApiClient.Ok(RunGraphSummaryRows.Of(history));

		foreach (WorkflowHistoryEventResponse row in history)
		{
			ApiClient.HistoryEvents[row.SequenceNumber] = row;
		}
	}

	private void ShowTheChild()
		=> ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("Completed") with { InstanceId = "order-42:0", Name = "Ship" });

	private static string[] Crumbs(IRenderedComponent<Router> cut)
		=> [.. cut.FindAll(".wf-breadcrumb ol > li:not([aria-hidden=true])").Select(static item => item.TextContent.Trim())];

	private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

	private IRenderedComponent<WorkflowDetailPage> RenderPage()
		=> Render<WorkflowDetailPage>(parameters => parameters.Add(page => page.InstanceId, "i-1"));

	private static WorkflowInstanceResponse Instance(string status) => new()
	{
		InstanceId = "i-1",
		ExecutionId = "e-1",
		Name = "Order",
		Status = status,
		CreatedTime = _created,
		LastUpdatedTime = _created,
	};
}
