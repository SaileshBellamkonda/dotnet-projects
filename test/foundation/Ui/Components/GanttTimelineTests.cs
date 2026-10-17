// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Components;

/// <summary>
/// Covers <see cref="GanttTimeline"/>: where its bars start, how long they are and what they say.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GanttTimelineTests : KitTestContext
{
	[Fact]
	public void Bars_MatchTheirStartAndLength()
	{
		IRenderedComponent<GanttTimeline> timeline = Render<GanttTimeline>(parameters => parameters.Add(component => component.Items, Items()));

		Assert.Equal(
			["left:0%;width:20%", "left:20%;width:60%", "left:40%;width:60%"],
			timeline.FindAll(".ui-gantt-bar").Select(bar => bar.GetAttribute("style")));
		Assert.Equal([false, false, true], timeline.FindAll(".ui-gantt-bar").Select(bar => bar.ClassList.Contains("ui-gantt-bar--open")));
	}

	[Fact]
	public void EveryRow_HasATextAlternative()
	{
		IRenderedComponent<GanttTimeline> timeline = Render<GanttTimeline>(parameters => parameters.Add(component => component.Items, Items()));

		Assert.Equal(
			[
				"Prepare: starts at +0 ms, lasts 2 s",
				"Deploy: starts at +2 s, lasts 6 s, Failed",
				"Watch: starts at +4 s, running for 6 s, not finished",
			],
			timeline.FindAll(".ui-gantt-row .ui-visually-hidden").Select(text => text.TextContent));
		Assert.Empty(timeline.FindAll("button"));
	}

	[Fact]
	public void SelectingARow_ReportsItsId()
	{
		string? selected = null;
		IRenderedComponent<GanttTimeline> timeline = Render<GanttTimeline>(parameters => parameters
			.Add(component => component.Items, Items())
			.Add(component => component.SelectedIdChanged, (string value) => selected = value));

		timeline.FindAll("button.ui-gantt-row")[1].Click();
		timeline.Render(parameters => parameters.Add(component => component.SelectedId, selected));

		Assert.Equal("deploy", selected);
		Assert.Equal(["false", "true", "false"], timeline.FindAll("button.ui-gantt-row").Select(row => row.GetAttribute("aria-pressed")));
		Assert.Equal("Deploy: starts at +2 s, lasts 6 s, Failed", timeline.FindAll("button.ui-gantt-row")[1].GetAttribute("aria-label"));
	}

	[Fact]
	public void Lanes_WrapAroundTheLaneCount()
	{
		IReadOnlyList<GanttItem> items = [new("a", "A", Clock.GetUtcNow()) { Lane = UiChartLanes.Count + 1 }];

		IRenderedComponent<GanttTimeline> timeline = Render<GanttTimeline>(parameters => parameters.Add(component => component.Items, items));

		Assert.Contains("ui-gantt-bar--lane-1", timeline.Find(".ui-gantt-bar").ClassList);
	}

	[Fact]
	public void Bars_TakeTheColourOfTheirTone()
	{
		IRenderedComponent<GanttTimeline> timeline = Render<GanttTimeline>(parameters => parameters.Add(component => component.Items, Items()));

		Assert.Equal(
			[true, false, true],
			timeline.FindAll(".ui-gantt-bar").Select(bar => bar.ClassList.Contains("ui-gantt-bar--primary")));
		Assert.Contains("ui-gantt-bar--error", timeline.FindAll(".ui-gantt-bar")[1].ClassList);
	}

	[Fact]
	public void NoItems_ShowsTheEmptyState()
	{
		IRenderedComponent<GanttTimeline> timeline = Render<GanttTimeline>();

		Assert.Contains("There is no timing to show.", timeline.Markup, StringComparison.Ordinal);
	}

	// Ten seconds up to the "now" of the clock: two finished bars and one still running.
	private IReadOnlyList<GanttItem> Items()
	{
		DateTimeOffset start = Clock.GetUtcNow() - TimeSpan.FromSeconds(10);

		return
		[
			new("prepare", "Prepare", start, start.AddSeconds(2)),
			new("deploy", "Deploy", start.AddSeconds(2), start.AddSeconds(8)) { Tone = UiTone.Error, Detail = "Failed" },
			new("watch", "Watch", start.AddSeconds(4)),
		];
	}
}
