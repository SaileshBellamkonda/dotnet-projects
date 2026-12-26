// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.ShellApp.Selenium;

/// <summary>
/// The shell around the pages of the sample in a real browser, in both render modes: the navigation at phone and desktop
/// width, use with the keyboard only, light and dark, an unknown address and the accessibility scan.
/// </summary>
/// <remarks>
/// Signing in happens on the way: every guarded address sends the browser to the identity provider, which signs the user
/// in at once.
/// </remarks>
[Collection(nameof(ShellBrowserCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class ShellPageTests
{
	// Below it the shell's navigation covers the page instead of standing beside it.
	private const int NARROW_BELOW = 960;

	private const string DARK_BACKGROUND = "rgb(11, 17, 32)";
	private const string LIGHT_BACKGROUND = "rgb(248, 250, 252)";

	[Theory]
	[InlineData(UiRenderMode.Server, 375)]
	[InlineData(UiRenderMode.Server, 1280)]
	[InlineData(UiRenderMode.WebAssembly, 375)]
	[InlineData(UiRenderMode.WebAssembly, 1280)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheNavigation_LeadsToAPage_AtPhoneAndDesktopWidth(UiRenderMode renderMode, int width)
	{
		ShellAppHost host = ShellAppHost.Start(renderMode);
		await using (host.ConfigureAwait(true))
		{
			using ShellBrowser browser = new(host);
			browser.SetViewport(width, 812);
			bool narrow = width < NARROW_BELOW;

			await browser.OpenAsync("/reports").ConfigureAwait(true);
			browser.WaitForInteractiveReports(renderMode);
			browser.WaitUntil(() => browser.IsNavigationOpen != narrow, narrow ? "the navigation to be out of the way" : "the navigation beside the page");
			// The product name leads to the root address, and that to the workflow dashboard.
			browser.Click(ShellBrowser.BrandLink);
			browser.WaitForHeading("Dashboard");
			Assert.Equal("/workflow/hubs/default", browser.Path);

			if (narrow)
			{
				browser.Click(ShellBrowser.NavigationToggle);
				browser.WaitUntil(() => browser.IsNavigationOpen, "the navigation to open");
				browser.AssertNoSeriousOrCriticalViolations();
			}

			browser.Click(ShellBrowser.ReportsLink);

			browser.WaitForHeading("Reports");
			Assert.Equal("/reports", browser.Path);
			// On a narrow screen choosing a page puts the navigation away; otherwise it stays.
			browser.WaitUntil(() => browser.IsNavigationOpen != narrow, "the navigation to settle");
			Assert.False(browser.ScrollsSideways);
			browser.AssertNoSeriousOrCriticalViolations();
			// The host of the tests turns the font service off, so that the page names no address of it.
			Assert.DoesNotContain("fonts.googleapis.com", browser.FetchCurrentDocument(), StringComparison.Ordinal);
		}
	}

	// The drawer covers the page, so Escape puts it away as it does a dialog, and the focus goes back to the button that
	// opens it. An overlay above the drawer takes the key first.
	[Theory]
	[InlineData(UiRenderMode.Server)]
	[InlineData(UiRenderMode.WebAssembly)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheDrawer_ClosesOnEscape_AndGivesTheFocusBackToItsButton(UiRenderMode renderMode)
	{
		ShellAppHost host = ShellAppHost.Start(renderMode);
		await using (host.ConfigureAwait(true))
		{
			using ShellBrowser browser = new(host);
			browser.SetViewport(375, 812);
			await browser.OpenAsync("/reports").ConfigureAwait(true);
			browser.WaitForInteractiveReports(renderMode);
			browser.WaitUntil(() => !browser.IsNavigationOpen, "the navigation to be out of the way");

			browser.Click(ShellBrowser.NavigationToggle);
			browser.WaitUntil(() => browser.IsNavigationOpen, "the navigation to open");

			// The palette lies above the drawer.
			browser.Script("document.dispatchEvent(new KeyboardEvent('keydown', { key: 'k', ctrlKey: true, bubbles: true }));");
			browser.WaitUntil(() => browser.IsShown(By.CssSelector("[role='dialog'].ui-shell-palette")), "the command palette");
			browser.Press(Keys.Escape);
			browser.WaitUntil(() => !browser.IsShown(By.CssSelector("[role='dialog'].ui-shell-palette")), "Escape to close the palette");
			Assert.True(browser.IsNavigationOpen);

			browser.Press(Keys.Escape);
			browser.WaitUntil(() => !browser.IsNavigationOpen, "Escape to close the drawer");
			browser.WaitUntil(
				() => string.Equals(browser.ActiveElement.GetDomAttribute("data-testid"), "nav-toggle", StringComparison.Ordinal),
				"the focus on the button of the drawer");
		}
	}

	// While the drawer covers the page, the rest of it is behind a backdrop, so Tab must not leave the drawer.
	[Theory]
	[InlineData(UiRenderMode.Server)]
	[InlineData(UiRenderMode.WebAssembly)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheDrawer_TakesTheFocusAndKeepsIt_UntilItStandsBesideThePage(UiRenderMode renderMode)
	{
		ShellAppHost host = ShellAppHost.Start(renderMode);
		await using (host.ConfigureAwait(true))
		{
			using ShellBrowser browser = new(host);
			browser.SetViewport(375, 812);
			await browser.OpenAsync("/reports").ConfigureAwait(true);
			browser.WaitForInteractiveReports(renderMode);
			browser.WaitUntil(() => !browser.IsNavigationOpen, "the navigation to be out of the way");
			bool InTheDrawer() => (bool)browser.Script("return !!document.activeElement.closest('.ui-shell-drawer');")!;

			browser.Click(ShellBrowser.NavigationToggle);
			browser.WaitUntil(InTheDrawer, "the focus in the drawer");

			// More steps than the drawer has stops, in both directions.
			for (int step = 0; step < 5; step++)
			{
				browser.Press(Keys.Tab);
				Assert.True(InTheDrawer(), "Tab left the drawer.");
			}

			for (int step = 0; step < 5; step++)
			{
				browser.PressBack();
				Assert.True(InTheDrawer(), "Shift+Tab left the drawer.");
			}

			// Beside the page the drawer holds nothing, so Tab goes on into the page.
			browser.SetViewport(1280, 812);
			browser.WaitUntil(
				() =>
				{
					browser.Press(Keys.Tab);
					return !InTheDrawer();
				},
				"the focus to leave the navigation beside the page");
		}
	}

	[Theory]
	[InlineData(UiRenderMode.Server)]
	[InlineData(UiRenderMode.WebAssembly)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheDrawerBesideThePage_StaysOnEscape(UiRenderMode renderMode)
	{
		ShellAppHost host = ShellAppHost.Start(renderMode);
		await using (host.ConfigureAwait(true))
		{
			using ShellBrowser browser = new(host);
			browser.SetViewport(1280, 812);
			await browser.OpenAsync("/reports").ConfigureAwait(true);
			browser.WaitForInteractiveReports(renderMode);
			browser.WaitUntil(() => browser.IsNavigationOpen, "the navigation beside the page");

			browser.Press(Keys.Escape);
			browser.ChooseMode("Dark");

			Assert.True(browser.IsNavigationOpen);
		}
	}

	[Theory]
	[InlineData(UiRenderMode.Server)]
	[InlineData(UiRenderMode.WebAssembly)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheKeyboardAlone_SkipsNavigatesChangesTheThemeAndSignsOut(UiRenderMode renderMode)
	{
		ShellAppHost host = ShellAppHost.Start(renderMode);
		await using (host.ConfigureAwait(true))
		{
			using ShellBrowser browser = new(host);
			await browser.OpenAsync("/reports").ConfigureAwait(true);
			browser.WaitForInteractiveReports(renderMode);

			browser.TabTo(static element => HasClass(element, "ui-shell-skip"), "the skip link");
			browser.Press(Keys.Enter);
			browser.WaitUntil(() => string.Equals(browser.ActiveElement.GetDomAttribute("id"), "ui-main", StringComparison.Ordinal), "the focus on the content");

			browser.TabTo(static element => HasClass(element, "ui-shell-brand"), "the link to the start page");
			browser.Press(Keys.Enter);
			browser.WaitForHeading("Dashboard");

			browser.TabTo(static element => string.Equals(element.GetDomAttribute("href"), "reports", StringComparison.Ordinal), "the navigation entry");
			browser.Press(Keys.Enter);
			browser.WaitForInteractiveReports(renderMode);

			ChooseDarkWithTheKeyboard(browser);

			browser.TabTo(static element => LabelStartsWith(element, "Account of"), "the account menu");
			browser.Press(Keys.Enter);
			browser.WaitUntil(() => browser.IsShown(ShellBrowser.MenuItem("Sign out")), "the account menu to open");
			browser.ArrowDownTo("Sign out");
			browser.Press(Keys.Enter);
			browser.WaitForHeading("Sign out");

			browser.TabTo(static element => string.Equals(element.GetDomAttribute("type"), "submit", StringComparison.Ordinal), "the button that confirms");
			// Signing out leads back to the root address, and the dashboard it leads to needs a user.
			host.IdentityProvider.ShowsLoginPage = true;
			browser.Press(Keys.Enter);
			browser.WaitForHeading("Sign in to the test identity provider");
		}
	}

	[Theory]
	[InlineData(UiRenderMode.Server)]
	[InlineData(UiRenderMode.WebAssembly)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task LightAndDark_AreAccessibleAndSurviveAReload(UiRenderMode renderMode)
	{
		ShellAppHost host = ShellAppHost.Start(renderMode);
		await using (host.ConfigureAwait(true))
		{
			using ShellBrowser browser = new(host);
			await browser.OpenAsync("/reports").ConfigureAwait(true);
			browser.WaitForInteractiveReports(renderMode);

			browser.ChooseMode("Light");
			browser.WaitUntil(() => string.Equals(browser.BackgroundColor, LIGHT_BACKGROUND, StringComparison.Ordinal), "the light page");
			browser.AssertNoSeriousOrCriticalViolations();

			browser.ChooseMode("Dark");
			browser.WaitUntil(() => string.Equals(browser.BackgroundColor, DARK_BACKGROUND, StringComparison.Ordinal), "the dark page");
			browser.AssertNoSeriousOrCriticalViolations();

			await browser.ReloadAsync().ConfigureAwait(true);
			browser.WaitForInteractiveReports(renderMode);

			browser.WaitUntil(() => string.Equals(browser.BackgroundColor, DARK_BACKGROUND, StringComparison.Ordinal), "the page to stay dark");
		}
	}

	[Theory]
	[InlineData(UiRenderMode.Server)]
	[InlineData(UiRenderMode.WebAssembly)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnUnknownAddress_ShowsTheNotFoundPageWithItsStatus(UiRenderMode renderMode)
	{
		ShellAppHost host = ShellAppHost.Start(renderMode);
		await using (host.ConfigureAwait(true))
		{
			using ShellBrowser browser = new(host);

			await browser.OpenAsync("/reports/no-such-page").ConfigureAwait(true);

			browser.WaitForHeading("Page not found");
			Assert.Equal("/reports/no-such-page", browser.Path);
			Assert.Equal(404L, Convert.ToInt64(browser.Script("return performance.getEntriesByType('navigation')[0].responseStatus;"), CultureInfo.InvariantCulture));
			browser.AssertNoSeriousOrCriticalViolations();
		}
	}

	// A system with its animations turned off: a menu, a panel or a list has to appear where it stays.
	[Theory]
	[InlineData(UiRenderMode.Server)]
	[InlineData(UiRenderMode.WebAssembly)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WithReducedMotion_WhatOpensAppearsWhereItStays(UiRenderMode renderMode)
	{
		ShellAppHost host = ShellAppHost.Start(renderMode);
		await using (host.ConfigureAwait(true))
		{
			using ShellBrowser browser = new(host);
			browser.PreferReducedMotion();
			await browser.OpenAsync("/reports").ConfigureAwait(true);
			browser.WaitForInteractiveReports(renderMode);

			AssertStaysInView(browser, browser.ClickAndWatch("header button[aria-label^='Account of']", "[role='menu']"), "the account menu");

			await browser.ReloadAsync().ConfigureAwait(true);
			browser.WaitForInteractiveReports(renderMode);

			AssertStaysInView(browser, browser.ClickAndWatch("[data-testid='appearance-trigger']", "[role='dialog']"), "the appearance panel");
			AssertStaysInView(browser, browser.ClickAndWatch("[data-testid='appearance-scheme']", "[role='listbox']"), "a drop-down of the panel");
		}
	}

	[Theory]
	[InlineData(UiRenderMode.Server)]
	[InlineData(UiRenderMode.WebAssembly)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheAppearancePanel_FitsAPhoneAndIsAccessible(UiRenderMode renderMode)
	{
		ShellAppHost host = ShellAppHost.Start(renderMode);
		await using (host.ConfigureAwait(true))
		{
			using ShellBrowser browser = new(host);
			browser.SetViewport(375, 812);
			await browser.OpenAsync("/reports").ConfigureAwait(true);
			browser.WaitForInteractiveReports(renderMode);

			AssertStaysInView(browser, browser.ClickAndWatch("[data-testid='appearance-trigger']", "[role='dialog']"), "the appearance panel");
			browser.AssertNoSeriousOrCriticalViolations();
			AssertStaysInView(browser, browser.ClickAndWatch("[data-testid='appearance-scheme']", "[role='listbox']"), "a drop-down of the panel");
			browser.AssertNoSeriousOrCriticalViolations();
			// An entry picked with the pointer applies, and the panel stays for the next choice.
			browser.Click(ShellBrowser.AppearanceEntry("scheme", "blue"));
			browser.WaitUntil(
				() => string.Equals(browser.Attribute(By.TagName("html"), "data-theme"), "blue", StringComparison.Ordinal)
					&& string.Equals(browser.Text(ShellBrowser.AppearanceDropDown("scheme")), "Blue", StringComparison.Ordinal),
				"the picked scheme");
			Assert.True(browser.IsShown(ShellBrowser.AppearanceDropDown("mode")));
			Assert.False(browser.ScrollsSideways);
		}
	}

	private static void AssertStaysInView(ShellBrowser browser, IReadOnlyList<System.Drawing.Rectangle> frames, string what)
	{
		Assert.True(frames.Count > 0, $"Nothing of {what} was seen.");
		System.Drawing.Size window = new(
			Convert.ToInt32(browser.Script("return window.innerWidth;"), CultureInfo.InvariantCulture),
			Convert.ToInt32(browser.Script("return window.innerHeight;"), CultureInfo.InvariantCulture));
		string seen = string.Join("; ", frames.Distinct());
		Assert.True(frames.Select(static box => box.Location).Distinct().Count() == 1, $"{what} moved while it was shown: {seen}");
		Assert.True(new System.Drawing.Rectangle(System.Drawing.Point.Empty, window).Contains(frames[0]), $"{what} is not inside the window of {window}: {seen}");
	}

	// Open, move, choose, and out again with Escape, with the focus handed back at every step. Lumeo does not say which entry
	// of a list the arrows are on, so the steps are counted: the list starts on the chosen entry.
	private static void ChooseDarkWithTheKeyboard(ShellBrowser browser)
	{
		By dropDown = ShellBrowser.AppearanceDropDown("mode");
		By dark = ShellBrowser.AppearanceEntry("mode", "Dark");
		bool OnTheDropDown() => string.Equals(browser.ActiveElement.GetDomAttribute("data-testid"), "appearance-mode", StringComparison.Ordinal);
		bool InTheList() => string.Equals(browser.ActiveElement.GetDomAttribute("role"), "listbox", StringComparison.Ordinal);

		browser.TabTo(static element => LabelStartsWith(element, "Appearance"), "the appearance button");
		browser.Press(Keys.Enter);
		browser.WaitUntil(() => browser.IsShown(dropDown) && OnTheDropDown(), "the appearance panel, with the focus on the mode");

		browser.Press(Keys.Enter);
		browser.WaitUntil(() => browser.IsShown(dark) && InTheList(), "Enter to open the list");
		browser.Press(Keys.Escape);
		browser.WaitUntil(() => !browser.IsShown(dark) && OnTheDropDown(), "Escape to close the list and keep the panel");

		// From "System" over "Light" to "Dark".
		browser.Press(Keys.Space);
		browser.WaitUntil(() => browser.IsShown(dark) && InTheList(), "the space bar to open the list");
		browser.Press(Keys.ArrowDown);
		browser.Press(Keys.ArrowDown);
		browser.Press(Keys.Enter);
		browser.WaitUntil(() => string.Equals(browser.BackgroundColor, DARK_BACKGROUND, StringComparison.Ordinal), "the dark page");
		browser.WaitUntil(() => !browser.IsShown(dark) && OnTheDropDown(), "the list to close and the focus to come back");

		browser.Press(Keys.Escape);
		browser.WaitUntil(() => !browser.IsShown(dropDown) && LabelStartsWith(browser.ActiveElement, "Appearance"), "Escape to close the panel and give the focus back");
	}

	private static bool HasClass(IWebElement element, string name)
		=> element.GetDomAttribute("class")?.Split(' ').Contains(name, StringComparer.Ordinal) == true;

	private static bool LabelStartsWith(IWebElement element, string start)
		=> element.GetDomAttribute("aria-label")?.StartsWith(start, StringComparison.Ordinal) == true;
}
