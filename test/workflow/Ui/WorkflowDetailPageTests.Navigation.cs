// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using GoldBull.Workflow.Ui.Services;

using Lumeo;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

public sealed partial class WorkflowDetailPageTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheBackLink_KeepsTheFiltersOfTheListThatWasShownLast()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1"));
		Services.GetRequiredService<NavigationManager>().NavigateTo("workflow/hubs/default/instances?status=Failed&name=Order");
		Render<WorkflowListPage>();

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.Equal("workflow/hubs/default/instances?name=Order&status=Failed", cut.Find("[data-testid=wf-detail-back]").GetAttribute("href"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheBackLink_OfAPageThatSawNoList_IsTheWholeList()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1"));

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.Equal("workflow/hubs/default/instances", cut.Find("[data-testid=wf-detail-back]").GetAttribute("href"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheBackLink_DropsTheFiltersOfAnotherHub()
	{
		ApiClient.ListHubsResponse = FakeWorkflowApiClient.Ok(new HubListResponse { Hubs = [new HubResponse { Name = "default" }, new HubResponse { Name = "other" }] });
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1"));
		Services.GetRequiredService<NavigationManager>().NavigateTo("workflow/hubs/default/instances?status=Failed");
		Render<WorkflowListPage>();

		// The list is left before the hub changes; one still shown would be rebuilt for the new hub and remembered for it.
		await DisposeComponentsAsync();
		Services.GetRequiredService<WorkflowHubSelection>().Select("other");

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.Equal("workflow/hubs/other/instances", cut.Find("[data-testid=wf-detail-back]").GetAttribute("href"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheHeader_ShowsStatusACopyableIdVersionDurationAndTheParent()
	{
		DateTimeOffset created = new(2026, 3, 1, 10, 0, 0, TimeSpan.Zero);
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1", status: "Completed") with
		{
			Version = "2.1",
			CreatedTime = created,
			CompletedTime = created.AddSeconds(125),
			ParentInstanceId = "parent-1",
			ParentExecutionId = "p-e1",
		});

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		IElement header = cut.Find("[data-testid=wf-detail-header]");
		Assert.Contains("Completed", header.TextContent, StringComparison.Ordinal);
		Assert.Contains("i-1", header.TextContent, StringComparison.Ordinal);
		Assert.Equal("Copy instance id", header.QuerySelector("[data-testid=copy-button]")!.GetAttribute("aria-label"));
		Assert.Equal("Version 2.1", cut.Find("[data-testid=wf-detail-version]").TextContent);
		Assert.Equal("Duration 2 min 5 s", cut.Find("[data-testid=wf-detail-duration]").TextContent);
		Assert.Equal("workflow/hubs/default/instances/parent-1?execution=p-e1", cut.Find("[data-testid=wf-detail-parent] a").GetAttribute("href"));
		Assert.Single(cut.FindAll("h1"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AParentWithoutAPageOfItsOwn_IsLinkedToTheListFilteredByItsId()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1") with { ParentInstanceId = "a/../b", ParentExecutionId = "p-e1" });

		IRenderedComponent<WorkflowDetailPage> cut = RenderPageOf("i-1");

		Assert.Equal("workflow/hubs/default/instances?id=a%2F..%2Fb", cut.Find("[data-testid=wf-detail-parent] a").GetAttribute("href"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheHeader_OfARunningInstanceWithoutVersionOrParent_ShowsWhenItWasCreatedAndNoDuration()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1"));

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(p => p.InstanceId, "i-1"));

		Assert.StartsWith("Created", cut.Find("[data-testid=wf-detail-started]").TextContent, StringComparison.Ordinal);
		Assert.Empty(cut.FindAll("[data-testid=wf-detail-duration]"));
		Assert.Empty(cut.FindAll("[data-testid=wf-detail-version]"));
		Assert.Empty(cut.FindAll("[data-testid=wf-detail-parent]"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The response a held call completes with is handed to the page, as the fake hands out its own.")]
	public void ADirectVisit_ShowsTheListAndThePage_NamedByItsIdUntilItIsRead()
	{
		TaskCompletionSource<ApiResponse<WorkflowInstanceResponse>> held = new();
		ApiClient.GetWorkflowPending = held.Task;

		IRenderedComponent<WorkflowDetailPage> cut = RenderPageOf("i-1");

		Assert.Equal(["Workflows", "i-1"], Crumbs(cut));

		held.SetResult(FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1") with { ParentInstanceId = "parent-1" }));

		cut.WaitForAssertion(() => Assert.Equal(["Workflows", "Sample"], Crumbs(cut)));
		// The way up of a page that was not walked to stays in the header.
		Assert.Equal("workflow/hubs/default/instances/parent-1", cut.Find("[data-testid=wf-detail-parent] a").GetAttribute("href"));
		Assert.Single(cut.FindAll("h1"));
		Assert.Single(cut.FindAll("[data-testid=wf-detail-back]"));
	}

	[Theory]
	[InlineData("default")]
	[InlineData("other")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The response a held call completes with is handed to the page, as the fake hands out its own.")]
	public void APageThatWasWalkedTo_ShowsWhatLedToIt_AlsoBeforeItIsReadAndWhenItCannotBe(string hub)
	{
		ArgumentNullException.ThrowIfNull(hub);
		ApiClient.ListHubsResponse = FakeWorkflowApiClient.Ok(new HubListResponse { Hubs = [new HubResponse { Name = "default" }, new HubResponse { Name = "other" }] });
		Services.GetRequiredService<WorkflowHubSelection>().Select(hub);
		Walk(hub, "root", "i-1");
		TaskCompletionSource<ApiResponse<WorkflowInstanceResponse>> held = new();
		ApiClient.GetWorkflowPending = held.Task;

		IRenderedComponent<WorkflowDetailPage> cut = RenderPageOf("i-1");

		Assert.Equal(["Workflows", "root", "i-1"], Crumbs(cut));
		Assert.Equal($"workflow/hubs/{hub}/instances/root", cut.FindAll(".wf-breadcrumb a")[1].GetAttribute("href"));

		held.SetResult(FakeWorkflowApiClient.NotFound<WorkflowInstanceResponse>());

		cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=wf-alert]")));
		Assert.Equal(["Workflows", "root", "i-1"], Crumbs(cut));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ThePage_TellsTheTrailTheNameItRead()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1") with { Name = "Order" });
		RenderPageOf("i-1");

		Follow("i-1", "child");

		Assert.Equal("Order", Assert.Single(Trail.Ancestors).Name);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ACrumb_LeadsToTheExecutionTheAddressNamedLast()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1"));
		ApiClient.ListWorkflowExecutionsResponse = FakeWorkflowApiClient.Ok<IReadOnlyList<WorkflowInstanceResponse>>(
		[
			SampleInstance("i-1", "e-1"),
			SampleInstance("i-1", "e-0"),
		]);
		NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
		navigation.NavigateTo("?execution=e-0");
		IRenderedComponent<WorkflowDetailPage> cut = RenderPageOf("i-1");
		int changes = 0;
		Trail.Changed += (_, _) => changes++;

		Assert.Equal("e-0", ExecutionAfterFollowing(cut, "i-1"));

		// Back on the page, the user picks the current execution again, then the earlier one: Back of the browser would lead
		// to what the address says now, and so does the crumb.
		navigation.NavigateTo("./");
		Assert.Null(ExecutionAfterFollowing(cut, "i-1"));
		navigation.NavigateTo("?execution=e-0");
		Assert.Equal("e-0", ExecutionAfterFollowing(cut, "i-1"));

		// The tab and the step are not part of a crumb: the trail hears nothing of them.
		changes = 0;
		navigation.NavigateTo("?execution=e-0&tab=history&step=0");
		Assert.Equal(0, changes);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnExecutionPickedBeforeTheInstanceIsRead_IsKeptToo()
	{
		ApiClient.GetWorkflowPending = new TaskCompletionSource<ApiResponse<WorkflowInstanceResponse>>().Task;
		RenderPageOf("i-1");

		Services.GetRequiredService<NavigationManager>().NavigateTo("?execution=e-0");
		Follow("i-1", "child");

		Assert.Equal("e-0", Assert.Single(Trail.Ancestors).ExecutionId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void GoingToAWorkflowOnTheTrail_EndsTheBreadcrumbAtIt()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-2", "e-2"));
		Walk("default", "root", "i-1", "i-2");
		IRenderedComponent<WorkflowDetailPage> cut = RenderPageOf("i-2");

		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1") with { Name = "Parent" });
		cut.Render(parameters => parameters.Add(page => page.InstanceId, "i-1"));

		Assert.Equal(["Workflows", "root", "Parent"], Crumbs(cut));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ThroughTheRouter_AChildShowsTheWayBack_AndTheCrumbEndsTheTrailThere()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1") with { Name = "Order" });
		NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
		IRenderedComponent<Router> cut = this.RenderRoute("workflow/hubs/default/instances/i-1");
		cut.WaitForAssertion(() => Assert.Equal(["Workflows", "Order"], Crumbs(cut)));

		await cut.InvokeAsync(() => Trail.Opened("default", "i-1", [], new TrailEntry("i-2", Name: null, ExecutionId: null))).ConfigureAwait(true);
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-2", "e-2") with { Name = "Shipment" });
		await cut.InvokeAsync(() => navigation.NavigateTo("workflow/hubs/default/instances/i-2")).ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Equal(["Workflows", "Order", "Shipment"], Crumbs(cut)));

		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1") with { Name = "Order" });
		string crumb = cut.FindAll(".wf-breadcrumb a")[1].GetAttribute("href")!;
		await cut.InvokeAsync(() => navigation.NavigateTo(crumb)).ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Equal(["Workflows", "Order"], Crumbs(cut)));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AClickSeenAfterThePageWasShown_ShowsOnIt()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1"));
		Walk("default", "root");
		IRenderedComponent<WorkflowDetailPage> cut = RenderPageOf("i-1");
		Assert.Equal(["Workflows", "Sample"], Crumbs(cut));

		await cut.InvokeAsync(() => Trail.Opened("default", "root", [], new TrailEntry("i-1", Name: null, ExecutionId: null))).ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Equal(["Workflows", "root", "Sample"], Crumbs(cut)));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task LeavingTheInstancePage_ForgetsTheTrail()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(SampleInstance("i-1", "e-1"));
		Walk("default", "root", "i-1");
		RenderPageOf("i-1");
		Assert.Single(Trail.Ancestors);

		await DisposeComponentsAsync().ConfigureAwait(true);

		Assert.Empty(Trail.Ancestors);
		Assert.Equal(["Workflows", "Sample"], Crumbs(RenderPageOf("i-1")));
	}
}
