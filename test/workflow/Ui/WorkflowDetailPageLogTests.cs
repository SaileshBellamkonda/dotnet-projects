// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers the logs on <see cref="WorkflowDetailPage"/>: when the tab and a step's lines are offered, what they are read
/// for, and the executions a rewound one carries history over from. The poll is driven by hand.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowDetailPageLogTests : WorkflowUiTestContext
{
	private static readonly DateTimeOffset _created = new(2026, 1, 2, 3, 0, 0, TimeSpan.Zero);

	[Fact]
	public void TheLogTab_ReadsTheExecutionsLog()
	{
		Arrange("Completed", RunGraphFixtures.Sequential);
		Navigation.NavigateTo("?tab=logs");

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		IRenderedComponent<ExecutionLogView> log = cut.FindComponent<ExecutionLogView>();
		Assert.False(log.Instance.Live);
		Assert.Null(log.Instance.TaskId);
		Assert.Contains("logs:default:i-1:e-1", ApiClient.Calls);
	}

	[Fact]
	public void WithoutTheFeature_NoLogIsOfferedOrRead()
	{
		Arrange("Completed", RunGraphFixtures.Sequential, logs: false);
		Navigation.NavigateTo("?step=5&tab=logs");

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		AssertNoLogs(cut);
	}

	// The user may still read the instance and its history: logs have a permission of their own.
	[Fact]
	public void WithoutThePermissionToReadLogs_NoLogIsOfferedOrRead()
	{
		Arrange("Completed", RunGraphFixtures.Sequential, canReadLogs: false);
		Navigation.NavigateTo("?step=5&tab=logs");

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		AssertNoLogs(cut);
	}

	[Fact]
	public void ASelectedStep_ShowsTheLinesOfItsTask()
	{
		Arrange("Completed", RunGraphFixtures.Sequential);
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();
		Assert.Empty(ApiClient.LogReads);

		// The node of the second step, scheduled under task 1.
		Navigation.NavigateTo("?step=5");

		cut.WaitForAssertion(() =>
		{
			Assert.Single(cut.FindAll(".wf-step-logs"));
			Assert.Equal(1, cut.FindComponent<ExecutionLogView>().Instance.TaskId);
		});
		Assert.Equal(1, Assert.Single(ApiClient.LogReads).TaskId);
	}

	[Fact]
	public async Task ARunningInstance_IsFollowedUntilItEnds()
	{
		Arrange("Running", RunGraphFixtures.History(RunGraphFixtures.Turn(), RunGraphFixtures.Started("{}"), RunGraphFixtures.Step(0, "Reserve")));
		Navigation.NavigateTo("?tab=logs");
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();
		Assert.True(cut.FindComponent<ExecutionLogView>().Instance.Live);

		// The page and the log both follow the instance, through the one service.
		Assert.Equal(["default:i-1", "default:i-1"], LiveService.Following);
		Arrange("Completed", RunGraphFixtures.Sequential);

		await LiveService.NotifyAsync(WorkflowLiveRefreshReason.Poll).ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.False(cut.FindComponent<ExecutionLogView>().Instance.Live));

		// The page has finished with the instance; the log reads once more, since a worker stores lines after the fact.
		Assert.Equal(["default:i-1"], LiveService.Following);
		await LiveService.NotifyAsync(WorkflowLiveRefreshReason.Poll).ConfigureAwait(true);
		Assert.Empty(LiveService.Following);
	}

	[Fact]
	public void ARewoundExecution_OffersTheLogOfTheOneBefore()
	{
		JsonObject started = RunGraphFixtures.Started("{}");
		started["rewoundFromExecutionIds"] = new JsonArray("e-0");
		Arrange("Completed", RunGraphFixtures.History(RunGraphFixtures.Turn(), started));
		Navigation.NavigateTo("?tab=logs");

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		Assert.Equal(["e-0"], cut.FindComponent<ExecutionLogView>().Instance.EarlierExecutionIds);
	}

	private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

	private void AssertNoLogs(IRenderedComponent<WorkflowDetailPage> cut)
	{
		Assert.Empty(cut.FindComponents<ExecutionLogView>());
		Assert.Empty(cut.FindAll(".wf-step-logs"));
		Assert.Empty(cut.FindAll("[data-testid=url-tab-logs]"));
		Assert.Empty(ApiClient.LogReads);
	}

	private IRenderedComponent<WorkflowDetailPage> RenderPage()
		=> Render<WorkflowDetailPage>(parameters => parameters.Add(page => page.InstanceId, "i-1"));

	private void Arrange(string status, IReadOnlyList<WorkflowHistoryEventResponse> history, bool logs = true, bool canReadLogs = true)
	{
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Ok(new EntrypointResponse
		{
			TaskHub = "default",
			Features = new Dictionary<string, bool>(StringComparer.Ordinal) { [WorkflowApiFeatureNames.WORKFLOW_LOGS] = logs },
			Authorized = WorkflowApiPolicyNames.All.ToDictionary(policy => policy, policy => canReadLogs || policy != WorkflowApiPolicyNames.LOGS_READ, StringComparer.Ordinal),
		});
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(new WorkflowInstanceResponse
		{
			InstanceId = "i-1",
			ExecutionId = "e-1",
			Name = "Order",
			Status = status,
			CreatedTime = _created,
			LastUpdatedTime = _created,
		});
		ApiClient.GetWorkflowHistoryPageResponse = FakeWorkflowApiClient.Ok(RunGraphSummaryRows.Of(history));
		foreach (WorkflowHistoryEventResponse row in history)
		{
			ApiClient.HistoryEvents[row.SequenceNumber] = row;
		}
	}
}
