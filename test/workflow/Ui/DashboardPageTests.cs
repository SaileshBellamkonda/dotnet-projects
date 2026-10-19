// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using Microsoft.AspNetCore.Components.Routing;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers the dashboard: its tiles and recent failures.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DashboardPageTests : WorkflowUiTestContext
{
	[Fact]
	public void TheTiles_ShowTheCountsOfTheApi()
	{
		ApiClient.CountWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowCountsResponse
		{
			CountsByStatus = new Dictionary<string, long>(StringComparer.Ordinal) { ["Running"] = 3, ["Failed"] = 2 },
			Total = 5,
		});

		IRenderedComponent<WorkflowDashboardPage> cut = Render<WorkflowDashboardPage>();

		Assert.Equal("5", Tile(cut, "All"));
		Assert.Equal("3", Tile(cut, "Running"));
		Assert.Equal("2", Tile(cut, "Failed"));
		Assert.Equal("0", Tile(cut, "Completed"));
		Assert.Contains(cut.FindAll(".ui-stat-tile a"), static link => link.GetAttribute("href") == "workflow/hubs/default/instances?status=Failed");
		Assert.Contains("counts:default", ApiClient.Calls);
	}

	[Fact]
	public void TheRecentFailures_AreThoseOfTheLastDayNewestFirst()
	{
		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse
		{
			Instances =
			[
				new WorkflowInstanceResponse
				{
					InstanceId = "broken",
					Name = "Order",
					Status = "Failed",
					CreatedTime = DateTimeOffset.UtcNow,
					LastUpdatedTime = DateTimeOffset.UtcNow,
					CompletedTime = DateTimeOffset.UtcNow,
				},
			],
		});
		DateTimeOffset before = DateTimeOffset.UtcNow.AddDays(-1);

		IRenderedComponent<WorkflowDashboardPage> cut = Render<WorkflowDashboardPage>();

		Assert.Equal("workflow/hubs/default/instances/broken", cut.Find(".wf-failures tbody a").GetAttribute("href"));
		Assert.Equal(["Failed"], ApiClient.LastListWorkflowsCall!.Value.RuntimeStatus!);
		Assert.InRange(ApiClient.LastListWorkflowsFilter!.Value.CompletedTimeFrom!.Value, before, DateTimeOffset.UtcNow.AddDays(-1));
		Assert.Equal("createdDesc", ApiClient.LastListWorkflowsFilter.Value.Sort);
		Assert.Equal(10, ApiClient.LastListWorkflowsFilter.Value.PageSize);
	}

	[Fact]
	public void TheDashboard_NeverAsksForHiddenInstances_AndShowsWhatTheApiReturns()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_QUERY, WorkflowApiFeatureNames.WORKFLOW_TREND, WorkflowApiFeatureNames.WORKFLOW_HIDDEN]);
		ApiClient.ListWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowPageResponse
		{
			Instances =
			[
				new WorkflowInstanceResponse { InstanceId = "kept-out", Name = "Ship", Status = "Failed", IsHidden = true, CreatedTime = DateTimeOffset.UtcNow, LastUpdatedTime = DateTimeOffset.UtcNow },
			],
		});

		IRenderedComponent<WorkflowDashboardPage> cut = Render<WorkflowDashboardPage>();

		Assert.Contains("counts:default", ApiClient.Calls);
		Assert.Contains("trend:default", ApiClient.Calls);
		Assert.Contains("list:default", ApiClient.Calls);
		Assert.Null(ApiClient.LastCountWorkflowsIncludeHidden);
		Assert.Null(ApiClient.LastTrendIncludeHidden);
		Assert.Null(ApiClient.LastListWorkflowsIncludeHidden);
		// The screen does not filter again what the API chose to return.
		Assert.Equal("workflow/hubs/default/instances/kept-out", cut.Find(".wf-failures tbody a").GetAttribute("href"));
		Assert.Empty(cut.FindAll("[data-testid=wf-show-hidden]"));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void NoRecentFailure_SaysThatHiddenInstancesAreNotListed_WhereTheApiKnowsThem(bool offered)
	{
		OfferFeatures(offered ? [WorkflowApiFeatureNames.WORKFLOW_HIDDEN] : []);

		IRenderedComponent<WorkflowDashboardPage> cut = Render<WorkflowDashboardPage>();

		Assert.Contains("No instance failed in the last 24 hours.", cut.Markup, StringComparison.Ordinal);
		Assert.Equal(offered, cut.Markup.Contains("Hidden instances, including most sub-workflows, are not listed.", StringComparison.Ordinal));
	}

	[Fact]
	public void CountsThatCannotBeRead_AreReportedWithATryAgain()
	{
		ApiClient.CountWorkflowsResponse = FakeWorkflowApiClient.NotFound<WorkflowCountsResponse>();
		IRenderedComponent<WorkflowDashboardPage> cut = Render<WorkflowDashboardPage>();
		Assert.Contains("Could not count workflows (404).", cut.Markup, StringComparison.Ordinal);

		ApiClient.CountWorkflowsResponse = FakeWorkflowApiClient.Ok(new WorkflowCountsResponse
		{
			CountsByStatus = new Dictionary<string, long>(StringComparer.Ordinal),
			Total = 7,
		});
		cut.FindAll("button").Single(static button => button.TextContent.Contains("Try again", StringComparison.Ordinal)).Click();

		cut.WaitForAssertion(() => Assert.Equal("7", Tile(cut, "All")));
	}

	[Fact]
	public void TheDashboard_IsAtTheRootOfTheScreens()
	{
		IRenderedComponent<Router> cut = this.RenderRoute("workflow/hubs/default");

		cut.WaitForAssertion(() => Assert.Equal("Dashboard", cut.Find("h1").TextContent.Trim()));
	}

	private static string Tile(IRenderedComponent<WorkflowDashboardPage> cut, string label)
	{
		// The card of a tile holds the name first and the number second.
		IElement card = cut.FindAll("[data-testid=stat-tile] [data-slot=kpi-card]").Single(candidate => candidate.Children[0].TextContent.Trim() == label);

		return card.Children[1].TextContent.Trim();
	}
}
