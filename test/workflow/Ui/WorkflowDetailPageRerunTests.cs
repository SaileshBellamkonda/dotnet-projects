// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using GoldBull.Workflow.Ui.Live;

using Lumeo;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers running a finished execution again from a step on <see cref="WorkflowDetailPage"/>: who is offered it and for
/// what, the confirmation that lists the preview, and what is said once it is asked for or refused.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowDetailPageRerunTests : WorkflowUiTestContext
{
	private const string BUTTON = "Re-run from here";
	private const string PREVIEW_CALL = "rerun-preview:default:i-1:e-1:2";
	private const string RERUN_CALL = "rerun:default:i-1";

	private static readonly DateTimeOffset _created = new(2026, 1, 2, 3, 0, 0, TimeSpan.Zero);

	[Theory]
	[InlineData("Completed")]
	[InlineData("Failed")]
	[InlineData("Terminated")]
	public void AStepOfAFinishedRun_CanBeRunAgain(string status)
	{
		Arrange(status);

		IRenderedComponent<WorkflowDetailPage> cut = RenderStep(2);

		Assert.NotNull(RerunButton(cut));
	}

	[Theory]
	[InlineData("Running")]
	[InlineData("Pending")]
	[InlineData("Suspended")]
	[InlineData("ContinuedAsNew")]
	[InlineData("Canceled")]
	public void ARunThatIsNotFinished_CannotBeRunAgain(string status)
	{
		Arrange(status);

		IRenderedComponent<WorkflowDetailPage> cut = RenderStep(2);

		Assert.Null(RerunButton(cut));
	}

	[Theory]
	[InlineData(-1)]
	[InlineData(-2)]
	public void ANodeThatIsNoTask_CannotBeRunAgain(long node)
	{
		Arrange("Completed");

		IRenderedComponent<WorkflowDetailPage> cut = RenderStep(node);

		Assert.Null(RerunButton(cut));
	}

	[Fact]
	public void ATimer_CannotBeRunAgain()
	{
		Arrange("Completed", RunGraphFixtures.NumberedRetry);

		IRenderedComponent<WorkflowDetailPage> cut = RenderStep(5);

		Assert.Contains("Timer", cut.Find(".wf-step").TextContent, StringComparison.Ordinal);
		Assert.Null(RerunButton(cut));
	}

	[Fact]
	public void WithoutTheFeature_IsNotOffered()
	{
		Arrange("Completed", rerun: false);

		IRenderedComponent<WorkflowDetailPage> cut = RenderStep(2);

		Assert.Null(RerunButton(cut));
	}

	[Theory]
	[InlineData(WorkflowApiPolicyNames.WORKFLOWS_CONTROL)]
	[InlineData(WorkflowApiPolicyNames.WORKFLOWS_READ)]
	public void WithoutBothPermissions_IsNotOffered(string denied)
	{
		Arrange("Completed", deniedPolicy: denied);

		IRenderedComponent<WorkflowDetailPage> cut = RenderStep(2);

		Assert.Null(RerunButton(cut));
	}

	[Fact]
	public void AnEarlierExecution_CannotBeRunAgain()
	{
		Arrange("Completed");
		ApiClient.ListWorkflowExecutionsResponse = FakeWorkflowApiClient.Ok<IReadOnlyList<WorkflowInstanceResponse>>(
		[
			Instance("e-1", "Completed"),
			Instance("e-0", "Failed"),
		]);
		Services.GetRequiredService<NavigationManager>().NavigateTo("?execution=e-0&step=2");

		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(page => page.InstanceId, "i-1"));

		Assert.Contains("history-page:default:i-1:e-0", ApiClient.Calls);
		Assert.Null(RerunButton(cut));
	}

	[Fact]
	public void TheConfirmation_ListsWhatThePreviewReturnsAndWarnsAboutSideEffects()
	{
		Arrange("Completed");
		ApiClient.PreviewRerunWorkflowResponse = FakeWorkflowApiClient.Ok(new RerunPreviewResponse
		{
			TasksToRun =
			[
				new RerunTaskResponse { SequenceNumber = 2, TaskId = 0, Kind = "StepScheduled", Name = "Reserve" },
				new RerunTaskResponse { SequenceNumber = 5, TaskId = 1, Kind = "ApprovalRequested", Name = "finance" },
			],
			EventsToDeliver = ["payment-received"],
			LocksToRelease = ["@counter@1"],
			TimersToSet = [new RerunTimerResponse { TimerId = 7, EventName = "receipt", IsExecutionDeadline = false }],
		});
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = RenderStep(2);

		RerunButton(cut)!.Click();

		dialogHost.WaitForAssertion(() => Assert.Contains("Runs again", dialogHost.Markup, StringComparison.Ordinal));
		Assert.Contains(PREVIEW_CALL, ApiClient.Calls);
		string tasks = dialogHost.Find(".wf-rerun-tasks").TextContent;
		Assert.Contains("Reserve (step)", tasks, StringComparison.Ordinal);
		Assert.Contains("finance (approval, asked again)", tasks, StringComparison.Ordinal);
		Assert.Contains("payment-received", dialogHost.Find(".wf-rerun-events").TextContent, StringComparison.Ordinal);
		Assert.Contains("@counter@1", dialogHost.Find(".wf-rerun-locks").TextContent, StringComparison.Ordinal);
		Assert.Contains("Time limit of event receipt", dialogHost.Find(".wf-rerun-timers").TextContent, StringComparison.Ordinal);
		Assert.Contains("happens again", dialogHost.Find(".wf-rerun").TextContent, StringComparison.Ordinal);
		Assert.DoesNotContain(RERUN_CALL, ApiClient.Calls);
	}

	[Fact]
	public void Confirming_RequestsTheRerunOfThatRecordAndSaysWhereTheOutcomeShows()
	{
		Arrange("Completed");
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = RenderStep(2);
		RerunButton(cut)!.Click();

		dialogHost.Find("[data-testid=wf-rerun-ok]").Click();

		cut.WaitForAssertion(() => Assert.Contains("Re-run requested, not yet applied.", cut.Markup, StringComparison.Ordinal));
		Assert.Contains("listed under Execution", cut.Markup, StringComparison.Ordinal);
		Assert.Contains(RERUN_CALL, ApiClient.Calls);
		Assert.Equal("e-1", ApiClient.LastRerunWorkflowRequest!.ExpectedExecutionId);
		Assert.Equal(2, ApiClient.LastRerunWorkflowRequest.SequenceNumber);
		Assert.Equal("Re-run from the UI.", ApiClient.LastRerunWorkflowRequest.Reason);
	}

	[Fact]
	public void Canceling_RequestsNothing()
	{
		Arrange("Completed");
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = RenderStep(2);
		RerunButton(cut)!.Click();

		dialogHost.Find("[data-testid=wf-rerun-cancel]").Click();

		Assert.Contains(PREVIEW_CALL, ApiClient.Calls);
		Assert.DoesNotContain(RERUN_CALL, ApiClient.Calls);
	}

	[Fact]
	public void ATypedReason_IsSentWithTheRerun()
	{
		Arrange("Completed");
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = RenderStep(2);
		RerunButton(cut)!.Click();

		dialogHost.Find("[data-testid=wf-rerun-reason]").Input("The stock came in.");
		dialogHost.Find("[data-testid=wf-rerun-ok]").Click();

		cut.WaitForAssertion(() => Assert.Equal("The stock came in.", ApiClient.LastRerunWorkflowRequest?.Reason));
	}

	[Fact]
	public async Task ARefusedPreview_SaysWhyAndAsksNothing()
	{
		Arrange("Completed");
		ApiClient.PreviewRerunWorkflowResponse = await RefusedAsync<RerunPreviewResponse>("The task was recorded by the turn that ended the execution.").ConfigureAwait(true);
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = RenderStep(2);

		await RerunButton(cut)!.ClickAsync().ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Contains(
			"Could not preview the re-run (409). The task was recorded by the turn that ended the execution.",
			cut.Markup,
			StringComparison.Ordinal));
		Assert.Empty(dialogHost.FindAll("button"));
		Assert.DoesNotContain(RERUN_CALL, ApiClient.Calls);
	}

	[Fact]
	[SuppressMessage("Usage", "CA1849:Call async methods when in an async method", Justification = "The click handler awaits the dialog that this test confirms next, so awaiting the click would wait for the dialog for ever.")]
	public async Task ARefusedRequest_SaysWhy()
	{
		Arrange("Completed");
		ApiClient.ControlResponse = await RefusedAsync<string>("The instance has moved on.").ConfigureAwait(true);
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = RenderStep(2);
		RerunButton(cut)!.Click();

		await dialogHost.Find("[data-testid=wf-rerun-ok]").ClickAsync().ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Contains("Could not request the re-run (409). The instance has moved on.", cut.Markup, StringComparison.Ordinal));
		Assert.DoesNotContain("Re-run requested", cut.Markup, StringComparison.Ordinal);
	}

	// An address that pins the current execution, as the runs grid and the approval links write it: once the request is
	// accepted the page no longer stays on the execution that was acted on, and a worker that is fast shows the new one.
	[Fact]
	public void Rerun_WithThePinnedExecutionInTheAddress_ShowsTheNewExecution()
	{
		Arrange("Completed");
		ListExecutions(Instance("e-1", "Completed"));
		Services.GetRequiredService<NavigationManager>().NavigateTo("?execution=e-1&step=2");
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(page => page.InstanceId, "i-1"));
		Assert.NotEmpty(cut.FindAll(".wf-step-title"));
		RerunButton(cut)!.Click();

		// The worker was fast: the reload after the 202 already finds the new execution.
		NewExecution("Running");
		dialogHost.Find("[data-testid=wf-rerun-ok]").Click();

		// The new execution is there when the reload reads, so the request is not said to be pending.
		cut.WaitForAssertion(() => Assert.Contains("The new execution is shown.", cut.Markup, StringComparison.Ordinal));
		Assert.Contains("history-page:default:i-1:e-2", ApiClient.Calls);
		string address = Services.GetRequiredService<NavigationManager>().Uri;
		Assert.DoesNotContain("execution=", address, StringComparison.Ordinal);
		Assert.DoesNotContain("step=", address, StringComparison.Ordinal);
		Assert.Empty(cut.FindAll(".wf-step-title"));
	}

	[Fact]
	public void Rerun_WhenTheWorkerIsFast_DoesNotSelectTheStepAgainInTheNewExecution()
	{
		Arrange("Completed");
		ListExecutions(Instance("e-1", "Completed"));
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = RenderStep(2);
		Assert.NotEmpty(cut.FindAll(".wf-step-title"));
		RerunButton(cut)!.Click();

		// A step number of the old execution means another step, or none, in the new one.
		NewExecution("Running");
		dialogHost.Find("[data-testid=wf-rerun-ok]").Click();

		cut.WaitForAssertion(() => Assert.Contains("history-page:default:i-1:e-2", ApiClient.Calls));
		Assert.DoesNotContain("step=", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
		Assert.Empty(cut.FindAll(".wf-step-title"));
	}

	[Fact]
	[SuppressMessage("Usage", "CA1849:Call async methods when in an async method", Justification = "The click handler awaits the dialog that this test confirms next, so awaiting the click would wait for the dialog for ever.")]
	public async Task Rerun_WithThePinnedExecutionInTheAddress_LeavesItOnceAccepted_AndShowsTheNewExecutionWhenItArrives()
	{
		Arrange("Completed");
		ListExecutions(Instance("e-1", "Completed"));
		Services.GetRequiredService<NavigationManager>().NavigateTo("?execution=e-1&step=2");
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = Render<WorkflowDetailPage>(parameters => parameters.Add(page => page.InstanceId, "i-1"));
		RerunButton(cut)!.Click();
		await dialogHost.Find("[data-testid=wf-rerun-ok]").ClickAsync().ConfigureAwait(true);
		cut.WaitForAssertion(() => Assert.Contains("Re-run requested", cut.Markup, StringComparison.Ordinal));

		// Not applied yet: the address is free of the execution, so that what comes next is not held on the old one.
		Assert.DoesNotContain("execution=", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
		Assert.DoesNotContain("history-page:default:i-1:e-2", ApiClient.Calls);

		NewExecution("Running");
		await LiveService.NotifyAsync(WorkflowLiveRefreshReason.Change).ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Contains("history-page:default:i-1:e-2", ApiClient.Calls));
		Assert.Empty(cut.FindAll(".wf-step-title"));
		Assert.DoesNotContain("step=", Services.GetRequiredService<NavigationManager>().Uri, StringComparison.Ordinal);
	}

	// The instance still reads as finished until a worker acts, so a second request would be sent for the same execution.
	[Fact]
	public void WhileTheNewExecutionIsAwaited_NeitherRewindNorRerunCanBeSent()
	{
		Arrange("Failed");
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = RenderStep(2);
		Assert.False(RewindButton(cut).HasAttribute("disabled"));
		Assert.False(RerunButton(cut)!.HasAttribute("disabled"));
		RerunButton(cut)!.Click();
		dialogHost.Find("[data-testid=wf-rerun-ok]").Click();
		cut.WaitForAssertion(() => Assert.Contains("Re-run requested", cut.Markup, StringComparison.Ordinal));

		Assert.True(RewindButton(cut).HasAttribute("disabled"));
		Assert.True(RerunButton(cut)!.HasAttribute("disabled"));

		// A press reaches the handler of a disabled button here, as one that was sent before it showed as disabled does.
		RewindButton(cut).Click();
		RerunButton(cut)!.Click();

		Assert.Empty(dialogHost.FindAll("[data-testid=confirm-ok]"));
		Assert.Single(ApiClient.Calls, static call => call == PREVIEW_CALL);
		Assert.Single(ApiClient.Calls, static call => call == RERUN_CALL);
	}

	[Fact]
	[SuppressMessage("Usage", "CA1849:Call async methods when in an async method", Justification = "The click handler awaits the dialog that this test confirms next, so awaiting the click would wait for the dialog for ever.")]
	public async Task WhenTheNewExecutionShows_TheRequestIsNoLongerSaidToBePending_AndTheStatusDecidesTheActions()
	{
		Arrange("Completed");
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = RenderStep(2);
		RerunButton(cut)!.Click();
		await dialogHost.Find("[data-testid=wf-rerun-ok]").ClickAsync().ConfigureAwait(true);
		cut.WaitForAssertion(() => Assert.Contains("not yet applied", cut.Markup, StringComparison.Ordinal));

		NewExecution("Failed");
		await LiveService.NotifyAsync(WorkflowLiveRefreshReason.Change).ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.DoesNotContain("not yet applied", cut.Markup, StringComparison.Ordinal));
		Assert.Contains("new execution", cut.Find("[data-testid=wf-alert]").TextContent, StringComparison.Ordinal);
		Assert.False(RewindButton(cut).HasAttribute("disabled"));
	}

	[Fact]
	[SuppressMessage("Usage", "CA1849:Call async methods when in an async method", Justification = "The click handler awaits the dialog that this test confirms next, so awaiting the click would wait for the dialog for ever.")]
	public async Task WhenNothingAppears_TheMessageSaysSo_AndTheActionsComeBack()
	{
		ManualClock clock = new(_created);
		Services.AddSingleton<TimeProvider>(clock);
		Arrange("Failed");
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = RenderStep(2);
		RerunButton(cut)!.Click();
		await dialogHost.Find("[data-testid=wf-rerun-ok]").ClickAsync().ConfigureAwait(true);
		cut.WaitForAssertion(() => Assert.True(RewindButton(cut).HasAttribute("disabled")));

		clock.Advance(TimeSpan.FromMinutes(2));

		cut.WaitForAssertion(() => Assert.Contains("No new execution has appeared yet", cut.Markup, StringComparison.Ordinal));
		Assert.Contains("Refresh", cut.Find("[data-testid=wf-alert]").TextContent, StringComparison.Ordinal);
		Assert.DoesNotContain("Re-run requested", cut.Markup, StringComparison.Ordinal);
		Assert.False(RewindButton(cut).HasAttribute("disabled"));
		Assert.False(RerunButton(cut)!.HasAttribute("disabled"));

		// Refresh reads again, and what it finds takes the notice away.
		NewExecution("Running");
		await cut.InvokeAsync(() => cut.FindComponent<LiveUpdatesToolbar>().Instance.OnRefresh.InvokeAsync()).ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.DoesNotContain("No new execution has appeared yet", cut.Markup, StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Usage", "CA1849:Call async methods when in an async method", Justification = "The click handler awaits the dialog that this test confirms next, so awaiting the click would wait for the dialog for ever.")]
	public async Task AnExecutionNothingReported_IsReadBeforeTheWaitSaysNoneAppeared()
	{
		ManualClock clock = new(_created);
		Services.AddSingleton<TimeProvider>(clock);
		Arrange("Failed");
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = RenderStep(2);
		RerunButton(cut)!.Click();
		await dialogHost.Find("[data-testid=wf-rerun-ok]").ClickAsync().ConfigureAwait(true);
		cut.WaitForAssertion(() => Assert.True(RewindButton(cut).HasAttribute("disabled")));

		// A worker applied the request, and with live updates off nothing says so.
		NewExecution("Running");
		clock.Advance(TimeSpan.FromMinutes(2));

		cut.WaitForAssertion(() => Assert.Contains("The new execution is shown.", cut.Markup, StringComparison.Ordinal));
		Assert.DoesNotContain("No new execution has appeared yet", cut.Markup, StringComparison.Ordinal);
	}

	private static IElement RewindButton(IRenderedComponent<WorkflowDetailPage> cut)
		=> cut.FindAll("button").Last(static button => button.TextContent.Trim().EndsWith("Rewind", StringComparison.Ordinal));

	private void ListExecutions(params WorkflowInstanceResponse[] executions)
		=> ApiClient.ListWorkflowExecutionsResponse = FakeWorkflowApiClient.Ok<IReadOnlyList<WorkflowInstanceResponse>>(executions);

	// What the API answers once a worker has applied the request: another current execution, the first one still listed.
	private void NewExecution(string status)
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("e-2", status));
		ListExecutions(Instance("e-2", status), Instance("e-1", "Completed"));
	}

	// A refusal as the client reads one: a 409 carrying a problem response.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Ownership transfers to the returned ApiResponse<T>, which callers dispose.")]
	private static async Task<ApiResponse<T>> RefusedAsync<T>(string detail)
	{
		HttpRequestMessage request = new(HttpMethod.Post, "http://localhost/unused");
		HttpResponseMessage response = new(HttpStatusCode.Conflict)
		{
			RequestMessage = request,
			Content = new StringContent($$"""{"status":409,"detail":"{{detail}}"}""", Encoding.UTF8, "application/problem+json"),
		};
		RefitSettings settings = new();
		ApiException error = await ApiException.Create(request, HttpMethod.Post, response, settings).ConfigureAwait(true);

		return new ApiResponse<T>(response, default, settings, error);
	}

	private static IElement? RerunButton(IRenderedComponent<WorkflowDetailPage> cut)
		=> cut.FindAll(".wf-step button").SingleOrDefault(button => button.TextContent.Contains(BUTTON, StringComparison.Ordinal));

	private static WorkflowInstanceResponse Instance(string executionId, string status) => new()
	{
		InstanceId = "i-1",
		ExecutionId = executionId,
		Name = "Order",
		Status = status,
		CreatedTime = _created,
		LastUpdatedTime = _created,
	};

	private IRenderedComponent<WorkflowDetailPage> RenderStep(long node)
	{
		Services.GetRequiredService<NavigationManager>().NavigateTo($"?step={node.ToString(CultureInfo.InvariantCulture)}");

		return Render<WorkflowDetailPage>(parameters => parameters.Add(page => page.InstanceId, "i-1"));
	}

	private void Arrange(string status, IReadOnlyList<WorkflowHistoryEventResponse>? history = null, bool rerun = true, string? deniedPolicy = null)
	{
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Ok(new EntrypointResponse
		{
			TaskHub = "default",
			Features = new Dictionary<string, bool>(StringComparer.Ordinal) { [WorkflowApiFeatureNames.WORKFLOW_RERUN] = rerun },
			Authorized = WorkflowApiPolicyNames.All.ToDictionary(
				policy => policy,
				policy => !string.Equals(policy, deniedPolicy, StringComparison.Ordinal),
				StringComparer.Ordinal),
		});
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("e-1", status));

		IReadOnlyList<WorkflowHistoryEventResponse> rows = history ?? RunGraphFixtures.Sequential;
		ApiClient.GetWorkflowHistoryPageResponse = FakeWorkflowApiClient.Ok(RunGraphSummaryRows.Of(rows));
		foreach (WorkflowHistoryEventResponse row in rows)
		{
			ApiClient.HistoryEvents[row.SequenceNumber] = row;
		}
	}
}
