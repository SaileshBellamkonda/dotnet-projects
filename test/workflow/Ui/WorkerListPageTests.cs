// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers the workers of a task hub: the page and the dashboard tiles, each only with the registry and the permission.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkerListPageTests : WorkflowUiTestContext
{
	[Theory]
	[InlineData(false, true, "Feature not available")]
	[InlineData(true, false, "Access denied")]
	public void WithoutTheRegistryOrThePermission_TheWorkersAreNotRead(bool offered, bool authorized, string state)
	{
		OfferFeatures(offered ? [WorkflowApiFeatureNames.WORKER_LIST] : [], authorized ? [] : [WorkflowApiPolicyNames.WORKERS_READ]);

		IRenderedComponent<WorkerListPage> cut = Render<WorkerListPage>();

		cut.WaitForAssertion(() => Assert.Contains(state, cut.Markup, StringComparison.Ordinal));
		Assert.DoesNotContain("workers:default", ApiClient.Calls);
	}

	[Theory]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task TheNavigationEntry_NeedsTheRegistryAndThePermission(bool offered, bool authorized)
	{
		OfferFeatures(offered ? [WorkflowApiFeatureNames.WORKER_LIST] : [], authorized ? [] : [WorkflowApiPolicyNames.WORKERS_READ]);
		IUiPermissionProvider permissions = Services.GetServices<IUiPermissionProvider>().Single(static provider => provider.ModuleId == WorkflowUiModule.ID);

		bool granted = await permissions.IsGrantedAsync(WorkflowUiPermissions.WORKERS, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(offered && authorized, granted);
	}

	[Fact]
	public void AStaleWorker_IsMarked()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKER_LIST]);
		Workers(("worker-a", false), ("worker-b", true));

		IRenderedComponent<WorkerListPage> cut = Render<WorkerListPage>();

		Assert.Equal("2 workers, 1 stale", cut.Find(".wf-total").TextContent.Trim());
		string[] rows = [.. cut.FindAll("tbody tr").Select(static row => row.TextContent)];
		Assert.Contains("Healthy", rows[0], StringComparison.Ordinal);
		Assert.Contains("Stale", rows[1], StringComparison.Ordinal);
		Assert.Contains("1 definition", rows[0], StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void TheDashboard_CountsWorkersOnlyWithTheRegistry(bool offered)
	{
		OfferFeatures(offered ? [WorkflowApiFeatureNames.WORKER_LIST] : []);
		Workers(("worker-a", false), ("worker-b", true), ("worker-c", false));

		IRenderedComponent<WorkflowDashboardPage> cut = Render<WorkflowDashboardPage>();

		string[] tiles =
		[
			.. cut.FindAll(".wf-worker-tiles [data-testid=stat-tile] [data-slot=kpi-card]")
				.Select(static card => $"{card.Children[0].TextContent.Trim()}={card.Children[1].TextContent.Trim()}"),
		];
		string[] expected = offered ? ["Healthy workers=2", "Stale workers=1"] : [];
		Assert.Equal(expected, tiles);
		Assert.Equal(offered, ApiClient.Calls.Contains("workers:default"));
	}

	private void Workers(params (string Id, bool Stale)[] workers)
		=> ApiClient.ListWorkersResponse = FakeWorkflowApiClient.Ok<IReadOnlyList<WorkerResponse>>(
		[
			.. workers.Select(static worker => new WorkerResponse
			{
				WorkerId = worker.Id,
				HeartbeatInterval = TimeSpan.FromSeconds(30),
				RegisteredAt = DateTimeOffset.UtcNow,
				LastHeartbeatAt = DateTimeOffset.UtcNow,
				IsStale = worker.Stale,
				Definitions = [new WorkerDefinitionResponse { Kind = "Workflow", Name = "Order" }],
			}),
		]);
}
