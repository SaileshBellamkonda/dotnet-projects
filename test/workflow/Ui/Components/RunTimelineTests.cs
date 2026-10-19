// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Components;

/// <summary>Covers <see cref="RunTimeline"/>: which bar each step gets, how long it is and what it says.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RunTimelineTests : WorkflowUiTestContext
{
	[Fact]
	public void Bars_MatchWhenEachStepStartedAndFinished()
	{
		// The rows of the fixture are one second apart: Reserve takes seconds 2 to 4, Charge seconds 5 to 7.
		IRenderedComponent<RunTimeline> cut = Render<RunTimeline>(parameters => parameters
			.Add(timeline => timeline.Graph, RunGraphBuilder.Build(RunGraphFixtures.Sequential)));

		Assert.Equal(
			["left:0%;width:40%", "left:60%;width:40%"],
			cut.FindAll(".ui-gantt-bar").Select(bar => bar.GetAttribute("style")));
		Assert.Equal(
			["Reserve: starts at +0 ms, lasts 2 s, completed", "Charge: starts at +3 s, lasts 2 s, completed"],
			cut.FindAll(".ui-gantt-row .ui-visually-hidden").Select(text => text.TextContent));
	}

	[Fact]
	public void AStepStillRunning_IsShownOpen()
	{
		IReadOnlyList<WorkflowHistoryEventResponse> history = RunGraphFixtures.History(
			RunGraphFixtures.Turn(),
			RunGraphFixtures.Started("{}"),
			RunGraphFixtures.Step(0, "Poll"));

		IRenderedComponent<RunTimeline> cut = Render<RunTimeline>(parameters => parameters
			.Add(timeline => timeline.Graph, RunGraphBuilder.Build(history, "Running")));

		Assert.Contains("ui-gantt-bar--open", Assert.Single(cut.FindAll(".ui-gantt-bar")).ClassList);
		Assert.Contains("not finished", cut.Find(".ui-gantt-row .ui-visually-hidden").TextContent, StringComparison.Ordinal);
	}

	[Fact]
	public void AnEndedRun_HasNoOpenBar()
	{
		IRenderedComponent<RunTimeline> cut = Render<RunTimeline>(parameters => parameters
			.Add(timeline => timeline.Graph, RunGraphBuilder.Build(RunGraphFixtures.ContinueAsNew, "ContinuedAsNew")));

		Assert.Equal(2, cut.FindAll(".ui-gantt-bar").Count);
		Assert.Empty(cut.FindAll(".ui-gantt-bar--open"));
		Assert.Contains("Poll: starts at +1 s, lasts 0 ms, not recorded", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void SelectingABar_ReportsTheStep()
	{
		long? selected = null;
		IRenderedComponent<RunTimeline> cut = Render<RunTimeline>(parameters => parameters
			.Add(timeline => timeline.Graph, RunGraphBuilder.Build(RunGraphFixtures.Sequential))
			.Add(timeline => timeline.SelectedNodeIdChanged, (long? id) => selected = id));

		cut.FindAll("button.ui-gantt-row")[1].Click();
		cut.Render(parameters => parameters.Add(timeline => timeline.SelectedNodeId, selected));

		Assert.Equal(5, selected);
		Assert.Equal(["false", "true"], cut.FindAll("button.ui-gantt-row").Select(row => row.GetAttribute("aria-pressed")));
	}
}
