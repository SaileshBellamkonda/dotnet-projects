// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using OpenQA.Selenium.Chrome;
using OpenQA.Selenium.Chromium;
using OpenQA.Selenium.Edge;
using OpenQA.Selenium.Firefox;

namespace GoldBull.Apps.Workflow.Server.Selenium;

/// <summary>
/// Every browser these tests run against.
/// </summary>
/// <remarks>Kept in one place so a new browser is one enum member and one factory branch, not a search-and-add.</remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Flows into [Theory][InlineData] parameters on public xUnit test methods, which must themselves be public.")]
public enum BrowserKind
{
	/// <summary>Google Chrome.</summary>
	Chrome,

	/// <summary>Mozilla Firefox.</summary>
	Firefox,

	/// <summary>Microsoft Edge.</summary>
	Edge,
}

/// <summary>
/// The size of the page a browser shows.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "Flows into [Theory][InlineData] parameters on public xUnit test methods, which must themselves be public.")]
public enum BrowserViewport
{
	/// <summary>A desktop window, 1280 by 1024 pixels.</summary>
	Desktop,

	/// <summary>A phone, 390 by 844 pixels; only the browsers made on Chromium can be this narrow.</summary>
	Phone,
}

/// <summary>
/// Builds a headless <see cref="IWebDriver"/> for a given <see cref="BrowserKind"/>.
/// </summary>
/// <remarks>
/// Driver binaries are resolved by Selenium Manager, built into <c>Selenium.WebDriver</c> since 4.6 — no
/// <c>Selenium.WebDriver.ChromeDriver</c>/<c>.GeckoDriver</c> packages needed, and nothing to keep in sync with
/// the browser versions actually installed on a given machine or CI runner.
/// <para>
/// Headless by default: these tests assert on rendered markup and navigation, never a visual regression, so a
/// window is never needed and headless is faster and CI-safe (GitHub's <c>windows-latest</c> runner has no
/// interactive desktop session guaranteed).
/// </para>
/// <para>
/// A headless window cannot be made as narrow as a phone with a command-line size, so a narrower page is set through the
/// devtools protocol of the browsers made on Chromium, which also lets one browser change its size during a test.
/// </para>
/// </remarks>
internal static class BrowserDriverFactory
{
	private const int DESKTOP_WIDTH = 1280;
	private const int DESKTOP_HEIGHT = 1024;
	private const int PHONE_WIDTH = 390;
	private const int PHONE_HEIGHT = 844;

