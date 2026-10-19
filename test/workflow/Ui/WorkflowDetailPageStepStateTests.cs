// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Live;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers what <see cref="WorkflowDetailPage"/> shows of the step queue: queued and running steps, when the queue is
/// asked and when it is left alone, and the attempts of a retried step. What the live service says to the page, a look on
/// a timer, is driven by hand.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowDetailPageStepStateTests : WorkflowUiTestContext
{
	private const string QUEUE_READ = "pending-steps:default:i-1";

	private static readonly DateTimeOffset _created = new(2026, 1, 2, 3, 0, 0, TimeSpan.Zero);

	[Fact]
	public void QueuedAndRunningSteps_DifferByIconAndLabel()
	{
		Arrange("Running", TwoScheduled());
		Queue(("Reserve", 0, "Queued"), ("Charge", 1, "Running"));

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		string queued = cut.Find("[aria-label='Step Reserve, queued']").InnerHtml;
		string running = cut.Find("[aria-label='Step Charge, running']").InnerHtml;
		Assert.Contains("Queued", queued, StringComparison.Ordinal);
		Assert.Contains("Running", running, StringComparison.Ordinal);
		Assert.NotEqual(
			cut.Find("[aria-label='Step Reserve, queued'] .wf-graph-state-icon").InnerHtml,
			cut.Find("[aria-label='Step Charge, running'] .wf-graph-state-icon").InnerHtml);
		Assert.Contains(QUEUE_READ, ApiClient.Calls);
	}

	[Fact]
	public void TheStepPanel_SaysWhatTheQueueSays()
	{
		Arrange("Running", TwoScheduled());
		Queue(("Charge", 1, "Running"));
		Services.GetRequiredService<NavigationManager>().NavigateTo("?step=3");

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		Assert.Contains("Running", cut.Find(".wf-step-header").TextContent, StringComparison.Ordinal);
	}

	[Fact]
	public void WithoutTheFeature_StepsStayScheduledAndTheQueueIsNotRead()
	{
		Arrange("Running", TwoScheduled(), stepStates: false);
		Queue(("Reserve", 0, "Queued"), ("Charge", 1, "Running"));

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		Assert.Single(cut.FindAll("[aria-label='Step Reserve, scheduled']"));
		Assert.Single(cut.FindAll("[aria-label='Step Charge, scheduled']"));
		Assert.DoesNotContain(QUEUE_READ, ApiClient.Calls);
	}

	[Fact]
	public async Task AHubThatCannotTell_LeavesStepsScheduledAndIsNotAskedAgain()
	{
		Arrange("Running", TwoScheduled());
		ApiClient.GetWorkflowPendingStepsResponse = FakeWorkflowApiClient.Ok(new WorkflowPendingStepsResponse { Steps = null });

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();
		await TickAsync().ConfigureAwait(true);

		Assert.Single(cut.FindAll("[aria-label='Step Reserve, scheduled']"));
		Assert.Single(ApiClient.Calls, call => call == QUEUE_READ);
	}

	[Fact]
	public void AFinishedInstance_ReadsNoStepStates()
	{
		Arrange("Completed", RunGraphFixtures.Sequential);

		RenderPage();

		Assert.DoesNotContain(QUEUE_READ, ApiClient.Calls);
		Assert.Empty(LiveService.Following);
	}

	[Fact]
	public async Task APoll_ShowsWhatTheQueueSaysNowWithoutReadingHistoryAgain()
	{
		Arrange("Running", TwoScheduled());
		Queue(("Charge", 1, "Queued"));
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();
		Assert.Single(cut.FindAll("[aria-label='Step Charge, queued']"));
		Queue(("Charge", 1, "Running"));

		await TickAsync().ConfigureAwait(true);

		Assert.Single(cut.FindAll("[aria-label='Step Charge, running']"));
		Assert.Equal(2, ApiClient.Calls.Count(call => call == QUEUE_READ));
		Assert.Single(ApiClient.Calls, call => call.StartsWith("history-page:", StringComparison.Ordinal));
	}

	[Fact]
	public async Task APollThatFindsTheRunEnded_ReadsItAgainAndStops()
	{
		Arrange("Running", TwoScheduled());
		Queue(("Charge", 1, "Running"));
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();
		Assert.Equal(["default:i-1"], LiveService.Following);
		Arrange("Completed", RunGraphFixtures.Sequential);

		await TickAsync().ConfigureAwait(true);

		Assert.Single(cut.FindAll("[aria-label='Step Charge, completed']"));
		Assert.Equal(2, ApiClient.Calls.Count(call => call.StartsWith("history-page:", StringComparison.Ordinal)));
		Assert.Single(ApiClient.Calls, call => call == QUEUE_READ);
		Assert.Empty(LiveService.Following);
	}

	[Fact]
	public void ARetriedStep_ShowsItsAttemptsAndSelectsAnother()
	{
		Arrange("Completed", RunGraphFixtures.NumberedRetry);
		NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
		navigation.NavigateTo("?step=8");

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		Assert.Contains("Attempt 2", cut.Find("[aria-label='Step Charge, completed, attempt 2, selected']").TextContent, StringComparison.Ordinal);
		Assert.Equal(2, cut.FindAll(".wf-step-attempts li").Count);
		Assert.Contains("Failed", cut.FindAll(".wf-step-attempts li")[0].TextContent, StringComparison.Ordinal);
		Assert.Equal("step", cut.FindAll(".wf-step-attempts li")[1].GetAttribute("aria-current"));

		cut.Find(".wf-step-attempts button").Click();

		cut.WaitForAssertion(() => Assert.EndsWith("step=2", navigation.Uri, StringComparison.Ordinal));
	}

	// A look on a timer, as the live service asks for it.
	private async Task TickAsync() => await LiveService.NotifyAsync(WorkflowLiveRefreshReason.Poll).ConfigureAwait(true);

	private static IReadOnlyList<WorkflowHistoryEventResponse> TwoScheduled() => RunGraphFixtures.History(
		RunGraphFixtures.Turn(),
		RunGraphFixtures.Started("{}"),
		RunGraphFixtures.Step(0, "Reserve"),
		RunGraphFixtures.Step(1, "Charge"));

	private IRenderedComponent<WorkflowDetailPage> RenderPage()
		=> Render<WorkflowDetailPage>(parameters => parameters.Add(page => page.InstanceId, "i-1"));

	private void Queue(params (string Name, int TaskId, string State)[] steps)
		=> ApiClient.GetWorkflowPendingStepsResponse = FakeWorkflowApiClient.Ok(new WorkflowPendingStepsResponse
		{
			Steps = [.. steps.Select(step => new WorkflowPendingStepResponse { Name = step.Name, TaskId = step.TaskId, State = step.State })],
		});

	private void Arrange(string status, IReadOnlyList<WorkflowHistoryEventResponse> history, bool stepStates = true)
	{
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Ok(new EntrypointResponse
		{
			TaskHub = "default",
			Features = new Dictionary<string, bool>(StringComparer.Ordinal) { [WorkflowApiFeatureNames.WORKFLOW_STEP_STATES] = stepStates },
			Authorized = WorkflowApiPolicyNames.All.ToDictionary(policy => policy, static _ => true, StringComparer.Ordinal),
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
