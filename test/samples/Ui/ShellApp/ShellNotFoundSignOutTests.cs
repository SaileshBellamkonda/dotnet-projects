// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.ShellApp.Selenium;

/// <summary>
/// Signing out from the page for an unknown address, which is rendered without a circuit, in a real browser.
/// </summary>
[Collection(nameof(ShellBrowserCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class ShellNotFoundSignOutTests
{
	private const string AUTHENTICATION_COOKIE_PREFIX = ".AspNetCore.Cookies";

	// No page has this address, so the shell answers with its page for an unknown one.
	private const string UNKNOWN_PATH = "/reports/no-such-page";

	private static readonly By _userName = By.CssSelector("header .ui-shell-user-name");
	private static readonly By _signOutLink = By.CssSelector("header a[href$='authentication/logout']");

	[Theory]
	[InlineData(UiRenderMode.Server)]
	[InlineData(UiRenderMode.WebAssembly)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ASignedInUser_OnThePageForAnUnknownAddress_SignsOutThroughALink(UiRenderMode renderMode)
	{
		ShellAppHost host = ShellAppHost.Start(renderMode);
		await using (host.ConfigureAwait(true))
		{
			using ShellBrowser browser = new(host);

			// A page that needs a user signs the test user in.
			await browser.OpenAsync("/reports").ConfigureAwait(true);
			browser.WaitForInteractiveReports(renderMode);

			await browser.OpenAsync(UNKNOWN_PATH).ConfigureAwait(true);
			browser.WaitForHeading("Page not found");

			// No menu, which needs a circuit to open: the name, and a link that leads to the page that asks to confirm.
			Assert.Contains(ShellAppHost.USER_NAME, browser.Text(_userName), StringComparison.Ordinal);
			Assert.False(browser.IsShown(ShellBrowser.AccountButton));
			browser.AssertNoSeriousOrCriticalViolations();

			// The document links an icon, so the browser does not ask for /favicon.ico, and the icon it links is served.
			Assert.StartsWith("200 image/svg+xml", LinkedIconResponse(browser), StringComparison.Ordinal);

			browser.Click(_signOutLink);
			browser.WaitForHeading("Sign out");
			// The page of the server half, which is not the document, links the same icon.
			Assert.StartsWith("200 image/svg+xml", LinkedIconResponse(browser), StringComparison.Ordinal);
			// A real provider asks again once its session has ended; the one of the tests approves until told not to.
			host.IdentityProvider.ShowsLoginPage = true;
			browser.Click(By.CssSelector("form button[type='submit']"));

			browser.WaitForHeading("Sign in to the test identity provider");
			await browser.OpenAsync(UNKNOWN_PATH).ConfigureAwait(true);
			browser.WaitUntil(() => browser.IsShown(ShellBrowser.SignInButton), "the signed-out page");
			Assert.DoesNotContain(browser.Cookies, static cookie => cookie.Name.StartsWith(AUTHENTICATION_COOKIE_PREFIX, StringComparison.Ordinal));
		}
	}

	// The status and the media type that the server answers when asked for the icon the current page links.
	private static string LinkedIconResponse(ShellBrowser browser)
		=> (string)browser.Script(
			"""
			const link = document.querySelector("link[rel='icon']");
			const request = new XMLHttpRequest();
			request.open('GET', link.href, false);
			request.send();
			return request.status + ' ' + request.getResponseHeader('Content-Type');
			""")!;
}
