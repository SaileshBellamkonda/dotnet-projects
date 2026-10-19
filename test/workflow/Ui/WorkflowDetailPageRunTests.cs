// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers the run section of <see cref="WorkflowDetailPage"/>: the graph read as a summary, the selection kept in the
/// address, the payloads read for the selected step only, and the timeline.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowDetailPageRunTests : WorkflowUiTestContext
{
	private static readonly DateTimeOffset _created = new(2026, 1, 2, 3, 0, 0, TimeSpan.Zero);

	[Fact]
	public void WithNothingSelected_ShowsPreviewsButReadsNoPayload()
	{
		Arrange(RunGraphFixtures.Sequential);

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		IElement preview = cut.Find(".wf-graph-node[data-node-id='2'] .wf-graph-preview");
		Assert.Contains("Input (15 B)", preview.TextContent, StringComparison.Ordinal);
		Assert.Contains("Reserve input", preview.TextContent, StringComparison.Ordinal);
		Assert.Contains("Select a step to see its input and output.", cut.Find(".wf-step").TextContent, StringComparison.Ordinal);
		Assert.DoesNotContain("Reserve input", cut.Find(".wf-step").TextContent, StringComparison.Ordinal);
		Assert.True(ApiClient.LastHistoryPageSummary);
		Assert.DoesNotContain(ApiClient.Calls, call => call.StartsWith("history-event:", StringComparison.Ordinal));
	}

	[Fact]
	public void SelectingAStep_ReadsItsPayloadsAndWritesTheAddress()
	{
		Arrange(RunGraphFixtures.Sequential);
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		cut.Find("[aria-label='Step Reserve, completed']").Click();

		cut.WaitForAssertion(() => Assert.Contains("Reserve input", cut.Find(".wf-step-input").TextContent, StringComparison.Ordinal));
		Assert.Contains("done", cut.Find(".wf-step-output").TextContent, StringComparison.Ordinal);
		Assert.EndsWith("step=2", Navigation.Uri, StringComparison.Ordinal);
		Assert.Contains("history-event:default:i-1:e-1:2", ApiClient.Calls);
		Assert.Contains("history-event:default:i-1:e-1:4", ApiClient.Calls);
		Assert.Single(cut.FindAll("[aria-label='Step Reserve, completed, selected']"));
	}

	[Fact]
	public void ClosingTheStepPanel_ClearsTheSelection()
	{
		Arrange(RunGraphFixtures.Sequential);
		Navigation.NavigateTo("?step=2");
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		cut.Find("button[aria-label='Close step details']").Click();

		cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".wf-step-input")));
		Assert.DoesNotContain("step=", Navigation.Uri, StringComparison.Ordinal);
	}

	[Fact]
	public void OpeningWithAStepInTheAddress_SelectsIt()
	{
		Arrange(RunGraphFixtures.Sequential);
		Navigation.NavigateTo("?step=5");

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		Assert.Contains("Charge input", cut.Find(".wf-step-input").TextContent, StringComparison.Ordinal);
		Assert.Single(cut.FindAll("[aria-label='Step Charge, completed, selected']"));
	}

	[Fact]
	public void TheStartAndEndNodes_ShowTheInputAndOutputOfTheInstance()
	{
		Arrange(RunGraphFixtures.Sequential);
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		cut.Find("[aria-label='Start, completed']").Click();

		cut.WaitForAssertion(() => Assert.Contains("orderId", cut.Find(".wf-step-input").TextContent, StringComparison.Ordinal));
		Assert.Empty(cut.FindAll(".wf-step-output"));

		cut.Find("[aria-label='End, completed']").Click();

		cut.WaitForAssertion(() => Assert.Contains("result", cut.Find(".wf-step-output").TextContent, StringComparison.Ordinal));
		Assert.Empty(cut.FindAll(".wf-step-input"));
	}

	[Fact]
	public void AStartThatHistorySaysNothingAbout_TakesTheInputOfTheExecution()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("e-1", "ContinuedAsNew", input: "{\"turn\":7}"));
		Navigation.NavigateTo("?step=-1");

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		Assert.Contains("turn", cut.Find(".wf-step-input").TextContent, StringComparison.Ordinal);
		Assert.Single(cut.FindAll("[aria-label='Start, completed, selected']"));
	}

	[Fact]
	public void AFailedStep_ShowsItsFailure()
	{
		Arrange(RunGraphFixtures.DurableRetry);
		Navigation.NavigateTo("?step=2");

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		string failure = cut.Find(".wf-step-failure").TextContent;
		Assert.Contains("System.TimeoutException", failure, StringComparison.Ordinal);
		Assert.Contains("The call timed out.", failure, StringComparison.Ordinal);
		Assert.Contains("boom", failure, StringComparison.Ordinal);
	}

	[Fact]
	public void TheContinuedAsNewNode_ShowsTheNextExecutionAndLinksToIt()
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("e-2", "Running", input: "{\"count\":3}"));
		ApiClient.ListWorkflowExecutionsResponse = FakeWorkflowApiClient.Ok<IReadOnlyList<WorkflowInstanceResponse>>(
		[
			Instance("e-2", "Running", input: "{\"count\":3}"),
			Instance("e-1", "ContinuedAsNew", input: "2"),
		]);
		ApiClient.GetWorkflowHistoryPageResponse = FakeWorkflowApiClient.Ok(RunGraphSummaryRows.Of(RunGraphFixtures.ContinueAsNew));
		Navigation.NavigateTo("?execution=e-1&step=-2");

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		string panel = cut.Find(".wf-step").TextContent;
		Assert.Contains("e-2", panel, StringComparison.Ordinal);
		Assert.Contains("Running", panel, StringComparison.Ordinal);
		Assert.Contains("count", cut.Find(".wf-step-output").TextContent, StringComparison.Ordinal);
		Assert.Contains("history-page:default:i-1:e-1", ApiClient.Calls);

		string link = cut.FindAll("a").Single(a => a.TextContent.Contains("Open execution", StringComparison.Ordinal)).GetAttribute("href")!;
		Assert.EndsWith("execution=e-2", link, StringComparison.Ordinal);

		Navigation.NavigateTo(link);

		cut.WaitForAssertion(() => Assert.Contains("history-page:default:i-1:e-2", ApiClient.Calls));
	}

	[Fact]
	public void AnEventThatCannotBeRead_ShowsAnErrorThatCanBeRetried()
	{
		Arrange(RunGraphFixtures.Sequential);
		ApiClient.HistoryEvents.Clear();
		Navigation.NavigateTo("?step=2");
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		Assert.Contains("Could not load step details (404).", cut.Find(".wf-step").TextContent, StringComparison.Ordinal);
		Assert.Empty(cut.FindAll(".wf-step-input"));

		foreach (WorkflowHistoryEventResponse row in RunGraphFixtures.Sequential)
		{
			ApiClient.HistoryEvents[row.SequenceNumber] = row;
		}

		cut.FindAll(".wf-step button").Single(button => button.TextContent.Contains("Try again", StringComparison.Ordinal)).Click();

		cut.WaitForAssertion(() => Assert.Contains("Reserve input", cut.Find(".wf-step-input").TextContent, StringComparison.Ordinal));
	}

	[Fact]
	public void AStepTheExecutionDoesNotHave_IsSaidSo()
	{
		Arrange(RunGraphFixtures.Sequential);
		Navigation.NavigateTo("?step=99");

		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		Assert.Contains("This execution has no such step.", cut.Find(".wf-step").TextContent, StringComparison.Ordinal);
	}

	[Fact]
	public void SelectingABarOfTheTimeline_SelectsTheStep()
	{
		Arrange(RunGraphFixtures.Sequential);
		Navigation.NavigateTo("?tab=timeline");
		IRenderedComponent<WorkflowDetailPage> cut = RenderPage();

		cut.FindAll("button.ui-gantt-row")[0].Click();

		cut.WaitForAssertion(() => Assert.Contains("Reserve input", cut.Find(".wf-step-input").TextContent, StringComparison.Ordinal));
		Assert.Contains("step=2", Navigation.Uri, StringComparison.Ordinal);
	}

	private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

	private IRenderedComponent<WorkflowDetailPage> RenderPage()
		=> Render<WorkflowDetailPage>(parameters => parameters.Add(page => page.InstanceId, "i-1"));

	// A completed instance whose history reads as a summary, with every event also readable in full.
	private void Arrange(IReadOnlyList<WorkflowHistoryEventResponse> history)
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance("e-1", "Completed"));
		ApiClient.GetWorkflowHistoryPageResponse = FakeWorkflowApiClient.Ok(RunGraphSummaryRows.Of(history));
		foreach (WorkflowHistoryEventResponse row in history)
		{
			ApiClient.HistoryEvents[row.SequenceNumber] = row;
		}
	}

	private static WorkflowInstanceResponse Instance(string executionId, string status, string? input = null) => new()
	{
		InstanceId = "i-1",
		ExecutionId = executionId,
		Name = "Order",
		Status = status,
		Input = input,
		CreatedTime = _created,
		LastUpdatedTime = _created,
	};
}
