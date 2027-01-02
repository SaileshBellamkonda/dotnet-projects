// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.DataSources;

namespace GoldBull.Dashboards.Ui.Tests;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SeriesColourTests
{
	[Theory]
	[InlineData("Completed", "success")]
	[InlineData("Succeeded", "success")]
	[InlineData("Failed", "failed")]
	[InlineData("Terminated", "warning")]
	[InlineData("Canceled", "warning")]
	[InlineData("Cancelled", "warning")]
	[InlineData("Suspended", "warning")]
	[InlineData("TimedOut", "warning")]
	[InlineData("Running", "running")]
	[InlineData("Pending", "pending")]
	public void Status_ShouldTakeItsStatusColour(string name, string colour)
		=> Assert.Equal($"var(--color-dash-status-{colour})", ChartColours.OfStatus(name));

	[Fact]
	public void OtherNames_ShouldHaveNoStatusColour() => Assert.Null(ChartColours.OfStatus("orders"));

	[Fact]
	public void SeriesBeyondTheLanes_ShouldBeSummedAndAFreedLaneTakenAgain()
	{
		ChartColours colours = new();
		int lanes = GoldBull.Ui.UiChartLanes.Count;
		List<ChartSeries> series = [.. Enumerable.Range(0, lanes).Select(static number => new ChartSeries($"s{number}", [1, 1, null]))];
		series.Add(new ChartSeries("more", [2, null, null]));
		series.Add(new ChartSeries("most", [3, 4, null]));

		(IReadOnlyList<ChartSeries> drawn, IReadOnlyList<string> first) = colours.Assign(series);
		(_, IReadOnlyList<string> again) = colours.Assign([series[1], new ChartSeries("new", [1])]);

		Assert.Equal(lanes + 1, drawn.Count);
		Assert.Equal(ChartColours.OTHER_NAME, drawn[^1].Name);
		Assert.Equal([5, 4, null], drawn[^1].Values);
		Assert.Equal("var(--color-dash-other)", first[^1]);
		Assert.Equal([first[1], first[0]], again);
	}

	[Fact]
	public void Cells_ShouldReadAsTheirType()
	{
		DataValue[] values =
		[
			DataValue.FromText("a"),
			DataValue.FromInteger(1200),
			DataValue.FromNumber(0.5),
			DataValue.FromBoolean(true),
			DataValue.FromBoolean(false),
			DataValue.FromInstant(new DateTimeOffset(2026, 3, 1, 10, 0, 0, TimeSpan.Zero)),
			DataValue.FromDuration(TimeSpan.FromSeconds(90)),
			DataValue.Empty,
		];

		Assert.Equal(["a", "1,200", "0.5", "Yes", "No", "2026-03-01 10:00:00Z", "00:01:30", string.Empty], values.Select(CellText.Of));
	}
}
