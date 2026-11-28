// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Workflow.Wasm.Selenium;

/// <summary>
/// The frame of the host in the WebAssembly render mode in a real browser: the navigation at phone and at desktop width, and the screens that a host
/// has to opt in to.
/// </summary>
[Collection(nameof(WasmSeleniumCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WasmShellScreenTests
{
	// Below it the shell's navigation covers the page instead of standing beside it.
	private const int NARROW_BELOW = 960;

	[Theory]
	[InlineData(BrowserViewport.Desktop)]
	[InlineData(BrowserViewport.Phone)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheNavigation_LeadsToAPage_AtPhoneAndDesktopWidth(BrowserViewport viewport)
	{
		using WasmWorkflowHost host = WasmWorkflowHost.Start(
			new FakeWorkflowStore { QueryResult = new WorkflowQueryResult { Instances = [] } },
			new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress, viewport: viewport);
		bool narrow = viewport == BrowserViewport.Phone;
		Assert.True(!narrow || page.InnerWidth < NARROW_BELOW);

		page.Open("/");
		page.WaitForHeading("Dashboard");
		Assert.True(page.IsAt("/hubs/default"));
		// On a phone the navigation is out of the way once the shell's script has run; beside the page otherwise.
		page.WaitUntil(() => page.IsNavigationOpen != narrow, narrow ? "the navigation to be out of the way" : "the navigation beside the page");

		if (narrow)
		{
			page.ClickUntil(WasmWorkflowBrowser.NavigationToggle, () => page.IsNavigationOpen, "the navigation to open");
		}

		page.Click(WasmWorkflowBrowser.NavigationLinkTo("hubs/default/instances"));

		page.WaitForHeading("Workflows");
		Assert.True(page.IsAt("/hubs/default/instances"));
		// Choosing a page puts the navigation away on a phone, and leaves it beside the page otherwise.
		page.WaitUntil(() => page.IsNavigationOpen != narrow, "the navigation to settle");
		Assert.False(page.ScrollsSideways);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheThemeMenu_ChoosesDarkAndLight_AndTheChoiceSurvivesAReload()
	{
		const string LightBackground = "rgb(248, 250, 252)";
		const string DarkBackground = "rgb(11, 17, 32)";

		using WasmWorkflowHost host = WasmWorkflowHost.Start(new FakeWorkflowStore(), new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		page.Open("/");
		page.WaitForHeading("Dashboard");
		Assert.True(page.IsAt("/hubs/default"));

		page.ChooseMode("Dark");
		page.WaitUntil(() => string.Equals(page.BackgroundColor, DarkBackground, StringComparison.Ordinal), "the dark page");

		// The choice is kept: the page the server renders next is already dark.
		page.Reload();
		page.WaitForHeading("Dashboard");
		page.WaitUntil(() => string.Equals(page.BackgroundColor, DarkBackground, StringComparison.Ordinal), "the page to stay dark");

		page.ChooseMode("Light");
		page.WaitUntil(() => string.Equals(page.BackgroundColor, LightBackground, StringComparison.Ordinal), "the light page");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheNavigationBesideThePage_StaysInView_WhileThePageScrolls()
	{
		using WasmWorkflowHost host = WasmWorkflowHost.Start(RunFixtures.FinishedRun(), new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);
		By first = WasmWorkflowBrowser.NavigationLinkTo("hubs/default");
		By last = WasmWorkflowBrowser.NavigationLinkTo("hubs/default/entities");

		page.Open("/hubs/default/instances/" + RunFixtures.INSTANCE_ID);
		page.WaitForInteractiveGraph();
		page.WaitUntil(() => page.IsShown(last), "the navigation to be listed");
		page.ScrollToEnd();

		Assert.True(page.ScrollTop > 200, "The page of a run is longer than the window.");
		Assert.True(page.IsInView(first));
		Assert.True(page.IsInView(last));

		// A menu higher than the window scrolls by itself, and the page stays where it is.
		page.Script("window.scrollTo({ top: 0, behavior: 'instant' });");
		page.SetDesktopHeight(200);
		Assert.False(page.IsInView(last));

		page.ScrollIntoView(last);

		Assert.True(page.IsInView(last));
		Assert.Equal(0, page.ScrollTop);
	}

	[Theory]
	[InlineData("/hubs/default/approvals")]
	[InlineData("/hubs/default/approvals/an-approval")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AHostWithoutTheApprovalInbox_HasNoApprovalPage(string path)
	{
		using WasmWorkflowHost host = WasmWorkflowHost.Start(new FakeWorkflowStore(), new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		page.Open(path);

		page.WaitForHeading("Page not found");
		Assert.True(page.IsAt(path));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AHostWithoutTheApprovalInbox_HasNoApprovalEntryInTheNavigation()
	{
		using WasmWorkflowHost host = WasmWorkflowHost.Start(new FakeWorkflowStore(), new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);

		page.Open("/");
		page.WaitForHeading("Dashboard");
		Assert.True(page.IsAt("/hubs/default"));
		// The entries are listed once the permissions are known, so wait for one that every host has.
		page.WaitUntil(() => page.IsShown(WasmWorkflowBrowser.NavigationLinkTo("hubs/default/instances")), "the navigation to be listed");

		Assert.False(page.IsShown(By.CssSelector("a[href*='approvals']")));
	}
}
