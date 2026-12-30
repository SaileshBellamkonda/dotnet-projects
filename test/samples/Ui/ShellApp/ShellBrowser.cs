// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

using OpenQA.Selenium.Chrome;
using OpenQA.Selenium.Interactions;
using INetwork = OpenQA.Selenium.INetwork;

namespace GoldBull.Ui.ShellApp.Selenium;

/// <summary>
/// A headless Chrome on the sample, with the waits and the elements of the shell that the tests use.
/// </summary>
/// <remarks>
/// <para>
/// A page is shown before it is interactive, so everything that acts on it either waits for the marker of the reports page
/// or repeats until it has an effect.
/// </para>
/// <para>
/// A wait that gives up says more than that it did: its message carries a <see cref="ShellFailureReport"/> of what the
/// browser showed and logged and of whether the host answered. Nothing of it is collected while the waits succeed.
/// </para>
/// <para>
/// In some runs a browser that has just started fails the downloads of the first page: about half a second after the
/// browser was created, its log holds <c>net::ERR_CERT_VERIFIER_CHANGED</c> or <c>net::ERR_FAILED</c> for the files of the
/// framework, and a page that lost them never becomes interactive. A fresh browser profile asks for the network time and
/// rebuilds its certificate verifier with the answer, so the browser starts without that query. Loading the page again
/// recovered it every time, and other things may make the browser rebuild the verifier, so the wait for the interactive
/// reports page still does that when the log says that a file of the framework or of a package failed to download since
/// the page was asked for, a few times at most, as the user of such a page would.
/// </para>
/// </remarks>
internal sealed partial class ShellBrowser : IDisposable
{
	private const int MAXIMUM_KEY_PRESSES = 20;
	private const int MAXIMUM_RELOADS_AFTER_FAILED_DOWNLOADS = 3;

	// The state of the page as the report needs it: the document, the marker of the reports page, the status of the page
	// and the framework files, which are what a page that never becomes interactive is waiting for.
	private const string PAGE_STATE_SCRIPT =
		"""
		const marker = document.getElementById('reports-renderer');
		const navigation = performance.getEntriesByType('navigation')[0];
		const framework = performance.getEntriesByType('resource')
			.filter(entry => /\/_(framework|blazor)\//.test(entry.name))
			.sort((a, b) => b.duration - a.duration);
		return JSON.stringify({
			readyState: document.readyState,
			marker: marker ? { interactive: marker.getAttribute('data-interactive'), text: marker.textContent } : null,
			navigationStatus: navigation ? navigation.responseStatus : null,
			frameworkFiles: framework.length,
			frameworkFilesRefused: framework.filter(entry => entry.responseStatus === 0 || entry.responseStatus >= 400).length,
			slowestFrameworkFiles: framework.slice(0, 5).map(entry => `${entry.name.split('/').pop()}: ${Math.round(entry.duration)} ms, status ${entry.responseStatus}`),
		});
		""";

	// Long: the first page of the WebAssembly render mode downloads and starts the runtime.
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(90);
	private static readonly TimeSpan _attemptTimeout = TimeSpan.FromSeconds(5);

	// What the report waits for a browser that may be hung to answer, for each thing it asks.
	private static readonly TimeSpan _reportReadTimeout = TimeSpan.FromSeconds(5);

	private readonly ChromeDriver _driver;
	private readonly Uri _baseAddress;
	private readonly ShellAppHost _host;
	private readonly Stopwatch _running = Stopwatch.StartNew();
	private readonly DateTime _startedAt = DateTime.UtcNow;

	// The driver hands over each entry of the log of the browser once, so the entries are kept here.
	private readonly List<ShellFailureReport.ConsoleEntry> _console = [];
	private int _consoleChecked;
	private long? _navigationStarted;

	/// <summary>Starts a browser.</summary>
	/// <param name="host">The host of the sample, whose address the browser loads and which the report of a failed wait asks.</param>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "The driver owns the service and disposes it with itself.")]
	public ShellBrowser(ShellAppHost host)
	{
		ArgumentNullException.ThrowIfNull(host);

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
		// Qualified: the logging of the host has a LogLevel of its own. The entries are only read for the report of a failure.
		options.SetLoggingPreference(LogType.Browser, OpenQA.Selenium.LogLevel.All);

		_driver = new ChromeDriver(ChromeDriverService.CreateDefaultService(), options, TimeSpan.FromMinutes(3));
		_baseAddress = host.BaseAddress;
		_host = host;
	}

