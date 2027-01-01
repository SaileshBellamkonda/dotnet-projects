// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.DashboardHost.Selenium;

/// <summary>What a user does with dashboards, in a real browser and in both render modes.</summary>
[Collection(nameof(DashboardHostCollection))]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test classes are public.")]
public sealed class DashboardJourneyTests
{
	private static readonly By _useTemplate = By.CssSelector("[data-testid=dash-list-templates] button");
	private static readonly By _charts = By.CssSelector(".dash-chart [_echarts_instance_]");

	public static TheoryData<UiRenderMode> Modes => new(UiRenderMode.Server, UiRenderMode.WebAssembly);

	[Theory]
	[MemberData(nameof(Modes))]
	public async Task ATemplate_BecomesADashboardThatShowsItsValues(UiRenderMode renderMode)
	{
		await using DashboardHostApp app = DashboardHostApp.Start(renderMode);
		using DashboardBrowser browser = new(app.BaseAddress);

		await CreateFromTemplateAsync(browser);
		string path = browser.Path;

		// The focus is where a screen reader starts the new page.
		browser.WaitUntil(() => browser.Focused.StartsWith("H1 ", StringComparison.Ordinal), $"the focus on the heading, not on {browser.Focused}");
		Assert.Contains("SO-1000", browser.MainText, StringComparison.Ordinal);
		// Markup in a value is text.
		Assert.Contains("<b>Markup</b> & Sons", browser.MainText, StringComparison.Ordinal);
		Assert.Equal("Last 3 days", browser.Script("return document.querySelector('[data-testid=dash-range]').selectedOptions[0].text;"));
		// Every series of the trend is drawn as it is: straight lines, with a mark on each value.
		Assert.Equal("4 false true", Trend(browser));

		// On a desktop the two narrow widgets of the template share a row.
		Assert.Equal(Top(browser, 0), Top(browser, 1));

		browser.Reload();
		browser.WaitUntil(() => browser.Count(_charts) == 2, "the charts after a reload");
		Assert.Equal(path, browser.Path);
		Assert.Empty(browser.TakeConsoleErrors());
	}

	[Theory]
	[MemberData(nameof(Modes))]
	public async Task APhone_ShowsOneWidgetPerRowWithoutScrollingSideways(UiRenderMode renderMode)
	{
		await using DashboardHostApp app = DashboardHostApp.Start(renderMode);
		using DashboardBrowser browser = new(app.BaseAddress);
		browser.Resize(375, 800);

		await CreateFromTemplateAsync(browser);

		browser.WaitUntil(() => PageWidth(browser) <= 375, "no sideways scroll on the view page");
		Assert.True(Top(browser, 0) < Top(browser, 1));

		string edit = $"{browser.Path.TrimStart('/')}/edit";
		await browser.OpenAsync(edit);
		browser.WaitFor(By.CssSelector("[data-testid=dash-add-widget]"));
		Assert.True(PageWidth(browser) <= 375, $"The edit page is {PageWidth(browser)} wide.");
		Assert.Empty(browser.TakeConsoleErrors());
	}

	[Theory]
	[MemberData(nameof(Modes))]
	public async Task TheKeyboardAlone_EditsAndSaves(UiRenderMode renderMode)
	{
		await using DashboardHostApp app = DashboardHostApp.Start(renderMode);
		using DashboardBrowser browser = new(app.BaseAddress);
		await CreateFromTemplateAsync(browser);
		string view = browser.Path;

		await browser.OpenAsync($"{view.TrimStart('/')}/edit");
		browser.WaitFor(By.CssSelector("[data-testid=dash-add-widget]"));
		By later = By.CssSelector("[data-testid=later-total]");
		// The page is interactive once the move answers.
		browser.ClickUntil(later, () => browser.MainText.Contains("Unsaved changes", StringComparison.Ordinal), "a first move");
		browser.WaitUntil(() => browser.Focused == "BUTTON Move Orders later", $"the focus to stay with the move, not on {browser.Focused}");
		browser.Press(Keys.Enter);
		browser.WaitUntil(() => browser.MainText.Contains("position 3 of 4", StringComparison.Ordinal) || Announced(browser).Contains("position 3 of 4", StringComparison.Ordinal), "the second move");

		browser.TabTo(By.CssSelector("[data-testid=configure-total]"));
		browser.Press(Keys.Enter);
		browser.WaitUntil(() => browser.Focused.StartsWith("SECTION ", StringComparison.Ordinal), $"the focus in the editor, not on {browser.Focused}");
		browser.TabTo(By.CssSelector("[data-testid=dash-editor-cancel]"));
		browser.Press(Keys.Enter);
		browser.WaitUntil(() => browser.Focused == "BUTTON Configure Orders", $"the focus back on the widget, not on {browser.Focused}");

		// Back to the start of the page, then forward to Save.
		browser.Script("document.querySelector('h1').focus();");
		browser.TabTo(By.CssSelector("[data-testid=dash-save]"));
		browser.Press(Keys.Enter);
		browser.WaitUntil(() => browser.Path == view, "the view after the save");
		browser.WaitUntil(() => browser.Focused.StartsWith("H1 ", StringComparison.Ordinal), $"the focus on the heading, not on {browser.Focused}");

		browser.Reload();
		browser.WaitUntil(() => browser.Count(By.CssSelector(".dash-widget-title")) == 4, "the saved dashboard");
		Assert.Equal(
			["By status", "Orders per hour", "Orders", "Latest orders"],
			[.. ((IEnumerable<object>)browser.Script("return [...document.querySelectorAll('.dash-widget-title')].map(e => e.textContent);")!).Cast<string>()]);
		Assert.Empty(browser.TakeConsoleErrors());
	}

