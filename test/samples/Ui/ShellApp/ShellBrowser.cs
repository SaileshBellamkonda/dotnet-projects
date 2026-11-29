// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

using OpenQA.Selenium.Chrome;
using OpenQA.Selenium.Interactions;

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
internal sealed class ShellBrowser : IDisposable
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

	/// <summary>Gets whether an element is in the page, shown or not.</summary>
	/// <param name="locator">The element.</param>
	/// <returns><see langword="true"/> when one is there.</returns>
	public bool Exists(By locator) => _driver.FindElements(locator).Count > 0;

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
		catch (UnknownErrorException exception) when (IsNodeOfAnotherDocument(exception))
		{
			return false;
		}
	}

	/// <summary>
	/// Gets whether the driver failed a read because a navigation of the page replaced the document while the element was
	/// read, which it reports as an unknown error and not as a stale element.
	/// </summary>
	/// <param name="exception">The error of the driver.</param>
	/// <returns><see langword="true"/> when the message says that the node does not belong to the document.</returns>
	/// <remarks>
	/// A known behaviour of the classic protocol of chromedriver, which a client copes with by reading again: the element is
	/// gone, as with a stale one. Other unknown errors, such as a lost context, say something else and are not treated so.
	/// </remarks>
	public static bool IsNodeOfAnotherDocument(UnknownErrorException exception)
	{
		ArgumentNullException.ThrowIfNull(exception);

		return exception.Message.Contains("Node with given id does not belong to the document", StringComparison.Ordinal);
	}

	/// <summary>Waits until something holds.</summary>
	/// <param name="condition">What has to hold.</param>
	/// <param name="what">Said when it never does.</param>
	/// <param name="reloadAfterFailedDownloads">
	/// Whether the page is loaded again, a few times at most, while the condition does not hold and the browser has failed to
	/// download a file of the framework or of a package since the page was asked for; for the wait for a page that has to
	/// become interactive.
	/// </param>
	/// <remarks>When it never holds, the message of the failure carries a <see cref="ShellFailureReport"/>.</remarks>
	public void WaitUntil(Func<bool> condition, string what, bool reloadAfterFailedDownloads = false)
	{
		WebDriverWait wait = new(_driver, _timeout) { Message = $"Waiting for {what}." };
		wait.IgnoreExceptionTypes(typeof(StaleElementReferenceException), typeof(NoSuchElementException));

		try
		{
			wait.Until(_ =>
			{
				try
				{
					if (condition())
					{
						return true;
					}
				}
				catch (Exception exception) when (exception is StaleElementReferenceException or NoSuchElementException)
				{
					// The wait ignores these and tries again; first it makes sure that the page has the files it needs.
					ReloadAfterFailedDownloads(reloadAfterFailedDownloads);

					throw;
				}
				catch (UnknownErrorException exception) when (IsNodeOfAnotherDocument(exception))
				{
					// The page replaced its document under the read: look again, as for a stale element.
				}
				ReloadAfterFailedDownloads(reloadAfterFailedDownloads);

				return false;
			});
		}
		// A wait inside another one has reported already, and the outer one does not report it again.
		catch (WebDriverTimeoutException exception) when (!exception.Message.Contains(ShellFailureReport.HEADING, StringComparison.Ordinal))
		{
			throw new WebDriverTimeoutException($"{exception.Message}{Environment.NewLine}{DescribeFailure()}", exception);
		}
	}

	/// <summary>Waits for the heading of a page.</summary>
	/// <param name="title">The heading.</param>
	public void WaitForHeading(string title)
		=> WaitUntil(
			() => _driver.FindElements(By.TagName("h1")).Any(heading => string.Equals(heading.Text, title, StringComparison.Ordinal)),
			$"the heading '{title}'");

	/// <summary>Waits until the reports page is interactive in the expected render mode.</summary>
	/// <param name="renderMode">The render mode.</param>
	public void WaitForInteractiveReports(UiRenderMode renderMode)
		=> WaitUntil(
			() =>
			{
				IWebElement marker = _driver.FindElement(By.Id("reports-renderer"));

				return string.Equals(marker.GetDomAttribute("data-interactive"), "true", StringComparison.Ordinal)
					&& string.Equals(marker.Text, renderMode.ToString(), StringComparison.Ordinal);
			},
			$"the interactive reports page, rendered by {renderMode}",
			reloadAfterFailedDownloads: true);

	/// <summary>Clicks an element once it takes the click.</summary>
	/// <param name="locator">The element.</param>
	public void Click(By locator) => WaitUntil(() => TryClick(locator), $"a click on {locator}");

	/// <summary>
	/// Clicks an element until the expected effect shows, for an element that may be on a page that is not interactive
	/// yet. Only for a click that does not undo itself when repeated.
	/// </summary>
	/// <param name="locator">The element.</param>
	/// <param name="effect">What the click leads to.</param>
	/// <param name="what">Said when it never does.</param>
	public void ClickUntil(By locator, Func<bool> effect, string what)
		=> WaitUntil(
			() =>
			{
				if (effect())
				{
					return true;
				}

				return TryClick(locator) && Holds(effect);
			},
			what);

	/// <summary>Opens a menu by its button.</summary>
	/// <param name="button">The button of the menu.</param>
	/// <param name="item">The text of an entry that shows that the menu is open.</param>
	public void OpenMenu(By button, string item) => ClickUntil(button, () => IsShown(MenuItem(item)), $"the menu entry '{item}'");

	/// <summary>Chooses a colour mode in the appearance panel, waits until the shell has kept the choice and closes the panel.</summary>
	/// <param name="mode">The name of the mode.</param>
	public void ChooseMode(string mode)
	{
		By dropDown = AppearanceDropDown("mode");
		By entry = AppearanceEntry("mode", mode);
		WaitUntil(
			() =>
			{
				if (!IsShown(entry))
				{
					if (!IsShown(dropDown))
					{
						ClickUntil(AppearanceButton, () => IsShown(dropDown), "the appearance panel");
					}

					ClickUntil(dropDown, () => IsShown(entry), $"the mode '{mode}' of the drop-down");
				}

				// Chosen before the shell's script has loaded, a choice is shown but not kept: then choose again.
				return TryClick(entry) && Holds(() => IsModeKept(mode));
			},
			$"the mode '{mode}'");
		WaitUntil(
			() =>
			{
				if (!IsShown(dropDown))
				{
					return true;
				}

				// A page rendered on the server hands the focus back a round trip after the choice, and Escape needs it.
				Press(Keys.Escape);

				return Holds(() => !IsShown(dropDown));
			},
			"the appearance panel to close");
		// The colours of the controls change over a moment, and a scan in the middle of it reads neither mode.
		WaitUntil(
			() => (bool)Script("return !document.getAnimations().some(animation => animation instanceof CSSTransition);")!,
			"the colours to settle");
	}

	/// <summary>Gets whether the shell keeps a colour mode.</summary>
	/// <param name="mode">The name of the mode, as the menu has it.</param>
	/// <returns><see langword="true"/> when the cookie holds it.</returns>
	public bool IsModeKept(string mode)
		=> Uri.UnescapeDataString((string)Script("return document.cookie;")!)
			.Contains($"\"mode\":\"{mode}\"", StringComparison.OrdinalIgnoreCase);

	/// <summary>Presses a key on the focused element.</summary>
	/// <param name="key">One of <see cref="Keys"/>.</param>
	public void Press(string key) => new Actions(_driver).SendKeys(key).Perform();

	/// <summary>
	/// Moves the focus with Tab, and then back with Shift+Tab, until it is where expected: wherever the focus starts, the
	/// element is before or after it.
	/// </summary>
	/// <param name="isTarget">Whether an element is the expected one.</param>
	/// <param name="what">Said when it is never reached.</param>
	public void TabTo(Func<IWebElement, bool> isTarget, string what)
	{
		if (!MovesFocusTo(() => Press(Keys.Tab), isTarget)
			&& !MovesFocusTo(() => new Actions(_driver).KeyDown(Keys.Shift).SendKeys(Keys.Tab).KeyUp(Keys.Shift).Perform(), isTarget))
		{
			Assert.Fail($"Neither Tab nor Shift+Tab reached {what}.");
		}
	}

	/// <summary>Presses the down arrow in an open menu until the entry with a text has the focus.</summary>
	/// <param name="item">The text of the entry.</param>
	public void ArrowDownTo(string item)
	{
		bool IsEntry(IWebElement element) => string.Equals(element.Text.Trim(), item, StringComparison.Ordinal);

		// A page rendered on the server moves the focus a round trip after the key. The next press waits for the move: keys
		// pressed ahead of it carry the focus past the entry unseen.
		void Step()
		{
			IWebElement before = ActiveElement;
			Press(Keys.ArrowDown);
			Holds(() => !ActiveElement.Equals(before));
		}

		// The menu puts the focus on its first entry itself.
		if (!Holds(() => IsEntry(ActiveElement)) && !MovesFocusTo(Step, IsEntry))
		{
			Assert.Fail($"The down arrow never reached '{item}'.");
		}
	}

	/// <summary>Asks for pages without motion, as a system does that has its animations turned off.</summary>
	public void PreferReducedMotion()
		=> _driver.ExecuteCdpCommand("Emulation.setEmulatedMedia", new Dictionary<string, object?>(StringComparer.Ordinal)
		{
			["features"] = new object[]
			{
				new Dictionary<string, object?>(StringComparer.Ordinal) { ["name"] = "prefers-reduced-motion", ["value"] = "reduce" },
			},
		});

	/// <summary>Clicks an element and watches, frame by frame, where the surface that this opens is painted.</summary>
	/// <param name="trigger">The CSS selector of the element to click.</param>
	/// <param name="surface">The CSS selector of what the click opens.</param>
	/// <returns>The box of the surface in every frame of the next second and a half in which it could be seen.</returns>
	public IReadOnlyList<System.Drawing.Rectangle> ClickAndWatch(string trigger, string surface)
	{
		string json = (string)_driver.ExecuteAsyncScript(
			"""
			const [trigger, selector] = arguments;
			const done = arguments[arguments.length - 1];
			const boxes = [];
			const start = performance.now();
			const read = () => {
				const surface = document.querySelector(selector);
				if (surface && Number(getComputedStyle(surface).opacity) > 0) {
					const box = surface.getBoundingClientRect();
					boxes.push([box.x, box.y, box.width, box.height].map(Math.round));
				}
			};
			// Read after each frame is on the screen.
			const frame = () => {
				if (performance.now() - start > 1500) {
					done(JSON.stringify(boxes));
					return;
				}
				setTimeout(read, 0);
				requestAnimationFrame(frame);
			};
			requestAnimationFrame(frame);
			document.querySelector(trigger).click();
			""",
			trigger,
			surface)!;
		using JsonDocument document = JsonDocument.Parse(json);

		return [.. document.RootElement.EnumerateArray().Select(static box => new System.Drawing.Rectangle(box[0].GetInt32(), box[1].GetInt32(), box[2].GetInt32(), box[3].GetInt32()))];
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

	/// <summary>
	/// Collects what the browser shows and logs and whether the host answers, as the message of a wait that gave up carries it.
	/// </summary>
	/// <returns>The text of a <see cref="ShellFailureReport"/>.</returns>
	/// <remarks>
	/// The host is asked first: that does not depend on the browser, which may be too busy or hung to answer. Each thing asked
	/// of the browser has a time of its own, and once the browser has not answered, nothing more is asked of it.
	/// </remarks>
	public string DescribeFailure()
	{
		IReadOnlyList<ShellFailureReport.HostProbe> probes = _host.Probe();
		bool answers = true;

		return new ShellFailureReport
		{
			HostRunning = _host.Running,
			HostStarted = _host.StartDuration,
			BrowserRunning = _running.Elapsed,
			SinceNavigation = _navigationStarted is { } started ? Stopwatch.GetElapsedTime(started) : null,
			Reloads = ReloadsAfterFailedDownloads,
			HostProbes = probes,
			Url = Read(() => _driver.Url, static problem => $"({problem})", ref answers),
			Title = Read(() => _driver.Title, static problem => $"({problem})", ref answers),
			PageState = Read(() => (string)Script(PAGE_STATE_SCRIPT)!, static problem => $"({problem})", ref answers),
			BodyText = Read(() => _driver.FindElement(By.TagName("body")).Text, static problem => $"({problem})", ref answers),
			ConsoleEntries = Read<IReadOnlyList<ShellFailureReport.ConsoleEntry>>(
				() => [.. ReadConsole()],
				static problem => [new ShellFailureReport.ConsoleEntry("unavailable", problem)],
				ref answers),
		}.Format();
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		RunSummary.CountBrowser();
		_driver.Quit();
		_driver.Dispose();
	}

	// Takes up what the browser has logged since the last time.
	private List<ShellFailureReport.ConsoleEntry> ReadConsole()
	{
		foreach (LogEntry entry in _driver.Manage().Logs.GetLog(LogType.Browser))
		{
			_console.Add(new ShellFailureReport.ConsoleEntry(entry.Level.ToString(), entry.Message, AsUtc(entry.Timestamp) - _startedAt));
		}

		return _console;
	}

	// What the browser logged until now does not tell about the page that is asked for next.
	private void MarkConsoleSeen()
	{
		try
		{
			_consoleChecked = ReadConsole().Count;
		}
		catch (WebDriverException)
		{
			// Only a way to not take an old entry for a new one; with it unread, the next look may be too eager, not too late.
		}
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

	// The first few files that failed, as the line of the report names them.
	private static string DescribeFiles(string[] files)
	{
		const int MAXIMUM = 5;

		return files.Length <= MAXIMUM
			? string.Join("; ", files)
			: $"{string.Join("; ", files.Take(MAXIMUM))}; and {files.Length - MAXIMUM} more";
	}

	// The time of an entry of the log is a moment since the epoch, which the driver may hand over as local time.
	private static DateTime AsUtc(DateTime time) => time.Kind == DateTimeKind.Local ? time.ToUniversalTime() : DateTime.SpecifyKind(time, DateTimeKind.Utc);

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

	private bool MovesFocusTo(Action step, Func<IWebElement, bool> isTarget)
	{
		for (int press = 0; press < MAXIMUM_KEY_PRESSES; press++)
		{
			step();

			try
			{
				if (isTarget(ActiveElement))
				{
					return true;
				}
			}
			catch (StaleElementReferenceException)
			{
				// Rendered anew under the focus; the next press moves on.
			}
		}

		return false;
	}

	private bool TryClick(By locator)
	{
		try
		{
			_driver.FindElement(locator).Click();
			return true;
		}
		catch (Exception exception) when (exception is NoSuchElementException
			or StaleElementReferenceException
			or ElementClickInterceptedException
			or ElementNotInteractableException
			|| exception is UnknownErrorException unknown && IsNodeOfAnotherDocument(unknown))
		{
			return false;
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