	/// <summary>The button that signs out or shows who is signed in.</summary>
	public static By AccountButton { get; } = By.CssSelector("header button[aria-label^='Account of']");

	/// <summary>The link of the product name, which leads to the start page.</summary>
	public static By BrandLink { get; } = By.CssSelector("a.ui-shell-brand");

	/// <summary>The button that opens and closes the navigation.</summary>
	public static By NavigationToggle { get; } = By.CssSelector("[data-testid='nav-toggle']");

	/// <summary>The navigation entry of the reports page.</summary>
	public static By ReportsLink { get; } = By.CssSelector("nav[aria-label='Main'] a[href='reports']");

	/// <summary>The way in of the anonymous user: a button, or a link on a page without a circuit.</summary>
	public static By SignInButton { get; } = By.XPath("//header//*[self::button or self::a][contains(normalize-space(.), 'Sign in')]");

	/// <summary>The button of the appearance panel.</summary>
	public static By AppearanceButton { get; } = By.CssSelector("[data-testid='appearance-trigger']");

	/// <summary>Gets a drop-down of the open appearance panel.</summary>
	/// <param name="choice">What it chooses: <c>mode</c>, <c>scheme</c>, <c>style</c>, <c>base</c> or <c>radius</c>.</param>
	/// <returns>The locator.</returns>
	public static By AppearanceDropDown(string choice) => By.CssSelector($"[data-testid='appearance-{choice}']");

	/// <summary>Gets an entry of an open drop-down of the appearance panel.</summary>
	/// <param name="choice">What the drop-down chooses.</param>
	/// <param name="value">The value of the entry.</param>
	/// <returns>The locator.</returns>
	public static By AppearanceEntry(string choice, string value) => By.CssSelector($"[data-testid='appearance-{choice}-{value}']");

	/// <summary>
	/// Gets how many times a wait loaded the page again because the browser had failed to download a file of it. Each reload
	/// is also written to the <see cref="TestReport"/>, with the files that failed, and the count of the run is its last line.
	/// </summary>
	public int ReloadsAfterFailedDownloads { get; private set; }

	/// <summary>Gets the path and query of the current address.</summary>
	public string Path => new Uri(_driver.Url).PathAndQuery;

	/// <summary>Gets the element that has the keyboard focus.</summary>
	public IWebElement ActiveElement => _driver.SwitchTo().ActiveElement();

	/// <summary>Gets the background colour of the page, as computed by the browser.</summary>
	public string BackgroundColor => (string)Script("return getComputedStyle(document.body).backgroundColor;")!;

	/// <summary>Gets whether the toggle says that the navigation is open.</summary>
	public bool IsNavigationOpen => string.Equals(_driver.FindElement(NavigationToggle).GetDomAttribute("aria-expanded"), "true", StringComparison.Ordinal);

	/// <summary>Gets whether the page is wider than the window.</summary>
	public bool ScrollsSideways => (bool)Script("return document.documentElement.scrollWidth > window.innerWidth;")!;

	/// <summary>Gets the cookies of the current address, including those a script cannot read.</summary>
	public IReadOnlyList<OpenQA.Selenium.Cookie> Cookies => _driver.Manage().Cookies.AllCookies;

	/// <summary>Gets an entry of an open menu.</summary>
	/// <param name="text">The text of the entry.</param>
	/// <returns>The locator.</returns>
	public static By MenuItem(string text) => By.XPath($"//*[@role='menu']//*[starts-with(@role, 'menuitem')][contains(normalize-space(.), '{text}')]");

	/// <summary>Loads an address of the sample.</summary>
	/// <param name="path">The path, with query.</param>
	/// <returns>A task that completes once the page has loaded.</returns>
	public Task OpenAsync(string path)
	{
		MarkConsoleSeen();
		_navigationStarted = Stopwatch.GetTimestamp();

		return _driver.Navigate().GoToUrlAsync(new Uri(_baseAddress, path));
	}

	/// <summary>Loads the current address again.</summary>
	/// <returns>A task that completes once the page has loaded.</returns>
	public Task ReloadAsync()
	{
		MarkConsoleSeen();
		_navigationStarted = Stopwatch.GetTimestamp();

		return _driver.Navigate().RefreshAsync();
	}

