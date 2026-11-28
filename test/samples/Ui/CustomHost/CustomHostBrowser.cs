// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using OpenQA.Selenium.Chrome;

namespace GoldBull.Ui.CustomHost.Selenium;

/// <summary>
/// A headless Chrome on the sample, which keeps the messages of the console.
/// </summary>
internal sealed class CustomHostBrowser : IDisposable
{
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(60);

	private readonly ChromeDriver _driver;
	private readonly Uri _baseAddress;

	/// <summary>Starts a browser.</summary>
	/// <param name="baseAddress">The address of the sample.</param>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "The driver owns the service and disposes it with itself.")]
	public CustomHostBrowser(Uri baseAddress)
	{
		ChromeOptions options = new() { AcceptInsecureCertificates = true };
		options.AddArgument("--headless=new");
		options.AddArgument("--window-size=1280,1024");
		options.AddArgument("--disable-gpu");
		// The certificate is made for the test; this covers the WebSocket of a Blazor Server circuit too.
		options.AddArgument("--ignore-certificate-errors");
		// A fresh profile asks for the network time when it starts. The answer rebuilds the certificate verifier, which fails the
		// HTTP/2 streams that still wait to be sent (net::ERR_CERT_VERIFIER_CHANGED), and the loader of Blazor does not retry a
		// file of the framework that failed to download.
		options.AddArgument("--disable-features=NetworkTimeServiceQuerying");
		// Qualified: the web SDK brings a LogLevel of its own.
		options.SetLoggingPreference(LogType.Browser, OpenQA.Selenium.LogLevel.All);

		_driver = new ChromeDriver(ChromeDriverService.CreateDefaultService(), options, TimeSpan.FromMinutes(3));
		_baseAddress = baseAddress;
	}

	/// <summary>Gets the visible text of the page.</summary>
	public string PageText => _driver.FindElement(By.TagName("body")).Text;

	/// <summary>Gets the addresses of everything the current document has loaded.</summary>
	public IReadOnlyList<string> LoadedResources
		=> [.. ((IEnumerable<object>)_driver.ExecuteScript("return performance.getEntriesByType('resource').map(entry => entry.name);")!).Cast<string>()];

	/// <summary>Makes the pages that load from now on see the browser in a time zone.</summary>
	/// <param name="timeZoneId">The IANA name of the zone.</param>
	public void UseTimeZone(string timeZoneId)
		=> _driver.ExecuteCdpCommand("Emulation.setTimezoneOverride", new Dictionary<string, object?>(StringComparer.Ordinal) { ["timezoneId"] = timeZoneId });

	/// <summary>Loads an address of the sample.</summary>
	/// <param name="path">The path, with query.</param>
	/// <returns>A task that completes once the page has loaded.</returns>
	public Task OpenAsync(string path) => _driver.Navigate().GoToUrlAsync(new Uri(_baseAddress, path));

	/// <summary>Waits until something holds.</summary>
	/// <param name="condition">What has to hold.</param>
	/// <param name="what">Said when it never does.</param>
	public void WaitUntil(Func<bool> condition, string what)
	{
		WebDriverWait wait = new(_driver, _timeout) { Message = $"Waiting for {what}." };
		wait.IgnoreExceptionTypes(typeof(StaleElementReferenceException), typeof(NoSuchElementException));
		wait.Until(_ => condition());
	}

	/// <summary>
	/// Waits until the page is interactive. A page is shown before it is, and what is clicked until then is lost.
	/// </summary>
	public void WaitForInteractivePage()
		=> WaitUntil(() => IsShown(By.CssSelector(".host-frame[data-interactive='true']")), "the interactive page");

	/// <summary>Waits for the heading of a page.</summary>
	/// <param name="title">The heading.</param>
	public void WaitForHeading(string title)
		=> WaitUntil(
			() => _driver.FindElements(By.TagName("h1")).Any(heading => string.Equals(heading.Text, title, StringComparison.Ordinal)),
			$"the heading '{title}'");

