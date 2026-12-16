// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Live;

using Lumeo;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers how <see cref="WorkflowDetailPage"/> follows an instance through the live service: when it is followed, what a
/// resync, a change and a timer make it read, and that it reads only the history it does not hold. What the service says is
/// driven by hand.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class WorkflowDetailPageLiveTests : WorkflowUiTestContext
{
	private static readonly DateTimeOffset _created = new(2026, 1, 2, 3, 0, 0, TimeSpan.Zero);

	private IReadOnlyList<WorkflowHistoryEventResponse> _history = [];

	[Theory]
	[InlineData("Pending")]
	[InlineData("Running")]
	[InlineData("Suspended")]
	public void AnInstanceThatCanStillChange_IsFollowed(string status)
	{
		Arrange(status, Started());

		RenderPage();

		Assert.Equal(["default:i-1"], LiveService.Following);
	}

	[Theory]
	[InlineData("Completed")]
	[InlineData("Failed")]
	[InlineData("Terminated")]
	[InlineData("Canceled")]
	public void AnInstanceThatHasFinished_IsNotFollowed(string status)
	{
		Arrange(status, Started());

		RenderPage();

		Assert.Empty(LiveService.Following);
		Assert.Equal(0, LiveService.Subscriptions);
	}

	[Fact]
	public void TheToolbar_OffersRefreshAndTheChoice_OnAFollowedInstance_AndRefreshAloneOnAFinishedOne()
	{
		Arrange("Running", Started());
		IRenderedComponent<WorkflowDetailPage> running = RenderPage();
		Assert.Single(running.FindComponents<LiveUpdatesToolbar>());
		Assert.True(running.FindComponent<LiveUpdatesToolbar>().Instance.Following);

		Arrange("Completed", Started());
		IRenderedComponent<WorkflowDetailPage> finished = RenderPage();

		Assert.False(finished.FindComponent<LiveUpdatesToolbar>().Instance.Following);
		Assert.Contains("Refresh", finished.FindComponent<LiveUpdatesToolbar>().Markup, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AResync_ReadsTheStateAndOnlyTheHistoryAfterWhatThePageHolds()
	{
		Arrange("Running", Started());
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();
		Assert.Equal([(long?)null], ApiClient.HistoryPageReads.Select(static read => read.AfterSequence));

		// The instance has not moved on by its own record, which a resync does not take for an answer.
		_history = Upto(4);
		await LiveService.NotifyAsync(WorkflowLiveRefreshReason.Resync).ConfigureAwait(true);

		Assert.Equal([(long?)null, 2], ApiClient.HistoryPageReads.Select(static read => read.AfterSequence));
		Assert.Single(cut.FindAll("[aria-label='Step Reserve, scheduled']"));
		Assert.Single(cut.FindAll("[aria-label='Step Charge, scheduled']"));
		Assert.Equal(2, ApiClient.Calls.Count(static call => call == "get:default:i-1"));
	}

	[Fact]
	public async Task AChange_ReadsWithoutWaitingForTheInstanceToMoveOn()
	{
		Arrange("Running", Started());
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();
		_history = Upto(4);

		await LiveService.NotifyAsync(WorkflowLiveRefreshReason.Change).ConfigureAwait(true);

		Assert.Equal(2, ApiClient.HistoryPageReads.Count);
		Assert.Single(cut.FindAll("[aria-label='Step Charge, scheduled']"));
	}

	[Fact]
	public async Task ATimer_ReadsTheInstanceAlone_UntilItHasMovedOn()
	{
		Arrange("Running", Started());
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();
		int historyReads = ApiClient.HistoryPageReads.Count;
		_history = Upto(4);

		await LiveService.NotifyAsync(WorkflowLiveRefreshReason.Poll).ConfigureAwait(true);

		// Nothing moved on by the record of the instance: one cheap read, and the history is left alone.
		Assert.Equal(historyReads, ApiClient.HistoryPageReads.Count);
		Assert.Empty(cut.FindAll("[aria-label='Step Charge, scheduled']"));

		Arrange("Running", _history, updated: _created.AddMinutes(1));
		await LiveService.NotifyAsync(WorkflowLiveRefreshReason.Poll).ConfigureAwait(true);

		Assert.Equal(historyReads + 1, ApiClient.HistoryPageReads.Count);
		Assert.Equal(2, ApiClient.HistoryPageReads[^1].AfterSequence);
		Assert.Single(cut.FindAll("[aria-label='Step Charge, scheduled']"));
	}

	[Fact]
	public async Task WhatIsHeld_IsJoinedToWhatFollows_WithoutAGapOrARepeat()
	{
		Arrange("Running", Started());
		Services.GetRequiredService<NavigationManager>().NavigateTo("?tab=history");
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		_history = Upto(4);
		await LiveService.NotifyAsync(WorkflowLiveRefreshReason.Resync).ConfigureAwait(true);
		_history = Upto(6);
		await LiveService.NotifyAsync(WorkflowLiveRefreshReason.Resync).ConfigureAwait(true);

		// Each read starts after the last event the page held, and the table lists every event once, in order.
		Assert.Equal([(long?)null, 2, 3], ApiClient.HistoryPageReads.Select(static read => read.AfterSequence));
		Assert.Equal(
			Enumerable.Range(0, 6).Select(static number => number.ToString(CultureInfo.InvariantCulture)),
			cut.FindAll("[data-testid=wf-history] tbody td:first-child").Select(static cell => cell.TextContent.Trim()));
	}

	[Fact]
	public async Task AGapInWhatFollows_ReadsTheWholeHistoryAgain()
	{
		Arrange("Running", Started());
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();
		IReadOnlyList<WorkflowHistoryEventResponse> full = Upto(6);
		_history = full;

		// The API answers the read after 2 with what starts at 4: the page cannot tell what lies between.
		ApiClient.HistoryPage = (after, _) => FakeWorkflowApiClient.Ok(RunGraphSummaryRows.Of([.. full.Where(row => after is not { } number ? true : row.SequenceNumber > number + 1)]));
		await LiveService.NotifyAsync(WorkflowLiveRefreshReason.Resync).ConfigureAwait(true);

		Assert.Equal([(long?)null, 2, null], ApiClient.HistoryPageReads.Select(static read => read.AfterSequence));
		Assert.Single(cut.FindAll("[aria-label='Step Charge, scheduled']"));
	}

	[Fact]
	public async Task ARepeatInWhatFollows_ReadsTheWholeHistoryAgain()
	{
		Arrange("Running", Started());
		RenderPage();
		IReadOnlyList<WorkflowHistoryEventResponse> full = Upto(4);
		_history = full;

		// The API answers the read after 2 with what starts at 2 itself.
		ApiClient.HistoryPage = (after, _) => FakeWorkflowApiClient.Ok(RunGraphSummaryRows.Of([.. full.Where(row => after is not { } number ? true : row.SequenceNumber >= number)]));
		await LiveService.NotifyAsync(WorkflowLiveRefreshReason.Resync).ConfigureAwait(true);

		Assert.Equal([(long?)null, 2, null], ApiClient.HistoryPageReads.Select(static read => read.AfterSequence));
	}

	[Fact]
	public async Task NothingNewInTheHistory_LeavesTheDrawnGraphAsItIs()
	{
		Arrange("Running", Started());
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();
		RunGraph drawn = cut.FindComponent<RunGraphCanvas>().Instance.Graph;

		await LiveService.NotifyAsync(WorkflowLiveRefreshReason.Resync).ConfigureAwait(true);

		Assert.Same(drawn, cut.FindComponent<RunGraphCanvas>().Instance.Graph);
		Assert.Equal(2, ApiClient.HistoryPageReads.Count);
	}

	[Fact]
	public async Task WithoutPagedHistory_TheWholeHistoryIsReadAgain()
	{
		Arrange("Running", Started(), paged: false);
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();
		_history = Upto(4);

		await LiveService.NotifyAsync(WorkflowLiveRefreshReason.Resync).ConfigureAwait(true);

		// A server that does not page ignores where a read starts, so it is not asked to.
		Assert.Equal([(long?)null, null], ApiClient.HistoryPageReads.Select(static read => read.AfterSequence));
		Assert.Single(cut.FindAll("[aria-label='Step Charge, scheduled']"));
	}

	[Fact]
	public async Task TheRefreshButton_ReadsAgain_WhetherOrNotTheServiceDoes()
	{
		Arrange("Running", Started());
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();
		_history = Upto(4);

		await cut.InvokeAsync(() => cut.FindComponent<LiveUpdatesToolbar>().Instance.OnRefresh.InvokeAsync()).ConfigureAwait(true);

		Assert.Equal(2, ApiClient.HistoryPageReads.Count);
		Assert.Single(cut.FindAll("[aria-label='Step Charge, scheduled']"));
		Assert.Equal(["default:i-1"], LiveService.Following);
	}

	[Fact]
	public async Task RefreshingAFinishedInstanceThatRunsAgain_FollowsItAgain()
	{
		Arrange("Failed", Started());
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();
		Assert.Empty(LiveService.Following);

		// A rewind, as another tab did it.
		Arrange("Running", Started(), updated: _created.AddMinutes(1));
		await cut.InvokeAsync(() => cut.FindComponent<LiveUpdatesToolbar>().Instance.OnRefresh.InvokeAsync()).ConfigureAwait(true);

		Assert.Equal(["default:i-1"], LiveService.Following);
	}

	[Fact]
	public async Task AFailedRefresh_SaysSo_AndKeepsWhatWasShown()
	{
		Arrange("Running", Upto(4));
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Failed<WorkflowInstanceResponse>(HttpStatusCode.InternalServerError);

		await LiveService.NotifyAsync(WorkflowLiveRefreshReason.Resync).ConfigureAwait(true);

		Assert.Contains("Could not refresh workflow (500).", cut.Markup, StringComparison.Ordinal);
		Assert.Single(cut.FindAll("[aria-label='Step Charge, scheduled']"));
		Assert.Equal(["default:i-1"], LiveService.Following);
	}

	[Fact]
	public void MovingToAnotherInstance_FollowsTheNewOneAndLetsGoOfTheOld()
	{
		Arrange("Running", Started());
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();
		Assert.Equal(["default:i-1"], LiveService.Following);

		cut.Render(parameters => parameters.Add(page => page.InstanceId, "i-2"));

		Assert.Equal(["default:i-2"], LiveService.Following);
		Assert.Equal(2, LiveService.Subscriptions);
	}

	[Fact]
	public async Task LeavingThePage_EndsTheSubscription()
	{
		Arrange("Running", Started());
		RenderPage();
		Assert.Single(LiveService.Following);

		await DisposeComponentsAsync().ConfigureAwait(true);

		Assert.Empty(LiveService.Following);
	}

	private static void Press<T>(IRenderedComponent<T> cut, string text)
		where T : Microsoft.AspNetCore.Components.IComponent
		=> cut.FindAll("button").Last(button => button.TextContent.Trim().EndsWith(text, StringComparison.Ordinal)).Click();

	private static WorkflowInstanceResponse Instance(string executionId, string status) => new()
	{
		InstanceId = "i-1",
		ExecutionId = executionId,
		Name = "Order",
		Status = status,
		CreatedTime = _created,
		LastUpdatedTime = _created,
	};

	private static IReadOnlyList<WorkflowHistoryEventResponse> Started() => Upto(3);

	// The first events of one history: the instance starts, schedules Reserve, then Charge, then goes on turning.
	private static IReadOnlyList<WorkflowHistoryEventResponse> Upto(int count) => [.. RunGraphFixtures.History(
		RunGraphFixtures.Turn(),
		RunGraphFixtures.Started("{}"),
		RunGraphFixtures.Step(0, "Reserve"),
		RunGraphFixtures.Step(1, "Charge"),
		RunGraphFixtures.Turn(),
		RunGraphFixtures.Turn(),
		RunGraphFixtures.Turn()).Take(count)];

	private IRenderedComponent<WorkflowDetailPage> RenderPage()
		=> Render<WorkflowDetailPage>(parameters => parameters.Add(page => page.InstanceId, "i-1"));

	private IRenderedComponent<WorkflowDetailPage> RenderPageAt(string query)
	{
		Services.GetRequiredService<NavigationManager>().NavigateTo(query);
		return RenderPage();
	}

	// The other execution the instance has once a worker has applied the request, with the first one still listed.
	private void NewExecution(string status)
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("e-2", status));
		ApiClient.ListWorkflowExecutionsResponse = FakeWorkflowApiClient.Ok<IReadOnlyList<WorkflowInstanceResponse>>([Instance("e-2", status), Instance("e-1", "Completed")]);
	}

	// An instance whose actions are offered, with a run to draw. The fake keeps answering with the execution it was given
	// after an action is accepted, as the API does until a worker acts.
	private void ArrangeWithActions(string status)
	{
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Ok(new EntrypointResponse
		{
			TaskHub = "default",
			Features = new Dictionary<string, bool>(StringComparer.Ordinal)
			{
				[WorkflowApiFeatureNames.WORKFLOW_RERUN] = true,
				[WorkflowApiFeatureNames.WORKFLOW_SUSPEND_RESUME] = true,
			},
			Authorized = WorkflowApiPolicyNames.All.ToDictionary(policy => policy, static _ => true, StringComparer.Ordinal),
		});
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("e-1", status));
		ApiClient.ListWorkflowExecutionsResponse = FakeWorkflowApiClient.Ok<IReadOnlyList<WorkflowInstanceResponse>>([Instance("e-1", status)]);

		IReadOnlyList<WorkflowHistoryEventResponse> rows = RunGraphFixtures.Sequential;
		ApiClient.GetWorkflowHistoryPageResponse = FakeWorkflowApiClient.Ok(RunGraphSummaryRows.Of(rows));
		foreach (WorkflowHistoryEventResponse row in rows)
		{
			ApiClient.HistoryEvents[row.SequenceNumber] = row;
		}
	}

	private void Arrange(string status, IReadOnlyList<WorkflowHistoryEventResponse> history, bool paged = true, DateTimeOffset? updated = null)
	{
		_history = history;
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Ok(new EntrypointResponse
		{
			TaskHub = "default",
			Features = new Dictionary<string, bool>(StringComparer.Ordinal) { [WorkflowApiFeatureNames.WORKFLOW_HISTORY_SUMMARY] = paged },
			Authorized = WorkflowApiPolicyNames.All.ToDictionary(policy => policy, static _ => true, StringComparer.Ordinal),
		});
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(new WorkflowInstanceResponse
		{
			InstanceId = "i-1",
			ExecutionId = "e-1",
			Name = "Order",
			Status = status,
			CreatedTime = _created,
			LastUpdatedTime = updated ?? _created,
		});

		// What the API answers is what the test holds now, from where the read asks.
		ApiClient.HistoryPage = (after, _) => FakeWorkflowApiClient.Ok(RunGraphSummaryRows.Of([.. _history.Where(row => after is not { } number || row.SequenceNumber > number)]));
		ApiClient.GetWorkflowHistoryPageResponse = FakeWorkflowApiClient.Ok(RunGraphSummaryRows.Of(history));

		foreach (WorkflowHistoryEventResponse row in Upto(7))
		{
			ApiClient.HistoryEvents[row.SequenceNumber] = row;
		}
	}
}
