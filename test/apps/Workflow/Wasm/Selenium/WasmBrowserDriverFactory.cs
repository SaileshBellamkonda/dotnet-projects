// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using OpenQA.Selenium.Chrome;

namespace GoldBull.Apps.Workflow.Wasm.Selenium;

/// <summary>
/// The size of the page a browser shows.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Flows into [Theory][InlineData] parameters on public xUnit test methods, which must themselves be public.")]
public enum BrowserViewport
{
	/// <summary>A desktop window, 1280 by 1024 pixels.</summary>
	Desktop,

	/// <summary>A phone, 390 by 844 pixels.</summary>
	Phone,
}

/// <summary>
/// Builds a headless Chrome <see cref="IWebDriver"/> for these tests.
/// </summary>
/// <remarks>
/// Chrome only, unlike <c>Apps.Workflow.Server.Selenium.Tests</c>' three-browser <c>BrowserDriverFactory</c> —
/// axe-core reads the DOM/accessibility-tree structure a WASM app renders identically in every browser, and the
/// interaction-fidelity concern that justifies three browsers for Blazor Server round trips does not apply here
/// (no SignalR circuit); the accessibility tests of that project reach the same conclusion for their own scans. Driver
/// binaries are resolved by Selenium Manager (built into <c>Selenium.WebDriver</c> since 4.6) — no separate driver package
/// to keep in sync. Browser console logging is enabled so a timed-out wait can report the real client-side .NET exception —
/// see <see cref="WasmWorkflowBrowser"/>.
/// <para>
/// A headless window cannot be made as narrow as a phone with a command-line size, so a narrower page is set through the
/// devtools protocol, which also lets one browser change its size during a test.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Used across multiple test classes in this project; must be visible to them.")]
public static class WasmBrowserDriverFactory
{
	private const int DESKTOP_WIDTH = 1280;
	private const int DESKTOP_HEIGHT = 1024;
	private const int PHONE_WIDTH = 390;
	private const int PHONE_HEIGHT = 844;

	/// <summary>Starts a new headless Chrome instance.</summary>
	/// <param name="viewport">The size of its page.</param>
	/// <param name="downloadDirectory">
	/// The directory a download is saved to without asking, or <see langword="null"/> to keep the default of the browser.
	/// </param>
	/// <returns>A driver ready to navigate. The caller disposes it.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Ownership of the ChromeDriverService transfers into the ChromeDriver constructor, which disposes it when the driver itself is disposed.")]
	public static IWebDriver Create(BrowserViewport viewport = BrowserViewport.Desktop, string? downloadDirectory = null)
	{
		// The https test serves a certificate made for the test.
		ChromeOptions options = new() { AcceptInsecureCertificates = true };
		options.AddArgument("--ignore-certificate-errors");
		options.AddArgument("--headless=new");
		options.AddArgument($"--window-size={DESKTOP_WIDTH},{DESKTOP_HEIGHT}");
		options.AddArgument("--disable-gpu");
		// A fresh profile asks for the network time when it starts. The answer rebuilds the certificate verifier, which fails the
		// HTTP/2 streams that still wait to be sent (net::ERR_CERT_VERIFIER_CHANGED), and the loader of Blazor does not retry a
		// file of the framework that failed to download.
		options.AddArgument("--disable-features=NetworkTimeServiceQuerying");
		options.SetLoggingPreference(OpenQA.Selenium.LogType.Browser, OpenQA.Selenium.LogLevel.All);

		if (downloadDirectory is not null)
		{
			// A file is saved to the directory without a question about where.
			options.AddUserProfilePreference("download.default_directory", downloadDirectory);
			options.AddUserProfilePreference("download.prompt_for_download", false);
			options.AddUserProfilePreference("download.directory_upgrade", true);
		}

		ChromeDriver driver = new(ChromeDriverService.CreateDefaultService(), options, TimeSpan.FromMinutes(3));

		try
		{
			SetViewport(driver, viewport);
		}
		catch
		{
			driver.Dispose();
			throw;
		}

		return driver;
	}

	/// <summary>Gives the page of a browser the size of a viewport.</summary>
	/// <param name="driver">The browser.</param>
	/// <param name="viewport">The size.</param>
	public static void SetViewport(IWebDriver driver, BrowserViewport viewport)
	{
		ArgumentNullException.ThrowIfNull(driver);

		if (driver is not ChromeDriver chrome)
		{
			throw new ArgumentException("The browser is not a Chrome.", nameof(driver));
		}

		(int width, int height) = viewport switch
		{
			BrowserViewport.Desktop => (DESKTOP_WIDTH, DESKTOP_HEIGHT),
			BrowserViewport.Phone => (PHONE_WIDTH, PHONE_HEIGHT),
			_ => throw new ArgumentOutOfRangeException(nameof(viewport), viewport, "Unknown viewport."),
		};

		chrome.ExecuteCdpCommand("Emulation.setDeviceMetricsOverride", new Dictionary<string, object?>(StringComparer.Ordinal)
		{
			["width"] = width,
			["height"] = height,
			["deviceScaleFactor"] = 1,
			["mobile"] = false,
		});
	}
}