	/// <summary>Starts a new browser instance.</summary>
	/// <param name="kind">Which browser to start.</param>
	/// <param name="viewport">The size of its page.</param>
	/// <param name="downloadDirectory">
	/// The directory a download is saved to without asking, or <see langword="null"/> to keep the default of the browser.
	/// Only Chrome takes one.
	/// </param>
	/// <returns>A driver ready to navigate. The caller disposes it.</returns>
	/// <exception cref="NotSupportedException">A download directory is given for a browser other than Chrome.</exception>
	public static IWebDriver Create(BrowserKind kind, BrowserViewport viewport = BrowserViewport.Desktop, string? downloadDirectory = null)
	{
		if (downloadDirectory is not null && kind != BrowserKind.Chrome)
		{
			throw new NotSupportedException($"Only Chrome is set up to save downloads to a directory, not {kind}.");
		}

		IWebDriver driver = kind switch
		{
			BrowserKind.Chrome => CreateChrome(downloadDirectory),
			BrowserKind.Firefox => CreateFirefox(),
			BrowserKind.Edge => CreateEdge(),
			_ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown browser."),
		};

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
	/// <exception cref="NotSupportedException">The browser is not made on Chromium and the viewport is not the one it starts with.</exception>
	public static void SetViewport(IWebDriver driver, BrowserViewport viewport)
	{
		ArgumentNullException.ThrowIfNull(driver);

		(int width, int height) = viewport switch
		{
			BrowserViewport.Desktop => (DESKTOP_WIDTH, DESKTOP_HEIGHT),
			BrowserViewport.Phone => (PHONE_WIDTH, PHONE_HEIGHT),
			_ => throw new ArgumentOutOfRangeException(nameof(viewport), viewport, "Unknown viewport."),
		};

		if (driver is ChromiumDriver chromium)
		{
			chromium.ExecuteCdpCommand("Emulation.setDeviceMetricsOverride", new Dictionary<string, object?>(StringComparer.Ordinal)
			{
				["width"] = width,
				["height"] = height,
				["deviceScaleFactor"] = 1,
				["mobile"] = false,
			});
		}
		else if (viewport != BrowserViewport.Desktop)
		{
			throw new NotSupportedException("Only a browser made on Chromium can take a phone-sized viewport.");
		}
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Ownership of the ChromeDriverService transfers into the ChromeDriver constructor, which disposes it when the driver itself is disposed.")]
	private static ChromeDriver CreateChrome(string? downloadDirectory)
	{
		// The https tests serve a certificate made for the test; the argument covers the WebSocket of a circuit too.
		ChromeOptions options = new() { AcceptInsecureCertificates = true };
		options.AddArgument("--ignore-certificate-errors");
		options.AddArgument("--headless=new");
		options.AddArgument($"--window-size={DESKTOP_WIDTH},{DESKTOP_HEIGHT}");
		options.AddArgument("--disable-gpu");
		// A fresh profile asks for the network time when it starts. The answer rebuilds the certificate verifier, which fails the
		// HTTP/2 streams that still wait to be sent (net::ERR_CERT_VERIFIER_CHANGED), and the loader of Blazor does not retry a
		// file of the framework that failed to download.
		options.AddArgument("--disable-features=NetworkTimeServiceQuerying");
		// A timed-out wait reports what the page wrote to its console.
		options.SetLoggingPreference(OpenQA.Selenium.LogType.Browser, OpenQA.Selenium.LogLevel.All);

		if (downloadDirectory is not null)
		{
			// A file is saved to the directory without a question about where.
			options.AddUserProfilePreference("download.default_directory", downloadDirectory);
			options.AddUserProfilePreference("download.prompt_for_download", false);
			options.AddUserProfilePreference("download.directory_upgrade", true);
		}

		return new ChromeDriver(ChromeDriverService.CreateDefaultService(), options, TimeSpan.FromMinutes(3));
	}

	private static FirefoxDriver CreateFirefox()
	{
		FirefoxOptions options = new();
		options.AddArgument("-headless");
		options.AddArgument($"--width={DESKTOP_WIDTH}");
		options.AddArgument($"--height={DESKTOP_HEIGHT}");
		return new FirefoxDriver(options);
	}

	/// <summary>Starts a headless Microsoft Edge with the options its Linux runner needs.</summary>
	/// <returns>The started driver.</returns>
	/// <remarks>
	/// Unlike <see cref="CreateChrome"/>/<see cref="CreateFirefox"/>, this also passes <c>--no-sandbox</c> and
	/// <c>--disable-dev-shm-usage</c>. Neither Chrome nor Firefox needs either on the same CI runner with the
	/// same headless flags otherwise, so don't "clean up" this asymmetry — Edge's Linux sandbox helper crashes
	/// the browser process immediately on launch in that environment without it (<c>session not created: Chrome
	/// instance exited</c>, thrown before any of our code runs). If session creation still fails, the driver
	/// service's own verbose log is folded into the thrown exception's message — the exception text otherwise
	/// just says "examine the verbose log", but nothing was ever capturing one. The log of a driver that started
	/// is deleted when the driver is disposed (see <see cref="LoggedEdgeDriver"/>); the log of one that did not is kept.
	/// </remarks>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Ownership of the EdgeDriverService transfers into the EdgeDriver constructor, which disposes it when the driver itself is disposed; the catch below disposes it itself for the one path where that hand-off never happens.")]
	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "Session creation can fail with several distinct exception types (InvalidOperationException for a session the server refused, WebDriverException for a driver that never started); every one of them should get the verbose log attached before propagating.")]
	private static LoggedEdgeDriver CreateEdge()
	{
		EdgeOptions options = new();
		options.AddArgument("--headless=new");
		options.AddArgument($"--window-size={DESKTOP_WIDTH},{DESKTOP_HEIGHT}");
		options.AddArgument("--disable-gpu");
		options.AddArgument("--no-sandbox");
		options.AddArgument("--disable-dev-shm-usage");
		options.SetLoggingPreference(OpenQA.Selenium.LogType.Browser, OpenQA.Selenium.LogLevel.All);

		string logPath = Path.Combine(Path.GetTempPath(), $"msedgedriver-{Guid.NewGuid():N}.log");
		EdgeDriverService service = EdgeDriverService.CreateDefaultService();
		service.EnableVerboseLogging = true;
		service.LogPath = logPath;

		try
		{
			return new LoggedEdgeDriver(service, options, logPath);
		}
		catch (Exception ex)
		{
			service.Dispose();
			string logContents = File.Exists(logPath) ? File.ReadAllText(logPath) : "(no msedgedriver log was written)";
			throw new InvalidOperationException(
				$"{ex.Message}{Environment.NewLine}--- msedgedriver verbose log ({logPath}) ---{Environment.NewLine}{logContents}",
				ex);
		}
	}

	/// <summary>An Edge driver that deletes its verbose log once it is disposed.</summary>
	/// <remarks>Deleted then and not right after the start, because the driver service holds the file open while it runs.</remarks>
	private sealed class LoggedEdgeDriver(EdgeDriverService service, EdgeOptions options, string logPath)
		: EdgeDriver(service, options, TimeSpan.FromMinutes(3))
	{
		protected override void Dispose(bool disposing)
		{
			base.Dispose(disposing);

			if (!disposing)
			{
				return;
			}

			try
			{
				File.Delete(logPath);
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				// A driver process that has not ended yet still holds it; a log left behind must not fail a test.
			}
		}
	}
}
