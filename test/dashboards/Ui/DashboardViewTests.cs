// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Dashboards.Ui.Pages;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;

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
	[Trait("Case", "TC-VIEW-018")]
	public void View_ShouldHaveItsHeadingBeforeTheDashboardArrives()
	{
		Catalog.Gate = new TaskCompletionSource();

		IRenderedComponent<DashboardView> cut = Open();

		Assert.Equal("Dashboard", cut.Find("h1").TextContent.Trim());
		Catalog.Gate.SetResult();
		cut.WaitForAssertion(() => Assert.Equal(Catalog.Definition.Title, cut.Find("h1").TextContent.Trim()));
	}

	[Fact]
	[Trait("Case", "TC-VIEW-021")]
	[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The renderer is disposed by the statement under test.")]
	public async Task View_ShouldDisposeAfterItsScopeHasClosed()
	{
		// What the end of a prerendering request does: the scope closes before the renderer lets go of the page.
		ServiceCollection services = new();
		services.AddSingleton<IDashboardCatalog>(Catalog);
		services.AddSingleton<TimeProvider>(Clock);
		services.AddSingleton<IJSRuntime>(JSInterop.JSRuntime);
		services.AddDashboardsUi();
		using ServiceProvider provider = services.BuildServiceProvider();
		AsyncServiceScope scope = provider.CreateAsyncScope();
		HtmlRenderer renderer = new(scope.ServiceProvider, NullLoggerFactory.Instance);
		await renderer.Dispatcher.InvokeAsync(() => renderer.RenderComponentAsync<DashboardView>(
			ParameterView.FromDictionary(new Dictionary<string, object?>(StringComparer.Ordinal) { [nameof(DashboardView.Id)] = FakeDashboardCatalog.Id }))).ConfigureAwait(true);
		await scope.DisposeAsync().ConfigureAwait(true);

		Exception? failure = await Record.ExceptionAsync(async () => await renderer.DisposeAsync().ConfigureAwait(true)).ConfigureAwait(true);

		Assert.Null(failure);
	}

	[Theory]
	[Trait("Case", "TC-VIEW-017")]
	[InlineData("P3D", "Last 3 days")]
	[InlineData("P1D", "Last day")]
	[InlineData("PT6H", "Last 6 hours")]
	[InlineData("PT90M", "Last 90 minutes")]
	public void View_ShouldNameAnyTimeRangeInWords(string range, string name)
	{
		Catalog.Definition = Fixtures.Definition() with { TimeRange = new() { Last = range } };

		IRenderedComponent<DashboardView> cut = Open();

		cut.WaitForAssertion(() => Assert.Contains(cut.FindAll("option"), option => option.GetAttribute("value") == range && option.TextContent == name));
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