	/// <summary>Runs a script in the page.</summary>
	/// <param name="script">The script.</param>
	/// <returns>What it returns.</returns>
	public object? Script(string script) => _driver.ExecuteScript(script);

	/// <summary>Reads the current address again with the cookies of the browser, as a script of the page can.</summary>
	/// <returns>The document as the server sends it, before any script changed it.</returns>
	public string FetchCurrentDocument()
		=> (string)_driver.ExecuteAsyncScript(
			"""
			const done = arguments[arguments.length - 1];
			fetch(location.href, { credentials: 'same-origin' }).then(response => response.text()).then(done, error => done(String(error)));
			""")!;

	/// <summary>Gets the text of an element.</summary>
	/// <param name="locator">The element.</param>
	/// <returns>Its visible text.</returns>
	public string Text(By locator) => _driver.FindElement(locator).Text;

	/// <summary>Gets the value of an attribute of an element.</summary>
	/// <param name="locator">The element.</param>
	/// <param name="attribute">The attribute.</param>
	/// <returns>The value, or <see langword="null"/> when the element lacks it.</returns>
	public string? Attribute(By locator, string attribute) => _driver.FindElement(locator).GetDomAttribute(attribute);

	/// <summary>
	/// Makes every request for an address that matches fail, as it does for a network that cannot reach it: the browser
	/// reports a network error and nothing is sent.
	/// </summary>
	/// <param name="patterns">The addresses, in which <c>*</c> stands for any text.</param>
	public void BlockRequestsTo(params string[] patterns)
	{
		ArgumentNullException.ThrowIfNull(patterns);

		_driver.ExecuteCdpCommand("Network.enable", new Dictionary<string, object?>(StringComparer.Ordinal));
		_driver.ExecuteCdpCommand("Network.setBlockedURLs", new Dictionary<string, object?>(StringComparer.Ordinal) { ["urls"] = patterns });
	}

	/// <summary>
	/// Answers every request for an address that matches with a stand-in, as a server that can be reached would, so that
	/// nothing is asked of the real one. The browser pauses each request and the test supplies the answer.
	/// </summary>
	/// <param name="matches">Whether a request for an address is one to answer.</param>
	/// <param name="answer">The stand-in for the address.</param>
	/// <returns>A task that completes once the browser pauses requests.</returns>
	public async Task AnswerRequestsAsync(Func<string, bool> matches, Func<string, HttpResponseData> answer)
	{
		ArgumentNullException.ThrowIfNull(matches);
		ArgumentNullException.ThrowIfNull(answer);

		INetwork network = _driver.Manage().Network;
		network.AddRequestHandler(new NetworkRequestHandler
		{
			RequestMatcher = request => matches(request.Url ?? string.Empty),
			ResponseSupplier = request => answer(request.Url ?? string.Empty),
		});
		await network.StartMonitoring().ConfigureAwait(false);
	}

	/// <summary>Gets the addresses that the page has requested and received an answer for, as the browser timed them.</summary>
	/// <returns>The addresses, in the order they were requested.</returns>
	public IReadOnlyList<string> RequestedAddresses()
		=> [.. ((IEnumerable<object>)Script("return performance.getEntriesByType('resource').map(entry => entry.name);")!).Cast<string>()];

	/// <summary>
	/// Asks the browser to load the faces of font families, as a page does that uses them, and says what became of each.
	/// </summary>
	/// <param name="families">The names of the families.</param>
	/// <returns>For each family, the states of the faces the browser has for it: <c>loaded</c> for one that is usable; none for a family without a face.</returns>
	public IReadOnlyDictionary<string, IReadOnlyList<string>> LoadFonts(params string[] families)
	{
		ArgumentNullException.ThrowIfNull(families);

		string json = (string)_driver.ExecuteAsyncScript(
			"""
			const done = arguments[arguments.length - 1];
			Promise.all(arguments[0].map(family => document.fonts.load(`1em "${family}"`).then(
				faces => [family, faces.map(face => face.status)],
				error => [family, ['error: ' + error]]))).then(results => done(JSON.stringify(results)));
			""",
			new object[] { families })!;
		using JsonDocument document = JsonDocument.Parse(json);

		return document.RootElement.EnumerateArray().ToDictionary(
			static entry => entry[0].GetString()!,
			static entry => (IReadOnlyList<string>)[.. entry[1].EnumerateArray().Select(static status => status.GetString()!)],
			StringComparer.Ordinal);
	}

