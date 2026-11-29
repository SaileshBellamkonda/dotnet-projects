// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.ShellApp.Selenium;

/// <summary>
/// The workflow screens in the sample in a real browser, in both render modes: their entries stand beside the sample's
/// own page, and their API calls carry the signed-in user's token.
/// </summary>
[Collection(nameof(ShellBrowserCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class ShellWorkflowTests
{
	private static readonly By _instancesLink = By.CssSelector("nav[aria-label='Main'] a[href='workflow/hubs/default/instances']");

	[Theory]
	[InlineData(UiRenderMode.Server)]
	[InlineData(UiRenderMode.WebAssembly)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheWorkflowEntries_StandBesideTheOwnPage_AndTheirCallsCarryTheUsersToken(UiRenderMode renderMode)
	{
		StubWorkflowApi api = StubWorkflowApi.Start();
		await using (api.ConfigureAwait(true))
		{
			ShellAppHost host = ShellAppHost.Start(renderMode, api.BaseAddress);
			await using (host.ConfigureAwait(true))
			{
				using ShellBrowser browser = new(host);

				await browser.OpenAsync("/reports").ConfigureAwait(true);
				browser.WaitForInteractiveReports(renderMode);

				browser.WaitUntil(() => browser.IsShown(_instancesLink), "the workflow entry in the navigation");
				Assert.True(browser.IsShown(ShellBrowser.ReportsLink));
				// Asked once while the page was rendered ahead and again once it is interactive, which in the WebAssembly
				// render mode goes from the browser through the host.
				browser.WaitUntil(() => api.Authorizations.Count >= 2, "the calls of the interactive page");
				Assert.All(api.Authorizations, static authorization => Assert.StartsWith("Bearer ", authorization, StringComparison.Ordinal));
			}
		}
	}
}