	[Theory]
	[MemberData(nameof(Modes))]
	public async Task ASecondSaveFromAnotherTab_IsRefusedAndKeptAsACopy(UiRenderMode renderMode)
	{
		await using DashboardHostApp app = DashboardHostApp.Start(renderMode);
		using DashboardBrowser browser = new(app.BaseAddress);
		await CreateFromTemplateAsync(browser);
		string view = browser.Path;
		string edit = $"{view.TrimStart('/')}/edit";

		string first = browser.CurrentTab;
		await browser.OpenAsync(edit);
		Rename(browser, "First tab");

		browser.NewTab();
		await browser.OpenAsync(edit);
		Rename(browser, "Second tab");
		browser.ClickUntil(By.CssSelector("[data-testid=dash-save]"), () => browser.Path == view, "the save of the second tab");

		browser.SwitchTo(first);
		By copy = By.CssSelector("[data-testid=dash-save-copy]");
		browser.ClickUntil(By.CssSelector("[data-testid=dash-save]"), () => browser.IsShown(copy), "the conflict");
		Assert.Contains("Nothing was overwritten", browser.MainText, StringComparison.Ordinal);

		browser.ClickUntil(copy, () => browser.Path != $"{view}/edit", "the copy");
		browser.WaitUntil(() => browser.MainText.Contains("First tab", StringComparison.Ordinal), "the copy of the first tab's work");
		await browser.OpenAsync(view.TrimStart('/'));
		browser.WaitForHeading("Second tab");
	}

	[Theory]
	[MemberData(nameof(Modes))]
	public async Task UnsavedChanges_AreAskedAboutBeforeLeaving(UiRenderMode renderMode)
	{
		await using DashboardHostApp app = DashboardHostApp.Start(renderMode);
		using DashboardBrowser browser = new(app.BaseAddress);
		await CreateFromTemplateAsync(browser);
		string edit = $"{browser.Path.TrimStart('/')}/edit";
		await browser.OpenAsync(edit);
		Rename(browser, "Not saved");

		By home = By.CssSelector("nav a[href=dashboards]");
		By cancel = By.CssSelector("[data-testid=confirm-cancel]");
		browser.ClickUntil(home, () => browser.IsShown(cancel), "the question");
		browser.ClickUntil(cancel, () => !browser.IsShown(cancel), "staying");
		Assert.Equal($"/{edit}", browser.Path);

		browser.ClickUntil(home, () => browser.IsShown(cancel), "the question again");
		browser.ClickUntil(By.CssSelector("[data-testid=confirm-ok]"), () => browser.Path == "/dashboards", "leaving");
		Assert.DoesNotContain("Not saved", browser.MainText, StringComparison.Ordinal);
	}

	[Theory]
	[MemberData(nameof(Modes))]
	public async Task TheShareDialog_KeepsTheFocusAndGivesItBack(UiRenderMode renderMode)
	{
		await using DashboardHostApp app = DashboardHostApp.Start(renderMode);
		using DashboardBrowser browser = new(app.BaseAddress);
		await CreateFromTemplateAsync(browser);

		By role = By.CssSelector("[data-testid=dash-share-role]");
		browser.ClickUntil(By.CssSelector("button[aria-label='Share Order overview']"), () => browser.IsShown(role), "the share dialog");
		browser.WaitUntil(() => (bool)browser.Script("return !!document.activeElement.closest('[role=dialog]');")!, "the focus in the dialog");

		browser.Find(role).SendKeys("operators");
		browser.ClickUntil(By.CssSelector("[data-testid=dash-share-add]"), () => browser.Find(By.CssSelector("[role=dialog]")).Text.Contains("operators", StringComparison.Ordinal), "the added role");
		browser.Press(Keys.Escape);

		browser.WaitUntil(() => !browser.IsShown(role), "the dialog to close");
		browser.WaitUntil(() => browser.Focused == "BUTTON Share Order overview", $"the focus back, not on {browser.Focused}");
	}

	private static async Task CreateFromTemplateAsync(DashboardBrowser browser)
	{
		await browser.OpenAsync("dashboards").ConfigureAwait(true);
		browser.ClickUntil(_useTemplate, () => browser.Path != "/dashboards", "the dashboard from the template");
		browser.WaitForHeading("Order overview");
		browser.WaitUntil(() => browser.Count(_charts) == 2, "both charts");
	}

	private static void Rename(DashboardBrowser browser, string title)
	{
		By field = By.CssSelector("[data-testid=dash-title]");
		browser.WaitFor(field);
		browser.WaitUntil(
			() =>
			{
				IWebElement input = browser.Find(field);
				input.Clear();
				input.SendKeys(title + Keys.Tab);

				// Typed before the page is interactive, the text is lost.
				return browser.MainText.Contains("Unsaved changes", StringComparison.Ordinal);
			},
			"the new title");
	}

	private static string Announced(DashboardBrowser browser)
		=> (string)browser.Script("return [...document.querySelectorAll('main [role=status]')].map(e => e.textContent).join(' ');")!;

	// The number of series of the line chart, and whether the first is smoothed and marks its values.
	private static string Trend(DashboardBrowser browser) => (string)browser.Script(
		"""
		const chart = [...document.querySelectorAll('.dash-chart [_echarts_instance_]')].map(e => window.echarts.getInstanceByDom(e).getOption()).find(o => o.series[0].type === 'line');
		return `${chart.series.length} ${chart.series[0].smooth} ${chart.series[0].showSymbol}`;
		""")!;

	private static long Top(DashboardBrowser browser, int cell)
		=> (long)browser.Script("return Math.round(document.querySelectorAll('.dash-cell')[arguments[0]].getBoundingClientRect().top);", cell)!;

	private static long PageWidth(DashboardBrowser browser) => (long)browser.Script("return document.documentElement.scrollWidth;")!;
}
