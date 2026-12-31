// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Dashboards.Ui.Pages;

namespace GoldBull.Dashboards.Ui.Tests;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DashboardViewTests : DashboardsUiTestContext
{
	[Fact]
	[Trait("Case", "TC-VIEW-010")]
	public void View_ShouldPlaceWidgetsInArrayOrderWithTheirSizes()
	{
		IRenderedComponent<DashboardView> cut = Open(
			Fixtures.Widget("b", DashboardWidgetKinds.Table, width: 4),
			Fixtures.Widget("a", DashboardWidgetKinds.Stat, width: 8));

		cut.WaitForAssertion(() =>
		{
			Assert.Equal(["Title b", "Title a"], cut.FindAll(".dash-cell h2.dash-widget-title").Select(static heading => heading.TextContent));
			Assert.Equal(["dash-cell dash-w-4 dash-h-medium", "dash-cell dash-w-8 dash-h-medium"], cut.FindAll(".dash-cell").Select(static cell => cell.ClassName));
		});
	}

	[Fact]
	[Trait("Case", "TC-VIEW-014")]
	public void View_ShouldKeepAnUnknownKindAsAPlaceholder()
	{
		IRenderedComponent<DashboardView> cut = Open(Fixtures.Widget("x", "gauge"));

		cut.WaitForAssertion(() => Assert.Contains("cannot show this kind", cut.Find(".dash-cell").TextContent, StringComparison.Ordinal));
		Assert.Empty(Source.Queries);
	}

	[Fact]
	[Trait("Case", "TC-VIEW-014")]
	public void View_ShouldSayThatANewerFormatIsReadOnly()
	{
		Catalog.IsReadOnly = true;

		IRenderedComponent<DashboardView> cut = Open();

		cut.WaitForAssertion(() => Assert.Contains("newer version", cut.Markup, StringComparison.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-VIEW-002")]
	public void View_ShouldSayThatADashboardIsNotFound()
	{
		Catalog.Status = DashboardStatus.NotFound;

		IRenderedComponent<DashboardView> cut = Open();

		cut.WaitForAssertion(() => Assert.Contains("Not found", cut.Markup, StringComparison.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-VIEW-004")]
	public void View_ShouldSayThatADataSourceIsNotAvailable()
	{
		DashboardWidget widget = Fixtures.Widget("m", DashboardWidgetKinds.Table) with { Data = new DashboardWidgetData { Source = "elsewhere", Dataset = "list" } };

		IRenderedComponent<DashboardView> cut = Open(widget);

		cut.WaitForAssertion(() => Assert.Contains("data source is not available", cut.Find(".dash-cell").TextContent, StringComparison.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-VIEW-011")]
	public void View_ShouldLinkRowsToTheirAddress()
	{
		Source.Handler = static _ => DataResult.Success(
			[Fixtures.Dimension("name")],
			[new DataRow([Fixtures.Text("order-7")], "workflow/instances/order-7")],
			Fixtures.Now);

		IRenderedComponent<DashboardView> cut = Open(Fixtures.Widget("t", DashboardWidgetKinds.Table, "list"));

		cut.WaitForAssertion(() => Assert.Contains(cut.FindAll("a"), static link => link.GetAttribute("href") == "workflow/instances/order-7" && link.TextContent == "order-7"));
	}
}
