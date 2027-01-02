// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Dashboards.Ui.Components;
using GoldBull.Dashboards.Ui.Pages;

namespace GoldBull.Dashboards.Ui.Tests;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WidgetStateTests : DashboardsUiTestContext
{
	[Theory]
	[Trait("Case", "TC-VIEW-002")]
	[InlineData(DataStatus.Forbidden, "Access denied", false)]
	[InlineData(DataStatus.NotFound, "Not found", false)]
	[InlineData(DataStatus.Unavailable, "Feature not available", false)]
	[InlineData(DataStatus.SignInRequired, "Sign in again", false)]
	[InlineData(DataStatus.Throttled, "Too many requests", true)]
	[InlineData(DataStatus.Failed, "Something went wrong", true)]
	public void Frame_ShouldShowTheStateOfARefusedOrFailedRead(DataStatus status, string heading, bool retry)
	{
		int retries = 0;

		IRenderedComponent<WidgetFrame> cut = RenderFrame(DataResult.Failure(status, Fixtures.Now), () => retries++);

		Assert.Contains(heading, cut.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain("the content", cut.Markup, StringComparison.Ordinal);
		Assert.Equal(retry, cut.FindAll("[data-testid=ui-state-retry]").Count == 1);

		if (retry)
		{
			cut.Find("[data-testid=ui-state-retry]").Click();
			Assert.Equal(1, retries);
		}
	}

	[Fact]
	[Trait("Case", "TC-VIEW-002")]
	public void Frame_ShouldShowLoadingThenEmptyThenTheContent()
	{
		IRenderedComponent<WidgetFrame> cut = RenderFrame(result: null);
		Assert.Contains("Loading", cut.Markup, StringComparison.Ordinal);

		cut.Render(parameters => parameters.Add(frame => frame.Result, Fixtures.ByStatus()));
		Assert.Contains("Nothing here yet", cut.Markup, StringComparison.Ordinal);

		cut.Render(parameters => parameters.Add(frame => frame.Result, Fixtures.ByStatus(("Running", 1))));
		Assert.Contains("the content", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-VIEW-003")]
	public void View_ShouldShowNoEarlierRowsAfterARefusedRead()
	{
		Source.Handler = static _ => Fixtures.Result([Fixtures.Dimension("name")], [Fixtures.Text("secret-order")]);
		IRenderedComponent<DashboardView> cut = Open(Fixtures.Widget("t", DashboardWidgetKinds.TABLE, "list"));
		cut.WaitForAssertion(() => Assert.Contains("secret-order", cut.Markup, StringComparison.Ordinal));
		Source.Handler = static _ => DataResult.Failure(DataStatus.Forbidden, Fixtures.Now);

		cut.Find("[data-testid=dash-refresh-now]").Click();

		cut.WaitForAssertion(() => Assert.Contains("Access denied", cut.Markup, StringComparison.Ordinal));
		Assert.DoesNotContain("secret-order", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-VIEW-002")]
	public void View_ShouldShowTheStateOfARefusedCatalog()
	{
		Source.CatalogStatus = DataStatus.Forbidden;

		IRenderedComponent<DashboardView> cut = Open(Fixtures.Widget("t", DashboardWidgetKinds.TABLE, "list"));

		cut.WaitForAssertion(() => Assert.Contains("Access denied", cut.Markup, StringComparison.Ordinal));
		Assert.Empty(Source.Queries);
	}

	[Theory]
	[Trait("Case", "TC-VIEW-020")]
	[InlineData(DashboardWidgetKinds.TABLE, true)]
	[InlineData(DashboardWidgetKinds.BAR, true)]
	[InlineData(DashboardWidgetKinds.TEXT, true)]
	[InlineData(DashboardWidgetKinds.STAT, false)]
	public void Frame_ShouldLetTheKeyboardScrollItsBody(string kind, bool focusable)
	{
		IRenderedComponent<WidgetFrame> cut = Render<WidgetFrame>(parameters => parameters.Add(frame => frame.Widget, Fixtures.Widget("w", kind)));

		AngleSharp.Dom.IElement body = cut.Find(".dash-widget-body");

		Assert.Equal(focusable ? "0" : null, body.GetAttribute("tabindex"));
		Assert.Equal(focusable ? cut.Find("h2").Id : null, body.GetAttribute("aria-labelledby"));
		Assert.Equal(focusable ? "group" : null, body.GetAttribute("role"));
	}

	private IRenderedComponent<WidgetFrame> RenderFrame(DataResult? result, Action? retry = null) => Render<WidgetFrame>(parameters => parameters
		.Add(frame => frame.Widget, Fixtures.Widget("w", DashboardWidgetKinds.TABLE))
		.Add(frame => frame.Result, result)
		.Add(frame => frame.OnRetry, retry ?? (static () => { }))
		.Add(frame => frame.ChildContent, static _ => "the content"));
}