	/// <summary>Gives the page the size of a window, narrower than a headless window itself can be.</summary>
	/// <param name="width">The width in CSS pixels.</param>
	/// <param name="height">The height in CSS pixels.</param>
	public void SetViewport(int width, int height)
		=> _driver.ExecuteCdpCommand("Emulation.setDeviceMetricsOverride", new Dictionary<string, object?>(StringComparer.Ordinal)
		{
			["width"] = width,
			["height"] = height,
			["deviceScaleFactor"] = 1,
			["mobile"] = false,
		});

	/// <inheritdoc/>
	public void Dispose()
	{
		RunSummary.CountBrowser();
		_driver.Quit();
		_driver.Dispose();
	}

	// A page that lost its framework files to a failed download cannot be used, and nothing makes it recover: load it again,
	// as its user would. The log says what happened, and only an entry that is new since the page was asked for counts. The
	// files come from this machine, so an error of the network stack of the browser, as opposed to a status of the server, is
	// not the sample's doing.
	private void ReloadAfterFailedDownloads(bool enabled)
	{
		if (!enabled || ReloadsAfterFailedDownloads >= MAXIMUM_RELOADS_AFTER_FAILED_DOWNLOADS)
		{
			return;
		}

		try
		{
			List<ShellFailureReport.ConsoleEntry> console = ReadConsole();
			string origin = _baseAddress.GetLeftPart(UriPartial.Authority);
			string[] failedFiles = [.. console.Skip(_consoleChecked).Where(entry => entry.IsFailedDownloadFrom(origin)).Select(static entry => entry.Message)];
			_consoleChecked = console.Count;

			if (failedFiles.Length > 0)
			{
				ReloadsAfterFailedDownloads++;
				RunSummary.CountReload();
				// The reload leaves no other trace when the page recovers; a run that names a report file shows how often it fired.
				TestReport.Write($"Reloaded after failed downloads in {TestContext.Current.Test?.TestDisplayName ?? "(no test)"}: {DescribeFiles(failedFiles)}");
				_navigationStarted = Stopwatch.GetTimestamp();
				_driver.Navigate().Refresh();
			}
		}
		catch (WebDriverException)
		{
			// Only a way out of a page that cannot be used: the wait goes on, and reports what it finds when it gives up.
		}
	}

	// Reads something from the browser on a thread of the pool, so that the wait for it can be given up.
	[SuppressMessage("Usage", "VSTHRD002:Avoid problematic synchronous waits",
		Justification = "A report must not wait for a browser that is hung: the read runs on a thread of the pool and the wait for it is bounded.")]
	private static T Read<T>(Func<T> read, Func<string, T> unavailable, ref bool answers)
	{
		if (!answers)
		{
			return unavailable("not asked: the browser did not answer before");
		}

		Task<T> task = Task.Run(read);

		try
		{
			if (task.Wait(_reportReadTimeout))
			{
				return task.Result;
			}

			answers = false;

			return unavailable($"the browser did not answer within {_reportReadTimeout.TotalSeconds:0} s");
		}
		catch (AggregateException exception) when (exception.InnerException is not null)
		{
			string message = exception.InnerException.Message.ReplaceLineEndings("\n").Split('\n')[0];

			return unavailable($"{exception.InnerException.GetType().Name}: {message}");
		}
	}

	// Whether the effect of a click shows soon; when not, the caller clicks again.
	private bool Holds(Func<bool> effect)
	{
		WebDriverWait wait = new(_driver, _attemptTimeout);
		wait.IgnoreExceptionTypes(typeof(StaleElementReferenceException), typeof(NoSuchElementException));

		try
		{
			return wait.Until(_ =>
			{
				try
				{
					return effect();
				}
				catch (UnknownErrorException exception) when (IsNodeOfAnotherDocument(exception))
				{
					// The page replaced its document under the read: look again, as for a stale element.
					return false;
				}
			});
		}
		catch (WebDriverTimeoutException)
		{
			return false;
		}
	}
}
