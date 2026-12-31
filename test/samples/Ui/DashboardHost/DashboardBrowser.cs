// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using OpenQA.Selenium.Chrome;
using OpenQA.Selenium.Interactions;

namespace GoldBull.Ui.DashboardHost.Selenium;

/// <summary>A headless Chrome on the sample, which keeps the messages of the console.</summary>
internal sealed class DashboardBrowser : IDisposable
{
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(60);

	// How long a click is given to do something before it is tried again: a prerendered page shows its buttons before they work.
	private static readonly TimeSpan _clickAnswer = TimeSpan.FromSeconds(3);

	private readonly ChromeDriver _driver;
	private readonly Uri _baseAddress;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "The driver owns the service and disposes it with itself.")]
	public DashboardBrowser(Uri baseAddress)
	{
		ChromeOptions options = new() { AcceptInsecureCertificates = true };
		options.AddArgument("--headless=new");
		options.AddArgument("--window-size=1280,900");
		options.AddArgument("--disable-gpu");
		options.AddArgument("--ignore-certificate-errors");
		// A fresh profile asks for the network time, which can fail files that are still loading.
		options.AddArgument("--disable-features=NetworkTimeServiceQuerying");
		options.SetLoggingPreference(LogType.Browser, OpenQA.Selenium.LogLevel.All);

		_driver = new ChromeDriver(ChromeDriverService.CreateDefaultService(), options, TimeSpan.FromMinutes(3));
		_baseAddress = baseAddress;
	}

	public string Path => new Uri(_driver.Url).AbsolutePath;

	public string MainText => _driver.FindElement(By.TagName("main")).Text;

	/// <summary>Gets the tag and the accessible name or text of the focused element.</summary>
	public string Focused => (string)Script("const a = document.activeElement; return a.tagName + ' ' + (a.getAttribute('aria-label') || a.textContent.trim().slice(0, 60));")!;

	public object? Script(string script, params object[] arguments) => _driver.ExecuteScript(script, arguments);

	public Task OpenAsync(string path) => _driver.Navigate().GoToUrlAsync(new Uri(_baseAddress, path));

	public void Reload() => _driver.Navigate().Refresh();

	/// <summary>Sets the size of the page itself, which a headless window does not give for narrow widths.</summary>
	public void Resize(int width, int height) => _driver.ExecuteCdpCommand("Emulation.setDeviceMetricsOverride", new Dictionary<string, object?>(StringComparer.Ordinal)
	{
		["width"] = width,
		["height"] = height,
		["deviceScaleFactor"] = 1,
		["mobile"] = false,
	});

	public void PreferColourScheme(string scheme) => _driver.ExecuteCdpCommand("Emulation.setEmulatedMedia", new Dictionary<string, object?>(StringComparer.Ordinal)
	{
		["features"] = new object[] { new Dictionary<string, object?>(StringComparer.Ordinal) { ["name"] = "prefers-color-scheme", ["value"] = scheme } },
	});

	public string NewTab()
	{
		_driver.SwitchTo().NewWindow(WindowType.Tab);

		return _driver.CurrentWindowHandle;
	}

	public string CurrentTab => _driver.CurrentWindowHandle;

	public void SwitchTo(string tab) => _driver.SwitchTo().Window(tab);

	public void WaitUntil(Func<bool> condition, string what)
	{
		WebDriverWait wait = new(_driver, _timeout) { Message = $"Waiting for {what}." };
		wait.IgnoreExceptionTypes(typeof(StaleElementReferenceException), typeof(NoSuchElementException));
		wait.Until(_ => condition());
	}

	public void WaitForHeading(string title)
		=> WaitUntil(() => _driver.FindElements(By.TagName("h1")).Any(heading => heading.Text == title), $"the heading '{title}'");

	public void WaitFor(By locator) => WaitUntil(() => IsShown(locator), $"the element {locator}");

	public bool IsShown(By locator) => _driver.FindElements(locator).Any(static element => element.Displayed);

	public int Count(By locator) => _driver.FindElements(locator).Count;

	public IWebElement Find(By locator) => _driver.FindElement(locator);

	/// <summary>Clicks until the click has had its effect.</summary>
	public void ClickUntil(By locator, Func<bool> effect, string what)
		=> WaitUntil(
			() =>
			{
				if (effect())
				{
					return true;
				}

				try
				{
					IWebElement element = _driver.FindElement(locator);

					if (element.Enabled)
					{
						element.Click();
					}

					WebDriverWait wait = new(_driver, _clickAnswer);
					wait.IgnoreExceptionTypes(typeof(StaleElementReferenceException), typeof(NoSuchElementException));

					return wait.Until(_ => effect());
				}
				catch (Exception exception) when (exception is WebDriverTimeoutException or NoSuchElementException
					or StaleElementReferenceException or ElementClickInterceptedException or ElementNotInteractableException)
				{
					return false;
				}
			},
			what);

	/// <summary>Sends keys to whatever has the focus, as a user without a pointer does.</summary>
	public void Press(string keys) => new Actions(_driver).SendKeys(keys).Perform();

	/// <summary>Presses Tab until the element has the focus.</summary>
	public void TabTo(By locator)
	{
		for (int presses = 0; presses < 80; presses++)
		{
			if ((bool)Script("return document.activeElement === arguments[0];", _driver.FindElement(locator))!)
			{
				return;
			}

			Press(Keys.Tab);
		}

		Assert.Fail($"Tab never reaches {locator}; the focus is on {Focused}.");
	}

	public IReadOnlyList<string> TakeConsoleErrors()
		=> [.. _driver.Manage().Logs.GetLog(LogType.Browser)
			.Where(static entry => entry.Level == OpenQA.Selenium.LogLevel.Severe)
			.Select(static entry => entry.Message)];

	public void AssertNoViolations()
	{
		AxeResult result = new AxeBuilder(_driver).Analyze();

		Assert.True(result.Violations.Length == 0, string.Join(
			Environment.NewLine,
			[
				$"{result.Violations.Length} accessibility violation(s) at {_driver.Url}:",
				.. result.Violations.Select(static violation => $"  [{violation.Impact}] {violation.Id}: {violation.Description}"
					+ $" -- {string.Join(", ", violation.Nodes.Select(static node => node.Target.ToString()))}"),
			]));
	}

	public void Dispose()
	{
		_driver.Quit();
		_driver.Dispose();
	}
}
