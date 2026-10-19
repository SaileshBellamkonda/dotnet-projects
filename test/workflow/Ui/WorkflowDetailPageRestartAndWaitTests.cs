// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using Lumeo;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers what <see cref="WorkflowDetailPage"/> offers with the newer API: restarting, what the instance waits for, the
/// failure of its record and a history read and shown a page at a time.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowDetailPageRestartAndWaitTests : WorkflowUiTestContext
{
	private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

	[Theory]
	[InlineData(false, null)]
	[InlineData(true, WorkflowApiPolicyNames.WORKFLOWS_CONTROL)]
	[InlineData(true, WorkflowApiPolicyNames.WORKFLOWS_CREATE)]
	public void WithoutTheRestartFeatureOrBothPermissions_NoRestartIsOffered(bool offered, string? denied)
	{
		OfferFeatures(offered ? [WorkflowApiFeatureNames.WORKFLOW_RESTART] : [], denied is null ? [] : [denied]);
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("Completed"));

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		Assert.Empty(Buttons(cut, "Restart"));
	}

	[Theory]
	[InlineData("Running", null)]
	[InlineData("Completed", "parent-1")]
	public void ARunningInstanceOrASubWorkflow_IsNotRestarted(string status, string? parent)
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_RESTART]);
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance(status) with { ParentInstanceId = parent });

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		Assert.Empty(Buttons(cut, "Restart"));
	}

	[Fact]
	public void Restarting_AsksFirstAndOpensTheNewInstance()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_RESTART]);
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("Failed"));
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		Buttons(cut, "Restart").Single().Click();
		Assert.Null(ApiClient.LastRestartWorkflowRequest);
		dialogHost.Find("[data-testid=wf-restart-ok]").Click();

		cut.WaitForAssertion(() => Assert.EndsWith("/workflow/hubs/default/instances/restarted", Navigation.Uri, StringComparison.Ordinal));
		Assert.Contains("restart:default:i-1", ApiClient.Calls);
		Assert.False(ApiClient.LastRestartWorkflowRequest!.OverrideInput);
		Assert.Null(ApiClient.LastRestartWorkflowRequest.NewInstanceId);
	}

	[Fact]
	public void CancellingARestart_SendsNothing()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_RESTART]);
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("Failed"));
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();
		Buttons(cut, "Restart").Single().Click();

		dialogHost.Find("[data-testid=wf-restart-cancel]").Click();

		Assert.Null(ApiClient.LastRestartWorkflowRequest);
		Assert.DoesNotContain("restart:default:i-1", ApiClient.Calls);
		dialogHost.WaitForAssertion(() => Assert.Empty(dialogHost.FindAll("[role=dialog]")));
	}

	[Fact]
	[SuppressMessage("Usage", "CA1849:Call async methods when in an async method", Justification = "The click handler awaits the dialog that this test fills in next, so awaiting the click would wait for the dialog for ever.")]
	public async Task AnotherInputAndAnId_AreSentOnceTheInputIsJson()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_RESTART]);
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("Failed"));
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();
		Buttons(cut, "Restart").Single().Click();
		await dialogHost.Find("[data-testid=wf-restart-id]").InputAsync(new ChangeEventArgs { Value = "again-1" });
		await dialogHost.Find("[role=checkbox]").ClickAsync();

		await TypeJsonAsync(dialogHost, "{not json");
		Assert.True(dialogHost.Find("[data-testid=wf-restart-ok]").HasAttribute("disabled"));
		await dialogHost.Find("[data-testid=wf-restart-ok]").ClickAsync();
		Assert.Null(ApiClient.LastRestartWorkflowRequest);

		await TypeJsonAsync(dialogHost, "{\"count\":2}");
		dialogHost.Find("[data-testid=wf-restart-ok]").Click();

		cut.WaitForAssertion(() => Assert.True(ApiClient.LastRestartWorkflowRequest?.OverrideInput));
		Assert.Equal("again-1", ApiClient.LastRestartWorkflowRequest!.NewInstanceId);
		Assert.Equal(2, ApiClient.LastRestartWorkflowRequest.Input!.Value.GetProperty("count").GetInt32());
	}

	[Theory]
	[InlineData(false, true)]
	[InlineData(true, false)]
	public void WithoutThePendingFeatureOrPermission_NothingAsksWhatTheInstanceWaitsFor(bool offered, bool authorized)
	{
		OfferFeatures(offered ? [WorkflowApiFeatureNames.WORKFLOW_PENDING] : [], authorized ? [] : [WorkflowApiPolicyNames.WORKFLOWS_READ]);
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("Running"));

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		Assert.Empty(cut.FindAll("[data-testid=url-tab-pending]"));
		Assert.DoesNotContain("pending:default:i-1", ApiClient.Calls);
	}

	[Fact]
	public void TheWaitingTab_ListsTheEventsAndTimersOfTheApi()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_PENDING]);
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("Running"));
		ApiClient.GetWorkflowPendingResponse = FakeWorkflowApiClient.Ok(new WorkflowPendingResponse
		{
			Events = ["Receipt"],
			Timers =
			[
				new WorkflowPendingTimerResponse { TimerId = 0, FireAt = DateTimeOffset.UtcNow.AddHours(1), IsExecutionDeadline = true },
				new WorkflowPendingTimerResponse { TimerId = 1, FireAt = DateTimeOffset.UtcNow.AddHours(1), EventName = "Receipt", IsExecutionDeadline = false },
			],
		});
		Navigation.NavigateTo("?tab=pending");

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		Assert.Equal(["Receipt"], cut.FindAll(".wf-pending-events li").Select(static item => item.TextContent.Trim()));
		string[] timers = [.. cut.FindAll(".wf-pending-timers li").Select(static item => item.TextContent)];
		Assert.Contains("Execution deadline", timers[0], StringComparison.Ordinal);
		Assert.Contains("Time limit of event 'Receipt'", timers[1], StringComparison.Ordinal);
	}

	[Fact]
	public void TheFailureOfTheRecord_IsShownWhole()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("Failed") with
		{
			FailureDetails = new WorkflowFailureResponse
			{
				ErrorType = "System.InvalidOperationException",
				ErrorMessage = "no stock",
				StackTrace = "at Order.Run()",
				Category = "Application",
				IsNonRetriable = true,
				InnerFailure = new WorkflowFailureResponse { ErrorType = "System.TimeoutException", ErrorMessage = "slow", Category = "Application", IsNonRetriable = false },
			},
		});

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		string failure = cut.Find("[data-testid=wf-detail-failure]").TextContent;
		Assert.Contains("System.InvalidOperationException: no stock", failure, StringComparison.Ordinal);
		Assert.Contains("not retriable", failure, StringComparison.Ordinal);
		Assert.Contains("at Order.Run()", failure, StringComparison.Ordinal);
		Assert.Contains("Caused by System.TimeoutException", failure, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheHistory_IsReadInPagesOnlyWhereTheApiPagesIt(bool paged)
	{
		OfferFeatures(paged ? [WorkflowApiFeatureNames.WORKFLOW_HISTORY_SUMMARY] : []);
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("Running"));
		IReadOnlyList<WorkflowHistoryEventResponse> rows = Turns(3);
		ApiClient.HistoryPage = (afterSequence, _) => afterSequence is null && paged
			? Page([rows[0], rows[1]], next: "1")
			: Page(afterSequence is null ? rows : [rows[2]], next: null);
		Navigation.NavigateTo("?tab=history");

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		Assert.Equal(3, cut.FindAll("[data-testid=wf-history] tbody tr").Count);
		List<(long?, int?, bool?)> expected = paged ? [(null, 500, true), (1, 500, true)] : [(null, null, true)];
		Assert.Equal(expected, ApiClient.HistoryPageReads);
	}

	[Fact]
	public void TheHistoryTable_ShowsAHundredEventsAtATime()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("Running"));
		ApiClient.GetWorkflowHistoryPageResponse = FakeWorkflowApiClient.Ok(Turns(150));
		Navigation.NavigateTo("?tab=history");

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		Assert.Equal(100, cut.FindAll("[data-testid=wf-history] tbody tr").Count);
		Assert.Contains("Showing 100 of 150 events.", cut.Markup, StringComparison.Ordinal);

		Buttons(cut, "Show more events").Single().Click();

		cut.WaitForAssertion(() => Assert.Equal(150, cut.FindAll("[data-testid=wf-history] tbody tr").Count));
		Assert.Empty(Buttons(cut, "Show more events"));
	}

	private IRenderedComponent<WorkflowDetailPage> RenderPage()
		=> Render<WorkflowDetailPage>(parameters => parameters.Add(page => page.InstanceId, "i-1"));

	private static List<IElement> Buttons(IRenderedComponent<WorkflowDetailPage> cut, string text)
		=> [.. cut.FindAll("button").Where(button => button.TextContent.Trim() == text)];

	private static IReadOnlyList<WorkflowHistoryEventResponse> Turns(int count)
	{
		JsonObject[] records = [.. Enumerable.Range(0, count).Select(static _ => RunGraphFixtures.Turn())];

		return RunGraphFixtures.History(records);
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Ownership transfers to the returned ApiResponse<T>.")]
	private static ApiResponse<IReadOnlyList<WorkflowHistoryEventResponse>> Page(IReadOnlyList<WorkflowHistoryEventResponse> events, string? next)
	{
		HttpResponseMessage message = new(HttpStatusCode.OK) { RequestMessage = new HttpRequestMessage() };

		if (next is not null)
		{
			message.Headers.Add("X-Next-Sequence", next);
		}

		return new(message, events, new RefitSettings());
	}

	private static WorkflowInstanceResponse Instance(string status) => new()
	{
		InstanceId = "i-1",
		ExecutionId = "e-1",
		Name = "Order",
		Status = status,
		CreatedTime = DateTimeOffset.UtcNow,
		LastUpdatedTime = DateTimeOffset.UtcNow,
	};
}
