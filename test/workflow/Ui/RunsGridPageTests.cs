// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Renders the grid of recent runs against a <see cref="FakeWorkflowApiClient"/>: the rows and cells, the links to the
/// runs, and the loading, empty, error, unauthorized and feature-off states.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RunsGridPageTests : WorkflowUiTestContext
{
	[Fact]
	public void RowsAreTheStepsInTheOrderTheColumnsFirstShowThem_AndCellsHowEachStands()
	{
		Offer();
		ApiClient.ListWorkflowRunsResponse = FakeWorkflowApiClient.Ok(new WorkflowRunsResponse
		{
			Name = "Order",
			Runs =
			[
				Run("newer", "Running", ("Reserve", "Completed"), ("Charge", "Scheduled")),
				Run("older", "Terminated", ("Charge", "Failed"), ("Refund", "Scheduled")),
			],
		});

		IRenderedComponent<RunsGridPage> cut = RenderAt("workflow/hubs/default/runs?name=Order");

		string[][] expected =
		[
			["Completed", "Not run"],
			["Scheduled", "Failed"],
			["Not run", "No result"],
		];
		Assert.Equal(["Reserve", "Charge", "Refund"], cut.FindAll("tbody th").Select(static header => header.TextContent.Trim()));
		Assert.Equal(expected, cut.FindAll("tbody tr").Select(static row => row.QuerySelectorAll("td").Select(static cell => cell.TextContent.Trim()).ToArray()));
		Assert.Contains("runs:default:Order:25", ApiClient.Calls);
	}

	[Fact]
	public void EachColumnOpensItsRun()
	{
		Offer();
		ApiClient.ListWorkflowRunsResponse = FakeWorkflowApiClient.Ok(new WorkflowRunsResponse
		{
			Name = "Order",
			Runs = [Run("a b", "Completed", ("Reserve", "Completed"))],
		});

		IRenderedComponent<RunsGridPage> cut = RenderAt("workflow/hubs/default/runs?name=Order");

		Assert.Equal("workflow/hubs/default/instances/a%20b?execution=e-a%20b", cut.Find("thead a").GetAttribute("href"));
	}

	[Fact]
	public void AskingForAnotherNumberOfRuns_ReadsThatMany()
	{
		Offer();

		RenderAt("workflow/hubs/default/runs?name=Order&limit=100");

		Assert.Contains("runs:default:Order:100", ApiClient.Calls);
	}

	[Fact]
	public void EnteringANameAndANumber_PutsBothIntoTheAddress()
	{
		Offer();
		IRenderedComponent<RunsGridPage> cut = RenderAt("workflow/hubs/default/runs");

		cut.Find("[data-testid=wf-runs-name]").Input("Order");
		cut.Find("[data-testid=wf-runs-limit]").Click();
		cut.Find("[data-testid=wf-runs-limit-option-50]").Click();
		cut.Find("form").Submit();

		cut.WaitForAssertion(() => Assert.Contains("runs:default:Order:50", ApiClient.Calls));
		Assert.EndsWith("workflow/hubs/default/runs?name=Order&limit=50", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
	}

	[Fact]
	public void WithoutAName_AsksForOne_AndReadsNothing()
	{
		Offer();

		IRenderedComponent<RunsGridPage> cut = RenderAt("workflow/hubs/default/runs");

		Assert.Contains("Choose a workflow", cut.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain(ApiClient.Calls, static call => call.StartsWith("runs:", StringComparison.Ordinal));
	}

	[Fact]
	public void WithNoRuns_SaysSo()
	{
		Offer();

		IRenderedComponent<RunsGridPage> cut = RenderAt("workflow/hubs/default/runs?name=Order");

		Assert.Contains("No instance of Order was found.", cut.Markup, StringComparison.Ordinal);
		Assert.Empty(cut.FindAll("table"));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheRuns_NeverIncludeHiddenInstancesOnRequest_AndNoRunsSaysSo_WhereTheApiKnowsThem(bool offered)
	{
		OfferFeatures(offered ? [WorkflowApiFeatureNames.WORKFLOW_RUNS, WorkflowApiFeatureNames.WORKFLOW_HIDDEN] : [WorkflowApiFeatureNames.WORKFLOW_RUNS]);

		IRenderedComponent<RunsGridPage> cut = RenderAt("workflow/hubs/default/runs?name=Order");

		Assert.Contains("runs:default:Order:25", ApiClient.Calls);
		Assert.Null(ApiClient.LastRunsIncludeHidden);
		Assert.Contains("No instance of Order was found.", cut.Markup, StringComparison.Ordinal);
		Assert.Equal(offered, cut.Markup.Contains("Hidden instances, including most sub-workflows, are not listed here.", StringComparison.Ordinal));
		Assert.Empty(cut.FindAll("[data-testid=wf-show-hidden]"));
	}

	[Fact]
	public void WhileTheRunsAreRead_ShowsLoading()
	{
		Offer();
		TaskCompletionSource<ApiResponse<WorkflowRunsResponse>> pending = new();
		ApiClient.ListWorkflowRunsPending = pending.Task;

		IRenderedComponent<RunsGridPage> cut = RenderAt("workflow/hubs/default/runs?name=Order");

		Assert.NotEmpty(cut.FindAll("[data-testid=ui-state-spinner]"));
		pending.SetResult(ApiClient.ListWorkflowRunsResponse);
		cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid=ui-state-spinner]")));
	}

	[Fact]
	public void AFailedRead_OffersToTryAgain()
	{
		Offer();
		ApiClient.ListWorkflowRunsResponse = FakeWorkflowApiClient.Failed<WorkflowRunsResponse>(HttpStatusCode.InternalServerError);

		IRenderedComponent<RunsGridPage> cut = RenderAt("workflow/hubs/default/runs?name=Order");
		Assert.Contains("Could not load the runs (500).", cut.Markup, StringComparison.Ordinal);

		ApiClient.ListWorkflowRunsResponse = FakeWorkflowApiClient.Ok(new WorkflowRunsResponse { Name = "Order", Runs = [Run("a", "Completed")] });
		cut.FindAll("button").Single(static button => button.TextContent.Contains("Try again", StringComparison.Ordinal)).Click();

		cut.WaitForAssertion(() => Assert.Single(cut.FindAll("thead a")));
	}

	[Theory]
	[InlineData(false, true, "Access denied")]
	[InlineData(true, false, "Feature not available")]
	public void WithoutThePermissionOrTheFeature_ReadsNothing(bool authorized, bool offered, string shown)
	{
		Offer(authorized, offered);

		IRenderedComponent<RunsGridPage> cut = RenderAt("workflow/hubs/default/runs?name=Order");

		Assert.Contains(shown, cut.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain(ApiClient.Calls, static call => call.StartsWith("runs:", StringComparison.Ordinal));
	}

	[Fact]
	public void ARunOfAnInstanceWithoutAPageOfItsOwn_IsLinkedToTheListFilteredByItsId()
	{
		Offer();
		ApiClient.ListWorkflowRunsResponse = FakeWorkflowApiClient.Ok(new WorkflowRunsResponse
		{
			Name = "Order",
			Runs = [Run("a/../b", "Running", ("Reserve", "Completed"))],
		});

		IRenderedComponent<RunsGridPage> cut = RenderAt("workflow/hubs/default/runs?name=Order");

		Assert.Equal("workflow/hubs/default/instances?id=a%2F..%2Fb", cut.Find("thead a").GetAttribute("href"));
	}

	private void Offer(bool authorized = true, bool offered = true)
		=> ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Ok(new EntrypointResponse
		{
			TaskHub = "default",
			Features = new Dictionary<string, bool>(StringComparer.Ordinal) { [WorkflowApiFeatureNames.WORKFLOW_RUNS] = offered },
			Authorized = WorkflowApiPolicyNames.All.ToDictionary(
				static policy => policy,
				policy => authorized || !string.Equals(policy, WorkflowApiPolicyNames.WORKFLOWS_READ, StringComparison.Ordinal),
				StringComparer.Ordinal),
		});

	private IRenderedComponent<RunsGridPage> RenderAt(string address)
	{
		Services.GetRequiredService<NavigationManager>().NavigateTo(address);

		return Render<RunsGridPage>();
	}

	private static WorkflowRunResponse Run(string instanceId, string status, params (string Name, string State)[] steps) => new()
	{
		InstanceId = instanceId,
		ExecutionId = "e-" + instanceId,
		Status = status,
		CreatedTime = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
		Steps = [.. steps.Select(static step => new WorkflowRunStepResponse { Name = step.Name, State = step.State })],
	};
}
