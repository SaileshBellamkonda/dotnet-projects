// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.Dashboards.Ui.Components;

namespace GoldBull.Dashboards.Ui.Tests;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ChartWidgetTests : DashboardsUiTestContext
{
	private const string HOSTILE = "<img src=x onerror=alert(1)>";

	[Fact]
	[Trait("Case", "TC-VIEW-007")]
	public void Chart_ShouldHaveATextLabelAndATableOfItsValues()
	{
		IRenderedComponent<ChartWidget> cut = RenderChart(DashboardWidgetKinds.TIME_SERIES, Trend(("created", 3), ("failed", 1)));

		Assert.Contains("created, failed", cut.FindComponent<Lumeo.Chart>().Instance.AriaLabel, StringComparison.Ordinal);
		Assert.Equal(["time", "created", "failed"], cut.FindAll("table th[scope=col]").Select(static cell => cell.TextContent.Trim()));
		Assert.Equal(["3", "1"], cut.FindAll("table tbody td").Select(static cell => cell.TextContent.Trim()));
	}

	[Fact]
	[Trait("Case", "TC-VIEW-005")]
	public void Chart_ShouldUseTheVendoredScriptAndNoFormatter()
	{
		IRenderedComponent<ChartWidget> cut = RenderChart(DashboardWidgetKinds.BAR, Fixtures.ByStatus((HOSTILE, 1)));

		Lumeo.Chart chart = cut.FindComponent<Lumeo.Chart>().Instance;
		Assert.Equal("_content/GoldBull.Ui/vendor/echarts/echarts.min.js", chart.EChartsSource);
		Assert.DoesNotContain("formatter", chart.OptionJson, StringComparison.Ordinal);
		Assert.Equal(HOSTILE, Option(cut).GetProperty("xAxis").GetProperty("data")[0].GetString());
		Assert.Empty(cut.FindAll("img"));
	}

	[Fact]
	[Trait("Case", "TC-VIEW-013")]
	public void Chart_ShouldColourStatusesByWhatTheyMean()
	{
		IRenderedComponent<ChartWidget> cut = RenderChart(DashboardWidgetKinds.BAR, Fixtures.ByStatus(("Completed", 5), ("Failed", 2)));

		Assert.Equal(
			["var(--color-dash-status-success)", "var(--color-dash-status-failed)"],
			Option(cut).GetProperty("series")[0].GetProperty("data").EnumerateArray().Select(static point => point.GetProperty("itemStyle").GetProperty("color").GetString()));
	}

	[Fact]
	[Trait("Case", "TC-VIEW-013")]
	public void Chart_ShouldGiveLanesInOrderAndFoldTheRestIntoOther()
	{
		IRenderedComponent<ChartWidget> cut = RenderChart(DashboardWidgetKinds.TIME_SERIES, Split([.. Enumerable.Range(0, 10).Select(static index => $"name-{index}")]));

		Assert.Equal(
			[.. Enumerable.Range(0, 8).Select(static lane => $"var(--color-dash-lane-{lane})"), "var(--color-dash-other)"],
			Colours(cut));
		Assert.Equal("Other", Names(cut)[^1]);
		Assert.Equal(2, Option(cut).GetProperty("series")[8].GetProperty("data")[0].GetInt64());
	}

	[Fact]
	[Trait("Case", "TC-VIEW-006")]
	public void Chart_ShouldDropARemovedSeriesAndKeepTheColoursOfTheOthers()
	{
		IRenderedComponent<ChartWidget> cut = RenderChart(DashboardWidgetKinds.TIME_SERIES, Split("alpha", "beta", "gamma"));

		cut.Render(parameters => parameters.Add(chart => chart.Result, Split("alpha", "gamma")));

		Assert.Equal(["alpha", "gamma"], Names(cut));
		Assert.Equal(["var(--color-dash-lane-0)", "var(--color-dash-lane-2)"], Colours(cut));
		Assert.True(Option(cut).GetProperty("legend").GetProperty("show").GetBoolean());
	}

	[Theory]
	[Trait("Case", "TC-VIEW-016")]
	[InlineData(DashboardWidgetKinds.TIME_SERIES)]
	[InlineData(DashboardWidgetKinds.BAR)]
	public void Chart_ShouldDrawTheValuesAsTheyAre(string kind)
	{
		IRenderedComponent<ChartWidget> cut = RenderChart(kind, Split("alpha", "beta"));

		Assert.All(Option(cut).GetProperty("series").EnumerateArray(), static series =>
		{
			Assert.False(series.GetProperty("smooth").GetBoolean());
			Assert.True(series.GetProperty("showSymbol").GetBoolean());
			Assert.True(series.GetProperty("symbolSize").GetInt32() >= 4);
		});
	}

	private static DataResult Trend(params (string Measure, long Value)[] measures) => Fixtures.Result(
		[Fixtures.Time("time"), .. measures.Select(static measure => Fixtures.Measure(measure.Measure))],
		[Fixtures.At(9), .. measures.Select(static measure => Fixtures.Count(measure.Value))]);

	private static DataResult Split(params string[] names) => Fixtures.Result(
		[Fixtures.Time("time"), Fixtures.Dimension("name"), Fixtures.Measure("count")],
		[.. names.Select(static name => (IReadOnlyList<DataValue>)[Fixtures.At(9), Fixtures.Text(name), Fixtures.Count(1)])]);

	private static JsonElement Option(IRenderedComponent<ChartWidget> cut) => JsonElement.Parse(cut.FindComponent<Lumeo.Chart>().Instance.OptionJson!);

	private static string[] Names(IRenderedComponent<ChartWidget> cut)
		=> [.. Option(cut).GetProperty("series").EnumerateArray().Select(static series => series.GetProperty("name").GetString()!)];

	private static string[] Colours(IRenderedComponent<ChartWidget> cut)
		=> [.. Option(cut).GetProperty("color").EnumerateArray().Select(static colour => colour.GetString()!)];

	private IRenderedComponent<ChartWidget> RenderChart(string kind, DataResult result) => Render<ChartWidget>(parameters => parameters
		.Add(chart => chart.Widget, Fixtures.Widget("c", kind))
		.Add(chart => chart.Result, result));
}
