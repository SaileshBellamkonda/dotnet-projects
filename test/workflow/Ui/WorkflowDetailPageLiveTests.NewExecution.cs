// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Live;

using Lumeo;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

public sealed partial class WorkflowDetailPageLiveTests
{
	// The API accepts a rewind and only queues it, so the reload after it still reads the failed execution; a worker creates
	// the new one later.
	[Fact]
	public async Task Rewind_Accepted_IsFollowedUntilTheNewExecutionShows()
	{
		ArrangeWithActions("Failed");
		IRenderedComponent<OverlayProvider> dialogs = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();
		Assert.Empty(LiveService.Following);

		Press(cut, "Rewind");
		Press(dialogs, "Rewind");
		cut.WaitForAssertion(() => Assert.Contains("Rewind requested.", cut.Markup, StringComparison.Ordinal));

		Assert.Equal(["default:i-1"], LiveService.Following);
		NewExecution("Running");
		await LiveService.NotifyAsync(WorkflowLiveRefreshReason.Resync).ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Contains("history-page:default:i-1:e-2", ApiClient.Calls));
		Assert.Equal(["default:i-1"], LiveService.Following);
	}

	[Fact]
	public async Task Rerun_Accepted_IsFollowedUntilTheNewExecutionShows()
	{
		ArrangeWithActions("Completed");
		IRenderedComponent<OverlayProvider> dialogs = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = RenderPageAt("?step=2");
		Assert.Empty(LiveService.Following);

		Press(cut, "Re-run from here");
		await dialogs.Find("[data-testid=wf-rerun-ok]").ClickAsync().ConfigureAwait(true);
		cut.WaitForAssertion(() => Assert.Contains("Re-run requested", cut.Markup, StringComparison.Ordinal));

		Assert.Equal(["default:i-1"], LiveService.Following);
		NewExecution("Running");
		await LiveService.NotifyAsync(WorkflowLiveRefreshReason.Change).ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Contains("history-page:default:i-1:e-2", ApiClient.Calls));
	}

	[Fact]
	public async Task TheNewExecutionShowing_ThatHasAlreadyFinished_EndsTheFollowing()
	{
		ArrangeWithActions("Failed");
		IRenderedComponent<OverlayProvider> dialogs = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();
		Press(cut, "Rewind");
		Press(dialogs, "Rewind");
		cut.WaitForAssertion(() => Assert.Equal(["default:i-1"], LiveService.Following));

		// The worker ran the new execution to its end before the page read it.
		NewExecution("Failed");
		await LiveService.NotifyAsync(WorkflowLiveRefreshReason.Resync).ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Empty(LiveService.Following));
	}

	// A worker can refuse without saying so: the wait is bounded.
	[Fact]
	public async Task ARequestThatNothingAnswers_IsFollowedForALimitedTime()
	{
		ManualClock clock = new(_created);
		Services.AddSingleton<TimeProvider>(clock);
		ArrangeWithActions("Completed");
		IRenderedComponent<OverlayProvider> dialogs = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = RenderPageAt("?step=2");
		Press(cut, "Re-run from here");
		await dialogs.Find("[data-testid=wf-rerun-ok]").ClickAsync().ConfigureAwait(true);
		cut.WaitForAssertion(() => Assert.Equal(["default:i-1"], LiveService.Following));

		// A change that leaves the execution as it was does not end the wait, nor does a part of the time.
		await LiveService.NotifyAsync(WorkflowLiveRefreshReason.Change).ConfigureAwait(true);
		clock.Advance(TimeSpan.FromMinutes(2) - TimeSpan.FromSeconds(1));
		Assert.Equal(["default:i-1"], LiveService.Following);

		clock.Advance(TimeSpan.FromSeconds(1));
		cut.WaitForAssertion(() => Assert.Empty(LiveService.Following));
	}

	[Fact]
	public void MovingToAnotherInstance_WhileAwaitingANewExecution_LetsGoOfTheWait()
	{
		ManualClock clock = new(_created);
		Services.AddSingleton<TimeProvider>(clock);
		ArrangeWithActions("Failed");
		IRenderedComponent<OverlayProvider> dialogs = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();
		Press(cut, "Rewind");
		Press(dialogs, "Rewind");
		cut.WaitForAssertion(() => Assert.Equal(["default:i-1"], LiveService.Following));

		// The other instance has finished too: nothing of the wait for the first one is carried over to it.
		cut.Render(parameters => parameters.Add(page => page.InstanceId, "i-2"));

		cut.WaitForAssertion(() => Assert.Empty(LiveService.Following));
		Assert.Equal(0, clock.PendingTimers);
	}

	// The service says each change once. One that arrives while the action's own reload is still reading is held back and
	// read when the action ends; otherwise a page whose instance then goes quiet stays as the stale read left it.
	[Fact]
	public async Task Resume_AChangeSignalDuringTheReload_IsNotLost()
	{
		ArrangeWithActions("Suspended");
		IRenderedComponent<OverlayProvider> dialogs = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();
		Assert.Equal(["default:i-1"], LiveService.Following);

		TaskCompletionSource<ApiResponse<IReadOnlyList<WorkflowInstanceResponse>>> executions = new();
		ApiClient.ListWorkflowExecutionsPending = executions.Task;
		Press(cut, "Resume");
		Press(dialogs, "Resume");
		cut.WaitForAssertion(() => Assert.Equal(2, ApiClient.Calls.Count(static call => call == "executions:default:i-1")));

		// The worker applies the resume while the page still reads, and says so once.
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("e-1", "Running"));
		await LiveService.NotifyAsync(WorkflowLiveRefreshReason.Change).ConfigureAwait(true);
		ApiClient.ListWorkflowExecutionsPending = null;
		executions.SetResult(ApiClient.ListWorkflowExecutionsResponse);

		cut.WaitForAssertion(() => Assert.Contains("Running", cut.Find("[data-testid=wf-detail-header]").TextContent, StringComparison.Ordinal));
	}

	// The subscription a rewind starts says where the page stands at once, which can be while the action still reads.
	[Fact]
	public async Task Rewind_TheFirstResyncDuringTheReload_IsNotLost()
	{
		ArrangeWithActions("Failed");
		IRenderedComponent<OverlayProvider> dialogs = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		TaskCompletionSource<ApiResponse<IReadOnlyList<WorkflowInstanceResponse>>> executions = new();
		ApiClient.ListWorkflowExecutionsPending = executions.Task;
		Press(cut, "Rewind");
		Press(dialogs, "Rewind");
		cut.WaitForAssertion(() => Assert.Equal(2, ApiClient.Calls.Count(static call => call == "executions:default:i-1")));

		// The user opens another tab while the action reads: the page renders, and it subscribes at once because it awaits
		// the new execution already.
		Services.GetRequiredService<NavigationManager>().NavigateTo("?tab=history");
		cut.WaitForAssertion(() => Assert.Equal(["default:i-1"], LiveService.Following));

		// The worker has applied the rewind, and the first resync of the new subscription arrives before the reload ends.
		ApiResponse<IReadOnlyList<WorkflowInstanceResponse>> heldAnswer = ApiClient.ListWorkflowExecutionsResponse;
		NewExecution("Running");
		await LiveService.NotifyAsync(WorkflowLiveRefreshReason.Resync).ConfigureAwait(true);
		ApiClient.ListWorkflowExecutionsPending = null;
		executions.SetResult(heldAnswer);

		cut.WaitForAssertion(() => Assert.Contains("history-page:default:i-1:e-2", ApiClient.Calls));
	}

	// Controls: an instance that has not finished is followed anyway, and an action on it changes nothing about that.
	[Theory]
	[InlineData("Suspended")]
	[InlineData("Running")]
	public async Task AnUnfinishedInstance_StaysFollowedAfterAnAction(string status)
	{
		ArrangeWithActions(status);
		IRenderedComponent<OverlayProvider> dialogs = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		if (status == "Suspended")
		{
			Press(cut, "Resume");
			Press(dialogs, "Resume");
		}
		else
		{
			await cut.Find("[data-testid=wf-event-name]").InputAsync("go").ConfigureAwait(true);
			Press(cut, "Raise event");
		}

		Assert.Equal(["default:i-1"], LiveService.Following);
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("e-1", "Completed"));
		await LiveService.NotifyAsync(WorkflowLiveRefreshReason.Change).ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Contains("Completed", cut.Find("[data-testid=wf-detail-header]").TextContent, StringComparison.Ordinal));
	}
}
