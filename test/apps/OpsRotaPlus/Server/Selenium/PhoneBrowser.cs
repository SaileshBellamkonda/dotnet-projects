// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

using OpenQA.Selenium.Chrome;

namespace GoldBull.Apps.OpsRotaPlus.Server.Selenium;

// A headless Chrome with the page of a phone. A window cannot be made that narrow, so the size is set through devtools.
internal sealed class PhoneBrowser : IDisposable
{
	private const int WIDTH = 390;

	private const int HEIGHT = 844;

	// The boxes a user would have to scroll sideways, and what sticks out of the screen.
	private const string TOO_WIDE = """
		const width = document.documentElement.clientWidth;
		const scrolls = [...document.querySelectorAll('*')]
			.filter(element => (element === document.documentElement || ['auto', 'scroll'].includes(getComputedStyle(element).overflowX))
				&& element.clientWidth > 0 && element.scrollWidth > element.clientWidth + 1);
		const sticksOut = [...document.querySelectorAll('.ops-screen *')]
			.filter(element => element.getBoundingClientRect().right > width + 1);
		return [...scrolls, ...sticksOut].map(element => element.tagName + '.' + element.className + ' ' + (element.dataset.testid ?? ''));
		""";

	private static readonly string[] _clipboardPermissions = ["clipboardReadWrite", "clipboardSanitizedWrite"];

	private readonly ChromeDriver _driver;

	public PhoneBrowser()
	{
		ChromeOptions options = new() { AcceptInsecureCertificates = true };
		options.AddArgument("--ignore-certificate-errors");
		options.AddArgument("--headless=new");
		options.AddArgument("--disable-gpu");
		// A fresh profile asks for the network time, and the answer fails the requests that are still waiting.
		options.AddArgument("--disable-features=NetworkTimeServiceQuerying");
		_driver = new ChromeDriver(options);
		_driver.ExecuteCdpCommand("Emulation.setDeviceMetricsOverride", new Dictionary<string, object?>(StringComparer.Ordinal)
		{
			["width"] = WIDTH,
			["height"] = HEIGHT,
			["deviceScaleFactor"] = 1,
			["mobile"] = true,
		});
	}

	public void Open(Uri address) => _driver.Navigate().GoToUrl(address);

	public static By TestId(string id) => By.CssSelector($"[data-testid='{id}']");

	public IWebElement WaitFor(By element) => Wait().Until(driver => driver.FindElement(element));

	// The page is prerendered before it can act, so a click may reach a button that nothing listens to yet.
	public void ClickUntil(By element, Func<IWebDriver, bool> done) => Wait().Until(driver =>
	{
		if (done(driver))
		{
			return true;
		}

		driver.FindElements(element).FirstOrDefault()?.Click();
		Thread.Sleep(500);

		return done(driver);
	});

	public string Text(By element) => Wait().Until(driver => driver.FindElement(element).Text);

	public string Value(By element) => WaitFor(element).GetDomProperty("value")!;

	public IReadOnlyList<string> TooWide() =>
		[.. ((ReadOnlyCollection<object>)((IJavaScriptExecutor)_driver).ExecuteScript(TOO_WIDE)!).Cast<string>()];

	public void AllowClipboard(Uri origin) => _driver.ExecuteCdpCommand("Browser.grantPermissions", new Dictionary<string, object?>(StringComparer.Ordinal)
	{
		["origin"] = origin.GetLeftPart(UriPartial.Authority),
		["permissions"] = _clipboardPermissions,
	});

	public string Clipboard() => (string)_driver.ExecuteAsyncScript("navigator.clipboard.readText().then(arguments[arguments.length - 1]);")!;

	public void WaitUntil(Func<bool> condition) => Wait().Until(_ => condition());

	public void Dispose()
	{
		_driver.Quit();
		_driver.Dispose();
	}

	private WebDriverWait Wait()
	{
		WebDriverWait wait = new(_driver, TimeSpan.FromSeconds(30));
		wait.IgnoreExceptionTypes(typeof(NoSuchElementException), typeof(StaleElementReferenceException), typeof(ElementClickInterceptedException), typeof(ElementNotInteractableException));

		return wait;
	}
}
