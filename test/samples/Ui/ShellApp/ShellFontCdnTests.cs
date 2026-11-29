// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.Ui.ShellApp.Selenium;

/// <summary>
/// The fonts of the shell with the font service switched on, in a real browser: the copies of the shell's package apply
/// when the service cannot be reached, and none of them is asked for while it can.
/// </summary>
/// <remarks>
/// <para>
/// The font service is Google Fonts, which a test machine may not reach, so the browser decides what each address of it
/// does. In one test its requests fail, as on a network that blocks it. In the other they are answered with a stand-in
/// that the test supplies: a style sheet whose faces hold a font that decodes, so that the script of the shell accepts the
/// service, which it does only when the faces it names can be loaded.
/// </para>
/// <para>
/// What was requested is read from the timing entries of the page, and what applies from the faces the browser holds.
/// Chrome only: the requests are changed through its devtools protocol. The font service is the same in both render modes
/// of the sample, which is why the Server one alone runs here.
/// </para>
/// </remarks>
[Collection(nameof(ShellBrowserCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class ShellFontCdnTests
{
	// The start page needs a signed-in user, so an address no page has is where a visitor can stay anonymous.
	private const string ANONYMOUS_PATH = "/reports/no-such-page";

	private const string SERVICE_STYLE_SHEETS = "https://fonts.googleapis.com/";
	private const string SERVICE_FONT_FILES = "https://fonts.gstatic.com/";
	private const string PACKAGE_FONT_FILES = "/_content/GoldBull.Ui.Shell/fonts/";
	private const string PACKAGE_MONO_FONT = "_content/GoldBull.Ui.Shell/fonts/jetbrains-mono/JetBrainsMono-Regular.woff2";

	// What the script of the shell gives the service before it turns to the package, with a margin.
	private const int PATIENCE_MILLISECONDS = 3000;
	private const int MARGIN_MILLISECONDS = 1500;

	private static readonly string[] _families = ["Inter", "JetBrains Mono"];
	private static readonly By _packageStyleSheet = By.CssSelector("link[rel='stylesheet'][href*='GoldBull.Ui.Shell/fonts']");
	private static readonly By _serviceStyleSheet = By.CssSelector("link[rel='stylesheet'][href*='fonts.googleapis.com']");

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WithTheFontServiceBlocked_TheFontsOfTheShellsPackageApply()
	{
		ShellAppHost host = ShellAppHost.Start(UiRenderMode.Server, useFontCdn: true);
		await using (host.ConfigureAwait(true))
		{
			using ShellBrowser browser = new(host);
			browser.BlockRequestsTo($"{SERVICE_STYLE_SHEETS}*", $"{SERVICE_FONT_FILES}*");

			await browser.OpenAsync(ANONYMOUS_PATH).ConfigureAwait(true);

			browser.WaitForHeading("Page not found");
			// The request for the service's style sheet fails, so the script puts the package's where the service's was.
			browser.WaitUntil(() => browser.Exists(_packageStyleSheet), "the style sheet of the package to take the place of the service's");
			Assert.False(browser.Exists(_serviceStyleSheet));
			browser.WaitUntil(() => AreLoaded(browser.LoadFonts(_families)), "the faces of both families to load");
			IReadOnlyList<string> requested = browser.RequestedAddresses();
			Assert.Contains(requested, static address => address.Contains($"{PACKAGE_FONT_FILES}inter/InterVariable", StringComparison.Ordinal));
			Assert.Contains(requested, static address => address.Contains($"{PACKAGE_FONT_FILES}jetbrains-mono/JetBrainsMono-Regular", StringComparison.Ordinal));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WithTheFontServiceReachable_NoFontOfTheShellsPackageIsRequested()
	{
		ShellAppHost host = ShellAppHost.Start(UiRenderMode.Server, useFontCdn: true);
		await using (host.ConfigureAwait(true))
		{
			// A font that decodes, from the package: the stand-in carries it inline, so that no file is fetched for it.
			string styleSheet = StandInStyleSheet(await host.ReadFileAsync(PACKAGE_MONO_FONT, TestContext.Current.CancellationToken).ConfigureAwait(true));
			ConcurrentQueue<string> answered = new();
			using ShellBrowser browser = new(host);
			await browser.AnswerRequestsAsync(
				static address => address.StartsWith(SERVICE_STYLE_SHEETS, StringComparison.Ordinal),
				address =>
				{
					answered.Enqueue(address);

					return new HttpResponseData
					{
						StatusCode = 200,
						Body = styleSheet,
						Headers = { ["Content-Type"] = "text/css; charset=utf-8" },
					};
				}).ConfigureAwait(true);

			await browser.OpenAsync(ANONYMOUS_PATH).ConfigureAwait(true);

			browser.WaitForHeading("Page not found");
			// The service was asked and answered, and the faces it named are the ones that loaded.
			browser.WaitUntil(() => !answered.IsEmpty, "the page to ask the service for its style sheet");
			browser.WaitUntil(() => AreLoaded(browser.LoadFonts(_families)), "the faces of both families to load");
			// The script gives the service its patience before it falls back, so a fall back is waited for.
			await Task.Delay(PATIENCE_MILLISECONDS + MARGIN_MILLISECONDS, TestContext.Current.CancellationToken).ConfigureAwait(true);

			Assert.True(browser.Exists(_serviceStyleSheet), "The style sheet of the service is not in the page.");
			Assert.False(browser.Exists(_packageStyleSheet), "The style sheet of the package was linked although the service answered.");
			Assert.DoesNotContain(browser.RequestedAddresses(), static address => address.Contains(PACKAGE_FONT_FILES, StringComparison.Ordinal));
		}
	}

	private static bool AreLoaded(IReadOnlyDictionary<string, IReadOnlyList<string>> faces)
		=> faces.Count == _families.Length
			&& faces.Values.All(static states => states.Count > 0 && states.All(static state => string.Equals(state, "loaded", StringComparison.Ordinal)));

	// What the service sends for the families the script asks it for, with one font for both: a valid one, so that the
	// script finds the faces it waits for.
	private static string StandInStyleSheet(byte[] font)
	{
		string source = $"url(data:font/woff2;base64,{Convert.ToBase64String(font)}) format(\"woff2\")";

		return $$"""
			@font-face { font-family: "Inter"; font-style: normal; font-weight: 100 900; font-display: swap; src: {{source}}; }
			@font-face { font-family: "JetBrains Mono"; font-style: normal; font-weight: 400; font-display: swap; src: {{source}}; }
			""";
	}
}
