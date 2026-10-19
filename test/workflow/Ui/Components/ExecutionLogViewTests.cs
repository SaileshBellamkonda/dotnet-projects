// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Live;

namespace GoldBull.Workflow.Ui.Components;

/// <summary>
/// Covers <see cref="ExecutionLogView"/>: what it shows, what the level filter asks for, and following. What the live
/// service says to the view, a look on a timer, is driven by hand.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ExecutionLogViewTests : WorkflowUiTestContext
{
	[Fact]
	public void Lines_AreShownAsTextWithTheirLevelAndWriter()
	{
		Answer(Line(1, "<img src=x>"), Line(2, "charged", taskId: 4, stepName: "Charge", level: "Error", exception: "boom at Charge()"));

		IRenderedComponent<ExecutionLogView> cut = RenderLog();

		Assert.Equal("<img src=x>", cut.FindAll(".wf-log-message")[0].TextContent);
		Assert.Empty(cut.FindAll(".wf-log-entries img"));
		Assert.Equal(["Workflow", "Charge (task 4)"], cut.FindAll(".wf-log-source").Select(static source => source.TextContent));
		Assert.Contains("Error", cut.Find(".wf-log-entry--error .wf-log-meta").TextContent, StringComparison.Ordinal);
		Assert.Equal("boom at Charge()", cut.Find(".wf-log-exception").TextContent);
		Assert.Equal(("e-1", (long?)null, (int?)null, (string?)null), Assert.Single(ApiClient.LogReads));
	}

	[Fact]
	public void AStepsLog_AsksForItsTaskOnly()
	{
		Answer(Line(1, "charged", taskId: 4, stepName: "Charge"));

		IRenderedComponent<ExecutionLogView> cut = Render<ExecutionLogView>(parameters => parameters
			.Add(view => view.InstanceId, "i-1")
			.Add(view => view.ExecutionId, "e-1")
			.Add(view => view.TaskId, 4));

		Assert.Equal(4, Assert.Single(ApiClient.LogReads).TaskId);
		Assert.Empty(cut.FindAll(".wf-log-source"));
	}

	[Fact]
	public async Task ChoosingALevel_ReadsFromTheStartWithThatLevel()
	{
		Answer(Line(1, "started"));
		IRenderedComponent<ExecutionLogView> cut = RenderLog();

		await cut.Find("[data-testid=wf-log-level]").ClickAsync().ConfigureAwait(true);
		await cut.Find("[data-testid=wf-log-level-option-Warning]").ClickAsync().ConfigureAwait(true);

		Assert.Equal(("e-1", (long?)null, (int?)null, "Warning"), ApiClient.LogReads[^1]);
		Assert.Single(cut.FindAll(".wf-log-message"));
	}

	[Fact]
	public async Task Following_AddsOnlyWhatComesAfterTheLastLine()
	{
		Answer(Line(1, "one"), Line(2, "two"));
		IRenderedComponent<ExecutionLogView> cut = RenderLog(live: true);
		Answer(Line(3, "three"));

		await TickAsync().ConfigureAwait(true);

		Assert.Equal(["one", "two", "three"], cut.FindAll(".wf-log-message").Select(static message => message.TextContent));
		Assert.Equal(2, ApiClient.LogReads[^1].AfterSequence);
		Assert.Equal(["default:i-1"], LiveService.Following);
	}

	[Fact]
	public void AFollowedLog_AsksToBeToldOnATimerWhileTheStreamIsOpen()
	{
		Answer(Line(1, "one"));

		RenderLog(live: true);

		// The events stream announces no log line, so the log is not left to it.
		Assert.True(LiveService.OptionsOf("i-1")?.TimedWhileLive);
	}

	[Fact]
	public async Task OnceNothingMoreIsWritten_OneMoreReadIsMadeAndFollowingStops()
	{
		Answer(Line(1, "one"));
		IRenderedComponent<ExecutionLogView> cut = RenderLog(live: true);
		Answer(Line(2, "last"));
		cut.Render(parameters => parameters.Add(view => view.Live, false));
		Assert.Equal(["default:i-1"], LiveService.Following);

		// The look that was under way when the execution ended is not the one that follows the end: workers store lines
		// after the fact, so the next one is.
		await TickAsync().ConfigureAwait(true);
		Assert.Single(ApiClient.LogReads);
		Assert.Equal(["default:i-1"], LiveService.Following);

		await TickAsync().ConfigureAwait(true);

		Assert.Equal(2, cut.FindAll(".wf-log-message").Count);
		Assert.Equal(2, ApiClient.LogReads.Count);
		Assert.Empty(LiveService.Following);
	}

	[Fact]
	public async Task TurningFollowOff_StopsTheTicks()
	{
		Answer(Line(1, "one"));
		IRenderedComponent<ExecutionLogView> cut = RenderLog(live: true);

		Assert.Equal(["default:i-1"], LiveService.Following);
		Assert.Equal("true", cut.Find("[role=switch]").GetAttribute("aria-checked"));

		await cut.Find("[role=switch]").ClickAsync().ConfigureAwait(true);

		Assert.Empty(LiveService.Following);
	}

	[Fact]
	public void AFinishedExecution_IsNotFollowed()
	{
		Answer(Line(1, "one"));

		IRenderedComponent<ExecutionLogView> cut = RenderLog();

		Assert.Empty(LiveService.Following);
		Assert.Empty(cut.FindAll("[role=switch]"));
	}

	[Fact]
	public void AnEmptyLog_SaysSo()
	{
		IRenderedComponent<ExecutionLogView> cut = RenderLog();

		Assert.Contains("No log lines", cut.Markup, StringComparison.Ordinal);
		Assert.Contains("log capture turned off", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void AStoreThatKeepsNoLogs_IsSaidToKeepNoneAndIsNotFollowed()
	{
		ApiClient.GetWorkflowLogsResponse = Refusal(HttpStatusCode.NotImplemented);

		IRenderedComponent<ExecutionLogView> cut = RenderLog(live: true);

		Assert.Contains("Logs are not kept", cut.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain("Try again", cut.Markup, StringComparison.Ordinal);
		Assert.Empty(LiveService.Following);
	}

	[Fact]
	public void AFailedRead_OffersToTryAgain()
	{
		ApiClient.GetWorkflowLogsResponse = Refusal(HttpStatusCode.InternalServerError);
		IRenderedComponent<ExecutionLogView> cut = RenderLog();
		Assert.Contains("Could not load the log (500).", cut.Markup, StringComparison.Ordinal);
		Answer(Line(1, "one"));

		cut.FindAll("button").Single(static button => button.TextContent.Contains("Try again", StringComparison.Ordinal)).Click();

		cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".wf-log-message")));
	}

	[Fact]
	public void AFullPage_OffersTheRest()
	{
		ApiClient.GetWorkflowLogsResponse = FullPage(Line(1, "one"));
		IRenderedComponent<ExecutionLogView> cut = RenderLog();
		Answer(Line(2, "two"));

		cut.Find(".wf-log-more").Click();

		cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".wf-log-message").Count));
		Assert.Equal(1, ApiClient.LogReads[^1].AfterSequence);
		Assert.Empty(cut.FindAll(".wf-log-more"));
	}

	[Fact]
	public void AShortPage_IsReadOnFrom_SoALogThatEndsThereOffersNothingMore()
	{
		Serve(total: 3, pageLimit: 200);

		IRenderedComponent<ExecutionLogView> cut = RenderLog();

		Assert.Equal(3, cut.FindAll(".wf-log-message").Count);
		Assert.Equal([null, 3L], ApiClient.LogReads.Select(static read => read.AfterSequence));
		Assert.Empty(cut.FindAll(".wf-log-more"));
	}

	[Fact]
	public void SmallPages_AreReadUntilAPagesWorthIsShown_AndTheRestIsOffered()
	{
		Serve(total: 300, pageLimit: 50);

		IRenderedComponent<ExecutionLogView> cut = RenderLog();

		// Not the whole log: reading on stops at what one page would have shown.
		Assert.Equal(200, cut.FindAll(".wf-log-message").Count);
		Assert.Equal(4, ApiClient.LogReads.Count);

		cut.Find(".wf-log-more").Click();

		cut.WaitForAssertion(() => Assert.Equal(300, cut.FindAll(".wf-log-message").Count));
		Assert.Empty(cut.FindAll(".wf-log-more"));
		Assert.Equal(7, ApiClient.LogReads.Count);
	}

	[Fact]
	public void AReadOnThatFails_KeepsTheLinesAndTheOffer()
	{
		ApiClient.GetWorkflowLogsByCursor = after => after is null ? FullPage(Line(1, "one")) : Refusal(HttpStatusCode.InternalServerError);

		IRenderedComponent<ExecutionLogView> cut = RenderLog();

		Assert.Equal(2, ApiClient.LogReads.Count);
		Assert.Single(cut.FindAll(".wf-log-message"));
		Assert.Contains("Could not load the log (500).", cut.Markup, StringComparison.Ordinal);
		Assert.Single(cut.FindAll(".wf-log-more"));
	}

	[Fact]
	public async Task AnEarlierExecutionsLog_IsOffered()
	{
		IRenderedComponent<ExecutionLogView> cut = Render<ExecutionLogView>(parameters => parameters
			.Add(view => view.InstanceId, "i-1")
			.Add(view => view.ExecutionId, "e-2")
			.Add(view => view.Live, true)
			.Add(view => view.EarlierExecutionIds, ["e-1"]));
		Assert.Contains("listed under the earlier execution", cut.Markup, StringComparison.Ordinal);
		Answer(Line(1, "before the rewind"));

		await cut.Find("[data-testid=wf-log-execution]").ClickAsync().ConfigureAwait(true);
		await cut.Find("[data-testid=wf-log-execution-option-e-1]").ClickAsync().ConfigureAwait(true);

		Assert.Equal("e-1", ApiClient.LogReads[^1].ExecutionId);
		Assert.Equal("before the rewind", cut.Find(".wf-log-message").TextContent);
		Assert.Empty(LiveService.Following);
	}

	private IRenderedComponent<ExecutionLogView> RenderLog(bool live = false)
		=> Render<ExecutionLogView>(parameters => parameters
			.Add(view => view.InstanceId, "i-1")
			.Add(view => view.ExecutionId, "e-1")
			.Add(view => view.Live, live));

	// A look on a timer, as the live service asks for it.
	private async Task TickAsync() => await LiveService.NotifyAsync(WorkflowLiveRefreshReason.Poll).ConfigureAwait(true);

	private void Answer(params WorkflowLogEntryResponse[] lines)
		=> ApiClient.GetWorkflowLogsResponse = FakeWorkflowApiClient.Ok<IReadOnlyList<WorkflowLogEntryResponse>>(lines);

	// A log of this many lines behind an API that returns at most this many at a time: a page with lines names the next one.
	private void Serve(int total, int pageLimit)
		=> ApiClient.GetWorkflowLogsByCursor = after =>
		{
			int first = (int)(after ?? 0) + 1;
			WorkflowLogEntryResponse[] lines = [.. Enumerable.Range(first, Math.Max(0, Math.Min(pageLimit, total - first + 1))).Select(number => Line(number, $"line {number}"))];
			return lines.Length == 0 ? FakeWorkflowApiClient.Ok<IReadOnlyList<WorkflowLogEntryResponse>>(lines) : FullPage(lines);
		};

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Ownership transfers to the returned ApiResponse<T>.")]
	private static ApiResponse<IReadOnlyList<WorkflowLogEntryResponse>> FullPage(params WorkflowLogEntryResponse[] lines)
	{
		HttpResponseMessage message = new(HttpStatusCode.OK) { RequestMessage = new HttpRequestMessage() };
		message.Headers.Add("X-Next-Sequence", lines[^1].SequenceNumber.ToString(CultureInfo.InvariantCulture));

		return new(message, lines, new RefitSettings());
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Ownership transfers to the returned ApiResponse<T>.")]
	private static ApiResponse<IReadOnlyList<WorkflowLogEntryResponse>> Refusal(HttpStatusCode status)
		=> new(new HttpResponseMessage(status) { RequestMessage = new HttpRequestMessage() }, default!, new RefitSettings());

	private static WorkflowLogEntryResponse Line(
		long sequenceNumber,
		string message,
		int? taskId = null,
		string? stepName = null,
		string level = "Information",
		string? exception = null) => new()
		{
			SequenceNumber = sequenceNumber,
			Timestamp = new DateTimeOffset(2026, 1, 2, 3, 0, 0, TimeSpan.Zero),
			Level = level,
			Category = "Order",
			Message = message,
			ExceptionText = exception,
			TaskId = taskId,
			StepName = stepName,
		};
}
