// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.ShellApp.Selenium;

/// <summary>
/// Signing in and out of the sample in a real browser, in both render modes, and what a script of a page can read of a
/// sign-in.
/// </summary>
[Collection(nameof(ShellBrowserCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed partial class ShellSignInTests
{
	private const string AUTHENTICATION_COOKIE_PREFIX = ".AspNetCore.Cookies";
	private const string THEME_COOKIE = "ui-theme";

	// The start page needs a signed-in user, so an address no page has is where a visitor can stay anonymous.
	private const string ANONYMOUS_PATH = "/reports/no-such-page";

	private static readonly By _signedInDetails = By.CssSelector("main .ui-kv");

	[Theory]
	[InlineData(UiRenderMode.Server)]
	[InlineData(UiRenderMode.WebAssembly)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ADeepLink_WhileSignedOut_SignsInAndOpensTheRequestedPage(UiRenderMode renderMode)
	{
		ShellAppHost host = ShellAppHost.Start(renderMode);
		await using (host.ConfigureAwait(true))
		{
			using ShellBrowser browser = new(host);

			await browser.OpenAsync("/reports?view=open").ConfigureAwait(true);

			browser.WaitForInteractiveReports(renderMode);
			Assert.Equal("/reports?view=open", browser.Path);
			// Who is signed in is still shown once the page is interactive, which in the browser needs what the server told it.
			string details = browser.Text(_signedInDetails);
			Assert.Contains(ShellAppHost.USER_NAME, details, StringComparison.Ordinal);
			Assert.Contains(ShellAppHost.USER_ROLE, details, StringComparison.Ordinal);
			Assert.True(browser.IsShown(ShellBrowser.AccountButton));
		}
	}

	[Theory]
	[InlineData(UiRenderMode.Server)]
	[InlineData(UiRenderMode.WebAssembly)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheSignedInUser_IsShownWithTheNameAndTheRoleTheProviderSent(UiRenderMode renderMode)
	{
		ShellAppHost host = ShellAppHost.Start(renderMode);
		await using (host.ConfigureAwait(true))
		{
			using ShellBrowser browser = new(host);

			await browser.OpenAsync("/reports").ConfigureAwait(true);

			// In the WebAssembly render mode the page that is waited for is the one that the browser renders, with the state
			// that the server gave it about who is signed in.
			browser.WaitForInteractiveReports(renderMode);
			Assert.Equal(ShellAppHost.USER_NAME, browser.Text(ValueOf("Signed in as")));
			// Exactly the one role, not a list that repeats it.
			Assert.Equal(ShellAppHost.USER_ROLE, browser.Text(ValueOf("Roles")));
			// The shell names the user on its account button and at the top of its menu, which says nothing of roles.
			Assert.Equal($"Account of {ShellAppHost.USER_NAME}", browser.Attribute(ShellBrowser.AccountButton, "aria-label"));
			browser.OpenMenu(ShellBrowser.AccountButton, "Sign out");
			Assert.Equal(ShellAppHost.USER_NAME, browser.Text(By.CssSelector(".ui-shell-user-name")));
		}
	}

	[Theory]
	[InlineData(UiRenderMode.Server)]
	[InlineData(UiRenderMode.WebAssembly)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SigningInAndOut_StartsAndEndsTheSession(UiRenderMode renderMode)
	{
		ShellAppHost host = ShellAppHost.Start(renderMode);
		await using (host.ConfigureAwait(true))
		{
			using ShellBrowser browser = new(host);

			await browser.OpenAsync(ANONYMOUS_PATH).ConfigureAwait(true);
			browser.WaitForHeading("Page not found");
			browser.WaitUntil(() => browser.IsShown(ShellBrowser.SignInButton), "the sign-in button");
			browser.AssertNoSeriousOrCriticalViolations();

			// The page for an unknown address is rendered without a circuit, so the way in is a link and one click is enough; it
			// leads back to the start page, and that to the workflow dashboard.
			browser.Click(ShellBrowser.SignInButton);
			browser.WaitForHeading("Dashboard");
			Assert.Equal("/workflow/hubs/default", browser.Path);
			browser.WaitUntil(() => browser.IsShown(ShellBrowser.AccountButton), "the account button");

			await browser.OpenAsync("/reports").ConfigureAwait(true);
			browser.WaitForInteractiveReports(renderMode);
			browser.OpenMenu(ShellBrowser.AccountButton, "Sign out");
			browser.Click(ShellBrowser.MenuItem("Sign out"));

			// Signing out is confirmed on a page of its own.
			browser.WaitForHeading("Sign out");
			browser.AssertNoSeriousOrCriticalViolations();
			// A real provider asks again once its session has ended; the one of the tests approves until told not to.
			host.IdentityProvider.ShowsLoginPage = true;
			browser.Click(By.CssSelector("form button[type='submit']"));

			// Back at the root address, which leads to a page that needs a user: so on to the provider.
			browser.WaitForHeading("Sign in to the test identity provider");
			await browser.OpenAsync(ANONYMOUS_PATH).ConfigureAwait(true);
			browser.WaitUntil(() => browser.IsShown(ShellBrowser.SignInButton), "the signed-out page");
			Assert.DoesNotContain(browser.Cookies, static cookie => cookie.Name.StartsWith(AUTHENTICATION_COOKIE_PREFIX, StringComparison.Ordinal));
			// The session ended at the identity provider too, and its refresh token was revoked.
			Assert.NotEmpty(Assert.Single(host.IdentityProvider.EndSessionHints));
			Assert.True(host.IdentityProvider.RevocationCount > 0);
		}
	}

	[Theory]
	[InlineData(UiRenderMode.Server)]
	[InlineData(UiRenderMode.WebAssembly)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AfterSigningIn_NoTokenIsWithinReachOfAScript(UiRenderMode renderMode)
	{
		ShellAppHost host = ShellAppHost.Start(renderMode);
		await using (host.ConfigureAwait(true))
		{
			using ShellBrowser browser = new(host);
			await browser.OpenAsync("/reports").ConfigureAwait(true);
			browser.WaitForInteractiveReports(renderMode);

			string storage = (string)browser.Script(
				"""
				const dump = store => Object.keys(store).map(key => key + '=' + store.getItem(key)).join('\n');
				return [dump(localStorage), dump(sessionStorage), document.cookie].join('\n');
				""")!;
			string document = browser.FetchCurrentDocument();
			// What the server writes into the page for the browser to start from is encoded; read it decoded as well.
			string state = DecodeBrowserState(document);
			string readable = string.Join('\n', storage, document, state);

			Assert.DoesNotMatch(JsonWebToken(), readable);
			Assert.DoesNotContain("access_token", readable, StringComparison.Ordinal);
			Assert.DoesNotContain("refresh_token", readable, StringComparison.Ordinal);
			Assert.DoesNotContain("id_token", readable, StringComparison.Ordinal);

			if (renderMode == UiRenderMode.WebAssembly)
			{
				// Shows that the decoded state is the one that tells the browser who is signed in.
				Assert.Contains(ShellAppHost.USER_NAME, state, StringComparison.Ordinal);
			}

			string scriptCookies = (string)browser.Script("return document.cookie;")!;
			Assert.All(
				scriptCookies.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
				static cookie => Assert.StartsWith(THEME_COOKIE + "=", cookie, StringComparison.Ordinal));

			IReadOnlyList<OpenQA.Selenium.Cookie> cookies = browser.Cookies;
			Assert.Contains(cookies, static cookie => cookie.Name.StartsWith(AUTHENTICATION_COOKIE_PREFIX, StringComparison.Ordinal));
			Assert.All(
				cookies.Where(static cookie => cookie.Name != THEME_COOKIE),
				static cookie =>
				{
					Assert.True(cookie.IsHttpOnly, $"The cookie {cookie.Name} can be read by script.");
					Assert.DoesNotMatch(JsonWebToken(), cookie.Value);
				});
		}
	}

	// The value that the page of the sample shows beside a label.
	private static By ValueOf(string label)
		=> By.XPath($"//main//*[contains(concat(' ', normalize-space(@class), ' '), ' ui-kv ')]//dl/div[dt[normalize-space(.)='{label}']]/dd");

	private static string DecodeBrowserState(string document)
	{
		StringBuilder decoded = new();

		foreach (Match match in BrowserState().Matches(document))
		{
			using JsonDocument state = JsonDocument.Parse(Convert.FromBase64String(match.Groups["state"].Value));

			foreach (JsonProperty entry in state.RootElement.EnumerateObject())
			{
				decoded.AppendLine(Encoding.UTF8.GetString(entry.Value.GetBytesFromBase64()));
			}
		}

		return decoded.ToString();
	}

	[GeneratedRegex(@"eyJ[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]*", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 5000)]
	private static partial Regex JsonWebToken();

	[GeneratedRegex(@"<!--Blazor-WebAssembly-Component-State:(?<state>[A-Za-z0-9+/=]+)-->", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 5000)]
	private static partial Regex BrowserState();
}
