// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Dashboards.Ui.Components;
using GoldBull.Dashboards.Ui.Pages;
using GoldBull.Ui.Components;

namespace GoldBull.Dashboards.Ui.Tests;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BasicWidgetTests : DashboardsUiTestContext
{
	private const string HOSTILE = "<img src=x onerror=alert(1)>";

	[Fact]
	[Trait("Case", "TC-VIEW-005")]
	public void Stat_ShouldAddUpTheCountsOfItsRows()
	{
		IRenderedComponent<StatWidget> cut = RenderStat(Fixtures.ByStatus(("Running", 1200), ("Failed", 34)));

		Assert.Equal("1,234", cut.FindComponent<StatTile>().Instance.Value);
	}

	[Fact]
	[Trait("Case", "TC-VIEW-002")]
	public void Stat_ShouldShowZeroWhereNothingWasCounted()
	{
		Source.Handler = static _ => Fixtures.ByStatus();

		IRenderedComponent<DashboardView> cut = Open(Fixtures.Widget("s", DashboardWidgetKinds.STAT));

		cut.WaitForAssertion(() => Assert.Equal("0", cut.FindComponent<StatTile>().Instance.Value));
	}

	[Fact]
	[Trait("Case", "TC-VIEW-005")]
	public void Table_ShouldShowCellsAndTitlesAsText()
	{
		DataResult result = Fixtures.Result([Fixtures.Dimension(HOSTILE)], [Fixtures.Text(HOSTILE)]);

		IRenderedComponent<TableWidget> cut = Render<TableWidget>(parameters => parameters
			.Add(table => table.Widget, Fixtures.Widget("t", DashboardWidgetKinds.TABLE) with { Title = HOSTILE })
			.Add(table => table.Result, result));

		Assert.Empty(cut.FindAll("img"));
		Assert.Contains(cut.FindAll("td"), static cell => cell.TextContent.Contains(HOSTILE, StringComparison.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-VIEW-005")]
	public void Table_ShouldSayThatRowsWereLeftOut()
	{
		DataResult result = DataResult.Success([Fixtures.Dimension("name")], [new DataRow([Fixtures.Text("a")])], Fixtures.Now, isTruncated: true);

		IRenderedComponent<TableWidget> cut = Render<TableWidget>(parameters => parameters
			.Add(table => table.Widget, Fixtures.Widget("t", DashboardWidgetKinds.TABLE))
			.Add(table => table.Result, result));

		Assert.Contains("first 1 rows", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-VIEW-005")]
	public void Text_ShouldShowMarkupAsText()
	{
		IRenderedComponent<TextWidget> cut = Render<TextWidget>(parameters => parameters.Add(text => text.Widget, Fixtures.Text("n", "Note", HOSTILE)));

		Assert.Empty(cut.FindAll("img"));
		Assert.Equal(HOSTILE, cut.Find(".dash-text").TextContent);
	}

	private IRenderedComponent<StatWidget> RenderStat(DataResult result) => Render<StatWidget>(parameters => parameters
		.Add(stat => stat.Widget, Fixtures.Widget("s", DashboardWidgetKinds.STAT))
		.Add(stat => stat.Result, result));
}