	/// <summary>Waits until the page says something.</summary>
	/// <param name="text">The text.</param>
	public void WaitForText(string text)
		=> WaitUntil(() => PageText.Contains(text, StringComparison.Ordinal), $"the text '{text}'");

	/// <summary>Gets whether an element is shown.</summary>
	/// <param name="locator">The element.</param>
	/// <returns><see langword="true"/> when one is there and displayed.</returns>
	public bool IsShown(By locator)
	{
		try
		{
			return _driver.FindElements(locator).Any(static element => element.Displayed);
		}
		catch (StaleElementReferenceException)
		{
			return false;
		}
	}

	/// <summary>Clicks an element once it is enabled and takes the click.</summary>
	/// <param name="locator">The element.</param>
	public void Click(By locator) => WaitUntil(() => TryClick(locator), $"a click on {locator}");

	/// <summary>Types into a field and leaves it, which is when the page takes the value.</summary>
	/// <param name="locator">The field.</param>
	/// <param name="text">The text.</param>
	public void Type(By locator, string text)
	{
		WaitUntil(() => IsShown(locator), $"the field {locator}");
		_driver.FindElement(locator).SendKeys(text + Keys.Tab);
	}

	/// <summary>Gets a style property of the first element that a selector finds, as the browser computed it.</summary>
	/// <param name="selector">The CSS selector.</param>
	/// <param name="property">The name of the property.</param>
	/// <returns>The computed value.</returns>
	public string Computed(string selector, string property)
		=> (string)_driver.ExecuteScript(
			"return getComputedStyle(document.querySelector(arguments[0])).getPropertyValue(arguments[1]);",
			selector,
			property)!;

	/// <summary>Reads an address with the cookies of the browser.</summary>
	/// <param name="path">The path, relative to the application base.</param>
	/// <returns>The status code of the answer.</returns>
	public long FetchStatus(string path)
		=> (long)_driver.ExecuteAsyncScript(
			"""
			const done = arguments[arguments.length - 1];
			fetch(arguments[0], { credentials: 'same-origin' }).then(response => done(response.status), () => done(0));
			""",
			path)!;

	/// <summary>Takes the errors that the console has collected since the last call.</summary>
	/// <returns>Their messages: script errors, errors that a script logged and requests that failed.</returns>
	public IReadOnlyList<string> TakeConsoleErrors()
		=> [.. _driver.Manage().Logs.GetLog(LogType.Browser)
			.Where(static entry => entry.Level == OpenQA.Selenium.LogLevel.Severe)
			.Select(static entry => entry.Message)];

	/// <summary>Runs axe on the page and fails on a serious or critical finding.</summary>
	public void AssertNoSeriousOrCriticalViolations()
	{
		AxeResult result = new AxeBuilder(_driver).Analyze();
		AxeResultItem[] severe = [.. result.Violations.Where(static violation => violation.Impact is "serious" or "critical")];

		Assert.True(severe.Length == 0, string.Join(
			Environment.NewLine,
			[
				$"{severe.Length} serious/critical accessibility violation(s) at {_driver.Url}:",
				.. severe.Select(static violation => $"  [{violation.Impact}] {violation.Id}: {violation.Description}"
					+ $" -- {string.Join(", ", violation.Nodes.Select(static node => node.Target.ToString()))} ({violation.HelpUrl})"),
			]));
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		_driver.Quit();
		_driver.Dispose();
	}

	private bool TryClick(By locator)
	{
		try
		{
			IWebElement element = _driver.FindElement(locator);

			// A disabled button takes a click and does nothing with it.
			if (!element.Enabled)
			{
				return false;
			}

			element.Click();
			return true;
		}
		catch (Exception exception) when (exception is NoSuchElementException
			or StaleElementReferenceException
			or ElementClickInterceptedException
			or ElementNotInteractableException)
		{
			return false;
		}
	}
}
