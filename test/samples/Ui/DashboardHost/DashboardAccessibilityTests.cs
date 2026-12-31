// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.DashboardHost.Selenium;

/// <summary>What axe finds on the dashboard pages, in light and in dark.</summary>
[Collection(nameof(DashboardHostCollection))]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test classes are public.")]
public sealed class DashboardAccessibilityTests
{
	[Theory]
	[InlineData("light")]
	[InlineData("dark")]
	public async Task TheListViewEditAndShare_HaveNoViolation(string scheme)
	{
		await using DashboardHostApp app = DashboardHostApp.Start(UiRenderMode.Server);
		using DashboardBrowser browser = new(app.BaseAddress);
		browser.PreferColourScheme(scheme);

		await browser.OpenAsync("dashboards");
		browser.ClickUntil(By.CssSelector("[data-testid=dash-list-templates] button"), () => browser.Path != "/dashboards", "the dashboard from the template");
		browser.WaitUntil(() => browser.Count(By.CssSelector(".dash-chart [_echarts_instance_]")) == 2, "both charts");
		string view = browser.Path.TrimStart('/');
		Assert.Equal(scheme == "dark", browser.Script("return document.documentElement.classList.contains('dark');"));

		// The values of a chart as a table are part of the page too.
		browser.Script("document.querySelectorAll('details').forEach(d => d.open = true);");
		browser.AssertNoViolations();

		browser.ClickUntil(By.CssSelector("button[aria-label='Share Order overview']"), () => browser.IsShown(By.CssSelector("[data-testid=dash-share-role]")), "the share dialog");
		browser.AssertNoViolations();

		await browser.OpenAsync("dashboards");
		browser.WaitFor(By.CssSelector("table"));
		browser.AssertNoViolations();

		await browser.OpenAsync($"{view}/edit");
		browser.ClickUntil(By.CssSelector("[data-testid=configure-total]"), () => browser.IsShown(By.CssSelector("[data-testid=dash-editor-cancel]")), "the editor");
		browser.AssertNoViolations();
	}
}
