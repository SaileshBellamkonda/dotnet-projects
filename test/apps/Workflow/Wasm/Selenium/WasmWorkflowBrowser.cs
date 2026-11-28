// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

using OpenQA.Selenium.Interactions;

namespace GoldBull.Apps.Workflow.Wasm.Selenium;

/// <summary>
/// A headless Chrome on the host in the WebAssembly render mode, with the waits and the elements of the shell and of the workflow screens that the
/// tests use.
/// </summary>
/// <remarks>
/// <para>
/// <strong>A page is shown before it is interactive.</strong> The host renders it ahead, and the runtime takes it over
/// once downloaded, replacing what was prerendered: an element found, or a value typed, in that window is lost. Everything
/// that acts on a page therefore either waits for a marker that only an interactive page has (the run graph's
/// <c>data-ready</c>) or repeats until the action has its effect, and never repeats an action that undoes itself.
/// </para>
/// <para>
/// Elements are found by what a user knows: the label of a field, the name of a button, the name a node of the run graph
/// states, an <c>href</c>. A wait that times out says what it waited for, where the browser was, what the page said and
/// what its console wrote.
/// </para>
/// </remarks>
internal sealed class WasmWorkflowBrowser : IDisposable
{
	private const int MAXIMUM_KEY_PRESSES = 80;
	private const int PAGE_TEXT_LIMIT = 1200;
	private const int MAXIMUM_STALE_READS = 10;
	private const int STALE_READ_PAUSE_MILLISECONDS = 100;

	// Long: the first page downloads and starts the runtime.
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(90);
	private static readonly TimeSpan _attemptTimeout = TimeSpan.FromSeconds(5);

	private readonly IWebDriver _driver;
	private readonly Uri _baseAddress;

	/// <summary>Starts a browser.</summary>
	/// <param name="baseAddress">The address of the host.</param>
	/// <param name="viewport">The size of its page.</param>
	/// <param name="downloadDirectory">The directory a download is saved to, or <see langword="null"/> for the default of the browser.</param>
	public WasmWorkflowBrowser(Uri baseAddress, BrowserViewport viewport = BrowserViewport.Desktop, string? downloadDirectory = null)
	{
		ArgumentNullException.ThrowIfNull(baseAddress);

		_baseAddress = baseAddress;
		_driver = WasmBrowserDriverFactory.Create(viewport, downloadDirectory);
	}

	/// <summary>Gets the drop-down of the header that chooses the task hub.</summary>
	public static By HubSwitcher { get; } = By.CssSelector("[data-testid='wf-hub-choice']");

	/// <summary>Gets the choice of one hub in the open drop-down of the task hubs.</summary>
	/// <param name="hub">The name of the hub.</param>
	/// <returns>The locator of the option.</returns>
	public static By HubOption(string hub) => By.CssSelector($"[data-testid='wf-hub-option-{hub}']");

	/// <summary>Gets the button of the appearance panel.</summary>
	public static By AppearanceButton { get; } = By.CssSelector("[data-testid='appearance-trigger']");

	/// <summary>Gets the button that opens and closes the navigation.</summary>
	public static By NavigationToggle { get; } = By.CssSelector("[data-testid='nav-toggle']");

	/// <summary>Gets the button of the command palette.</summary>
	public static By PaletteButton { get; } = By.CssSelector("[data-testid='palette-trigger']");

	/// <summary>Gets the command palette while it is open.</summary>
	public static By OpenPalette { get; } = By.CssSelector("[role='dialog'].ui-shell-palette");

	/// <summary>Gets a spinner, which a page shows while it reads what it is for.</summary>
	public static By Spinner { get; } = By.CssSelector("[data-testid='ui-state-spinner'], [role='status'][aria-label^='Loading']");

	/// <summary>Gets the graph of a run once its script has taken it over, which only an interactive page has.</summary>
	public static By ReadyGraph { get; } = By.CssSelector("[data-testid='wf-graph'][data-ready='true']");

	/// <summary>Gets the input of the step that is selected.</summary>
	public static By StepInput { get; } = By.CssSelector(".wf-step-input");

	/// <summary>Gets the state that the page of an entity shows.</summary>
	public static By EntityState { get; } = By.CssSelector(".wf-entity-state");

	/// <summary>Gets the button that closes the panel of a step.</summary>
	public static By CloseStepButton { get; } = By.CssSelector("button[aria-label='Close step details']");

	/// <summary>Gets the text of the page the browser shows, without the frame of the shell.</summary>
	public string MainText => Stable(() => _driver.FindElement(By.TagName("main")).Text);

	/// <summary>Gets the path and query of the current address.</summary>
	public string Path => new Uri(_driver.Url).PathAndQuery;

	/// <summary>Gets the path of the current address.</summary>
	public string AbsolutePath => new Uri(_driver.Url).AbsolutePath;

	/// <summary>Gets the element that has the keyboard focus.</summary>
	public IWebElement ActiveElement => _driver.SwitchTo().ActiveElement();

	/// <summary>Gets the background colour of the page, as computed by the browser.</summary>
	public string BackgroundColor => (string)Script("return getComputedStyle(document.body).backgroundColor;")!;

	/// <summary>Gets the width of the page in CSS pixels.</summary>
	public int InnerWidth => Convert.ToInt32(Script("return window.innerWidth;"), CultureInfo.InvariantCulture);

	/// <summary>Gets whether the page is wider than the window.</summary>
	public bool ScrollsSideways => (bool)Script("return document.documentElement.scrollWidth > window.innerWidth;")!;

	/// <summary>Gets whether the toggle says that the navigation is open.</summary>
	public bool IsNavigationOpen => string.Equals(_driver.FindElement(NavigationToggle).GetDomAttribute("aria-expanded"), "true", StringComparison.Ordinal);

	/// <summary>Gets the drop-down of the colour mode in the open appearance panel.</summary>
	public static By AppearanceModeDropDown { get; } = By.CssSelector("[data-testid='appearance-mode']");

	/// <summary>Gets a colour mode of the open drop-down of the appearance panel.</summary>
	/// <param name="mode">The name of the mode: <c>System</c>, <c>Light</c> or <c>Dark</c>.</param>
	/// <returns>The locator.</returns>
	public static By AppearanceMode(string mode) => By.CssSelector($"[data-testid='appearance-mode-{mode}']");

	/// <summary>Gets a button by its whole text.</summary>
	/// <param name="text">The text of the button.</param>
	/// <returns>The locator.</returns>
	public static By Button(string text) => By.XPath($"//button[normalize-space(.)='{text}']");

	/// <summary>Gets a button of the open dialog by its whole text.</summary>
	/// <param name="text">The text of the button.</param>
	/// <returns>The locator.</returns>
	public static By DialogButton(string text) => By.XPath($"//*[@role='dialog']//button[normalize-space(.)='{text}']");

	/// <summary>Gets the navigation that shows the workflows a user walked through to an instance.</summary>
	public static By Trail { get; } = By.CssSelector("nav[aria-label='Workflow trail']");

	/// <summary>Gets the crumb of the list of instances, the first of the trail.</summary>
	public static By TrailList { get; } = By.CssSelector("[data-testid='wf-detail-back']");

	/// <summary>Gets the button of a long trail that shows the crumbs it leaves out.</summary>
	public static By ExpandTrailButton { get; } = By.CssSelector("[data-testid='wf-breadcrumb-expand']");

	/// <summary>Gets a crumb of the trail by the instance it leads to.</summary>
	/// <param name="instanceId">The id of the instance, which needs no escape.</param>
	/// <returns>The locator.</returns>
	public static By Crumb(string instanceId) => By.CssSelector($"nav[aria-label='Workflow trail'] a[href$='/instances/{instanceId}']");

	/// <summary>Gets what the trail reads, item by item without the separators; nothing on a page without one.</summary>
	public IReadOnlyList<string> Crumbs =>
	[
		.. ((ReadOnlyCollection<object>)Script(
			"""
			return Array.from(document.querySelectorAll("nav[aria-label='Workflow trail'] ol > li:not([aria-hidden='true'])"))
				.map(item => item.textContent.replace(/\s+/g, ' ').trim());
			""")!).Cast<string>(),
	];

	/// <summary>Waits until the trail reads as expected.</summary>
	/// <param name="crumbs">The items, without the separators.</param>
	public void WaitForCrumbs(params string[] crumbs)
	{
		ArgumentNullException.ThrowIfNull(crumbs);

		try
		{
			WaitUntil(() => Crumbs.SequenceEqual(crumbs, StringComparer.Ordinal), $"the trail '{string.Join(" > ", crumbs)}'");
		}
		catch (InvalidOperationException exception)
		{
			throw new InvalidOperationException($"{exception.Message}{Environment.NewLine}Trail: {string.Join(" > ", Crumbs)}", exception);
		}
	}

	/// <summary>Goes one entry back in the history of the tab, as the button of the browser does.</summary>
	public void Back() => _driver.Navigate().Back();

	/// <summary>Goes one entry forward in the history of the tab.</summary>
	public void Forward() => _driver.Navigate().Forward();

	/// <summary>Clicks an element with Control held, which on a link opens its address in another tab.</summary>
	/// <param name="locator">The element.</param>
	public void ClickWithControl(By locator)
		=> new Actions(_driver).KeyDown(Keys.Control).Click(_driver.FindElement(locator)).KeyUp(Keys.Control).Perform();

	/// <summary>Clicks an element with the middle button, which on a link opens its address in another tab.</summary>
	/// <param name="locator">The element.</param>
	public void ClickWithMiddleButton(By locator)
	{
		PointerInputDevice mouse = new(PointerKind.Mouse);
		ActionBuilder actions = new();
		actions.AddAction(mouse.CreatePointerMove(_driver.FindElement(locator), 0, 0, TimeSpan.Zero));
		actions.AddAction(mouse.CreatePointerDown(MouseButton.Middle));
		actions.AddAction(mouse.CreatePointerUp(MouseButton.Middle));
		((IActionExecutor)_driver).PerformActions(actions.ToActionSequenceList());
	}

	/// <summary>Gets whether the focus is on the first element that a locator finds.</summary>
	/// <param name="locator">The element.</param>
	/// <returns>Whether it is shown and has the focus.</returns>
	public bool HasFocus(By locator)
		=> IsShown(locator) && (bool)Script("return document.activeElement === arguments[0];", _driver.FindElement(locator))!;

	/// <summary>Stops the browser from loading the addresses that match, from now on; no pattern lets every address load again.</summary>
	/// <param name="patterns">Addresses, where <c>*</c> stands for any text.</param>
	public void BlockRequests(params string[] patterns)
	{
		OpenQA.Selenium.Chromium.ChromiumDriver chromium = (OpenQA.Selenium.Chromium.ChromiumDriver)_driver;
		chromium.ExecuteCdpCommand("Network.enable", new Dictionary<string, object?>(StringComparer.Ordinal));
		chromium.ExecuteCdpCommand("Network.setBlockedURLs", new Dictionary<string, object?>(StringComparer.Ordinal) { ["urls"] = patterns });
	}

	/// <summary>Gets a link by where it leads.</summary>
	/// <param name="href">The <c>href</c> as the markup has it, relative to the base of the application.</param>
	/// <returns>The locator.</returns>
	public static By LinkTo(string href) => By.CssSelector($"a[href$='{href}']");

	/// <summary>Gets a link of the navigation by where it leads.</summary>
	/// <param name="href">The <c>href</c> as the markup has it.</param>
	/// <returns>The locator.</returns>
	public static By NavigationLinkTo(string href) => By.CssSelector($"nav[aria-label='Main'] a[href='{href}']");

	/// <summary>Gets a node of the run graph by the name it states, for example <c>Step Charge, completed</c>.</summary>
	/// <param name="name">The accessible name of the node; a node that is selected has ", selected" after it.</param>
	/// <returns>The locator.</returns>
	public static By GraphNode(string name) => By.CssSelector(
		$"[data-testid='wf-graph-viewport'] [role='group'][aria-label='{name}'], [data-testid='wf-graph-viewport'] [role='group'][aria-label='{name}, selected']");

	/// <summary>Loads an address of the host.</summary>
	/// <param name="path">The path, with query.</param>
	public void Open(string path) => _driver.Navigate().GoToUrl(new Uri(_baseAddress, path));

	/// <summary>Loads an address of the host in a fresh tab, which then is the one the browser works in.</summary>
	/// <param name="address">The address as a link holds it, relative to the application base, with query.</param>
	public void OpenInNewTab(string address)
	{
		ArgumentNullException.ThrowIfNull(address);

		_ = _driver.SwitchTo().NewWindow(WindowType.Tab);
		_driver.Navigate().GoToUrl(new Uri(_baseAddress, address));
	}

	/// <summary>Gets how many tabs the browser has open.</summary>
	public int TabCount => _driver.WindowHandles.Count;

	/// <summary>
	/// Chooses a task hub in the drop-down of the header: opens it, waits for the option and takes it.
	/// </summary>
	/// <param name="hub">The name of the hub.</param>
	public void ChooseHub(string hub)
		=> WaitUntil(
			() =>
			{
				if (!IsShown(HubOption(hub)))
				{
					ClickUntil(HubSwitcher, () => IsShown(HubOption(hub)), $"the option of the hub '{hub}'");
				}

				return TryClick(HubOption(hub));
			},
			$"the choice of the hub '{hub}'");

	/// <summary>Loads the current address again.</summary>
	public void Reload() => _driver.Navigate().Refresh();

	/// <summary>Gives the page the size of a viewport.</summary>
	/// <param name="viewport">The size.</param>
	public void SetViewport(BrowserViewport viewport)
	{
		WasmBrowserDriverFactory.SetViewport(_driver, viewport);

		int expected = viewport == BrowserViewport.Phone ? 390 : 1280;
		WaitUntil(() => InnerWidth == expected, $"a page {expected} pixels wide");
	}

	/// <summary>Makes the page as wide as on a desktop and only as high as asked.</summary>
	/// <param name="height">The height in CSS pixels.</param>
	public void SetDesktopHeight(int height)
	{
		if (_driver is not OpenQA.Selenium.Chromium.ChromiumDriver chromium)
		{
			throw new NotSupportedException("Only a browser made on Chromium can take a viewport of a chosen height.");
		}

		chromium.ExecuteCdpCommand("Emulation.setDeviceMetricsOverride", new Dictionary<string, object?>(StringComparer.Ordinal)
		{
			["width"] = 1280,
			["height"] = height,
			["deviceScaleFactor"] = 1,
			["mobile"] = false,
		});

		WaitUntil(() => Convert.ToInt32(Script("return window.innerHeight;"), CultureInfo.InvariantCulture) == height, $"a page {height} pixels high");
	}

	/// <summary>Whether the whole of an element is inside the window and nothing covers its middle.</summary>
	/// <param name="locator">The element.</param>
	/// <returns><see langword="true"/> when a click in its middle would reach it.</returns>
	public bool IsInView(By locator)
		=> (bool)Script(
			"const e = arguments[0]; const r = e.getBoundingClientRect();"
			+ "return r.width > 0 && r.top >= 0 && r.bottom <= window.innerHeight && e.contains(document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2));",
			_driver.FindElement(locator))!;

	/// <summary>Scrolls the page to its end.</summary>
	public void ScrollToEnd() => Script("window.scrollTo({ top: document.documentElement.scrollHeight, behavior: 'instant' });");

	/// <summary>Scrolls the element, and whatever it scrolls in, as little as it takes to show it.</summary>
	/// <param name="locator">The element.</param>
	public void ScrollIntoView(By locator) => Script("arguments[0].scrollIntoView({ block: 'nearest', behavior: 'instant' });", _driver.FindElement(locator));

	/// <summary>Runs a script in the page.</summary>
	/// <param name="script">The script.</param>
	/// <param name="arguments">What the script reads as <c>arguments</c>.</param>
	/// <returns>What it returns.</returns>
	public object? Script(string script, params object?[] arguments) => ((IJavaScriptExecutor)_driver).ExecuteScript(script, arguments);

	/// <summary>Moves the pointer onto the middle of an element.</summary>
	/// <param name="locator">The element.</param>
	public void Hover(By locator) => new Actions(_driver).MoveToElement(_driver.FindElement(locator)).Perform();

	/// <summary>Moves the pointer by a distance from where it is.</summary>
	/// <param name="x">The distance to the right, in CSS pixels; negative to the left.</param>
	/// <param name="y">The distance down, in CSS pixels; negative up.</param>
	public void MovePointerBy(int x, int y) => new Actions(_driver).MoveByOffset(x, y).Perform();

	/// <summary>Presses the pointer at a point of the page, moves it by a distance and lets go.</summary>
	/// <param name="x">Where to press, in CSS pixels from the left edge of the page.</param>
	/// <param name="y">Where to press, in CSS pixels from the top edge of the page.</param>
	/// <param name="byX">The distance to the right; negative to the left.</param>
	/// <param name="byY">The distance down; negative up.</param>
	public void Drag(int x, int y, int byX, int byY)
		=> new Actions(_driver).MoveToLocation(x, y).ClickAndHold().MoveByOffset(byX, byY).Release().Perform();

	/// <summary>Presses the pointer on the middle of an element, moves it by a distance and lets go.</summary>
	/// <param name="locator">The element.</param>
	/// <param name="byX">The distance to the right; negative to the left.</param>
	/// <param name="byY">The distance down; negative up.</param>
	public void DragFrom(By locator, int byX, int byY)
		=> new Actions(_driver).MoveToElement(_driver.FindElement(locator)).ClickAndHold().MoveByOffset(byX, byY).Release().Perform();

	/// <summary>Turns the wheel over the middle of an element, with or without Control held.</summary>
	/// <param name="locator">The element.</param>
	/// <param name="deltaY">How far to turn; negative is away from the user.</param>
	/// <param name="control">Whether Control is held.</param>
	public void Wheel(By locator, int deltaY, bool control)
	{
		Actions actions = new(_driver);

		if (control)
		{
			actions.KeyDown(Keys.Control);
		}

		actions.ScrollFromOrigin(new WheelInputDevice.ScrollOrigin { Element = _driver.FindElement(locator) }, 0, deltaY);

		if (control)
		{
			actions.KeyUp(Keys.Control);
		}

		actions.Perform();
	}

	/// <summary>Gets how far the page is scrolled down, in CSS pixels.</summary>
	public double ScrollTop => Convert.ToDouble(Script("return window.scrollY;"), CultureInfo.InvariantCulture);

	/// <summary>Gets whether the pointer is over an element, or over something inside it.</summary>
	/// <param name="locator">The element.</param>
	/// <returns><see langword="true"/> when the browser matches the element with <c>:hover</c>.</returns>
	public bool IsHovered(By locator)
		=> Stable(() => (bool)Script("return arguments[0].matches(':hover');", _driver.FindElement(locator))!);

	/// <summary>Gets the element that shows the preview of a node of the run graph, which the node names as its description.</summary>
	/// <param name="name">The accessible name of the node.</param>
	/// <returns>The locator.</returns>
	public By PreviewOf(string name)
	{
		string describers = Attribute(GraphNode(name), "aria-describedby") ?? string.Empty;

		return By.Id(describers.Split(' ').Single(static token => token.Contains("-preview-", StringComparison.Ordinal)));
	}

	/// <summary>Waits until a download into a directory has ended, and gives its path.</summary>
	/// <remarks>A file that is still being written has the suffix <c>.crdownload</c>, so it is not one that ends the wait.</remarks>
	/// <param name="directory">The directory the browser saves to.</param>
	/// <param name="suffix">How the name of the file ends.</param>
	/// <returns>The path of the file.</returns>
	public string WaitForDownload(string directory, string suffix)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(directory);
		ArgumentException.ThrowIfNullOrWhiteSpace(suffix);

		string? path = null;
		WaitUntil(
			() =>
			{
				path = Directory.EnumerateFiles(directory).FirstOrDefault(file => file.EndsWith(suffix, StringComparison.Ordinal));

				return path is not null;
			},
			$"a downloaded file that ends in '{suffix}'");

		return path!;
	}

	/// <summary>Gets the text of an element.</summary>
	/// <param name="locator">The element.</param>
	/// <returns>Its visible text.</returns>
	public string Text(By locator) => Stable(() => _driver.FindElement(locator).Text);

	/// <summary>Gets the value of an attribute of an element.</summary>
	/// <param name="locator">The element.</param>
	/// <param name="attribute">The attribute.</param>
	/// <returns>The value, or <see langword="null"/> when the element lacks it.</returns>
	public string? Attribute(By locator, string attribute) => Stable(() => _driver.FindElement(locator).GetDomAttribute(attribute));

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

	/// <summary>Gets whether the current address has a path.</summary>
	/// <param name="path">The path.</param>
	/// <returns><see langword="true"/> when it is the path of the address.</returns>
	public bool IsAt(string path) => string.Equals(AbsolutePath, path, StringComparison.Ordinal);

	/// <summary>Gets whether an element takes input, which a button does not until the page has what it needs.</summary>
	/// <param name="locator">The element.</param>
	/// <returns><see langword="true"/> when one is there and enabled.</returns>
	public bool IsEnabled(By locator)
	{
		try
		{
			return _driver.FindElement(locator).Enabled;
		}
		catch (Exception exception) when (IsStale(exception))
		{
			return false;
		}
	}

	/// <summary>Waits until something holds.</summary>
	/// <param name="condition">What has to hold.</param>
	/// <param name="what">Said when it never does.</param>
	public void WaitUntil(Func<bool> condition, string what)
	{
		ArgumentNullException.ThrowIfNull(condition);

		try
		{
			Wait(condition);
		}
		catch (WebDriverTimeoutException exception)
		{
			List<string> console = ReadConsole();

			// A container-backed test project running at the same time can churn the network of the machine, which trips
			// the browser's notice of a network change while the runtime is downloaded and aborts every request for it,
			// loopback included, with ERR_NETWORK_CHANGED. Each test project is a process of its own, so nothing can
			// serialize them: on that signature alone the page is loaded again and the wait repeated once.
			if (!console.Exists(static entry => entry.Contains("ERR_NETWORK_CHANGED", StringComparison.Ordinal)))
			{
				throw new InvalidOperationException(Describe(what, console), exception);
			}

			_driver.Navigate().Refresh();

			try
			{
				Wait(condition);
			}
			catch (WebDriverTimeoutException retry)
			{
				throw new InvalidOperationException(Describe($"{what}, after a change of the network", ReadConsole()), retry);
			}
		}
	}

	/// <summary>Waits for something to hold, for a time of the caller's own and without the long wait of the runtime's download.</summary>
	/// <param name="condition">What has to hold.</param>
	/// <param name="timeout">How long to wait.</param>
	/// <returns><see langword="true"/> when it held in time.</returns>
	public bool HoldsWithin(Func<bool> condition, TimeSpan timeout)
	{
		ArgumentNullException.ThrowIfNull(condition);

		WebDriverWait wait = new(_driver, timeout);
		wait.IgnoreExceptionTypes(typeof(StaleElementReferenceException), typeof(NoSuchElementException));

		try
		{
			return wait.Until(_ => condition());
		}
		catch (WebDriverTimeoutException)
		{
			return false;
		}
	}

	/// <summary>Has a script run in every page the browser loads from now on, before the scripts of the page.</summary>
	/// <param name="script">The script.</param>
	public void RunOnEveryNewPage(string script)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(script);

		((OpenQA.Selenium.Chromium.ChromiumDriver)_driver).ExecuteCdpCommand("Page.addScriptToEvaluateOnNewDocument", new Dictionary<string, object?>(StringComparer.Ordinal)
		{
			["source"] = script,
		});
	}

	/// <summary>Takes what the page wrote to its console since the last time it was taken, each line with its level.</summary>
	/// <returns>The lines.</returns>
	public IReadOnlyList<string> TakeConsole() => ReadConsole();

	/// <summary>Waits for the heading of a page.</summary>
	/// <param name="title">The heading.</param>
	public void WaitForHeading(string title)
		=> WaitUntil(
			() => _driver.FindElements(By.TagName("h1")).Any(heading => string.Equals(heading.Text, title, StringComparison.Ordinal)),
			$"the heading '{title}'");

	/// <summary>
	/// Waits until an element has an attribute and gives its value. A page that was rendered ahead is replaced once the runtime
	/// has started it, and the element is then gone for a moment: it is looked for again until it is there.
	/// </summary>
	/// <param name="locator">The element.</param>
	/// <param name="attribute">The name of the attribute.</param>
	/// <returns>The value of the attribute.</returns>
	public string WaitForAttribute(By locator, string attribute)
	{
		string? value = null;
		WaitUntil(
			() =>
			{
				value = _driver.FindElements(locator).FirstOrDefault()?.GetDomAttribute(attribute);

				return value is not null;
			},
			$"the attribute '{attribute}' of {locator}");

		return value!;
	}

	/// <summary>Gets the text of every <c>h1</c> of the page; a page has one, and the view of a page that is not for the user is that heading.</summary>
	public IReadOnlyList<string> Headings => Stable(() => (IReadOnlyList<string>)[.. _driver.FindElements(By.TagName("h1")).Select(static heading => heading.Text)]);

	/// <summary>
	/// Waits for the view that tells the user a page, a hub or the whole product is not for them, and gives its text.
	/// </summary>
	/// <param name="title">The title, which is also the page's one <c>h1</c>.</param>
	/// <returns>The visible text of the main area once the heading was there.</returns>
	public string WaitForUnauthorizedView(string title)
	{
		WaitForHeading(title);

		return MainText;
	}

	/// <summary>
	/// Waits until the page answers to a pointer, which a page that was only rendered ahead does not: the command palette
	/// opens, and is closed again with Escape. The page then reads what it is for once more, so it is also waited for to
	/// have done so.
	/// </summary>
	public void WaitUntilInteractive()
	{
		ClickUntil(PaletteButton, () => IsShown(OpenPalette), "the command palette to open");
		Press(Keys.Escape);
		WaitUntil(() => !IsShown(OpenPalette), "the command palette to close");
		WaitUntil(() => !IsShown(Spinner), "the page to be read");
	}

	/// <summary>Waits until the run graph is interactive.</summary>
	public void WaitForInteractiveGraph() => WaitUntil(() => IsShown(ReadyGraph), "the run graph to be interactive");

	/// <summary>Waits until the text of the page holds something.</summary>
	/// <param name="text">What it has to hold.</param>
	public void WaitForText(string text)
		=> WaitUntil(() => MainText.Contains(text, StringComparison.Ordinal), $"the text '{text}'");

	/// <summary>Waits until the text of an element satisfies a condition, and gives the text that did.</summary>
	/// <remarks>
	/// A page is rendered again while it is read, so an element that was there for the wait can be gone at the next read:
	/// assert on the returned text, not on a second read of the element.
	/// </remarks>
	/// <param name="locator">The element.</param>
	/// <param name="condition">What its text has to satisfy.</param>
	/// <param name="what">Said when it never does.</param>
	/// <returns>The visible text as it was when the condition held.</returns>
	public string WaitForTextOf(By locator, Func<string, bool> condition, string what)
	{
		ArgumentNullException.ThrowIfNull(condition);

		string text = string.Empty;
		WaitUntil(() => condition(text = Text(locator)), what);

		return text;
	}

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
	public void ClickUntil(By locator, Func<bool> effect, string what) => DoUntil(() => TryClick(locator), effect, what);

	/// <summary>
	/// Acts until the expected effect shows, for a page that may not be interactive yet. Only for an action that does not
	/// undo itself when repeated.
	/// </summary>
	/// <param name="act">The action, which says whether it could be carried out.</param>
	/// <param name="effect">What the action leads to.</param>
	/// <param name="what">Said when it never does.</param>
	public void DoUntil(Func<bool> act, Func<bool> effect, string what)
	{
		ArgumentNullException.ThrowIfNull(act);
		ArgumentNullException.ThrowIfNull(effect);

		WaitUntil(
			() =>
			{
				// An effect that reads an element that is not there yet means "not yet", never an end of the repetition.
				if (Shows(effect))
				{
					return true;
				}

				return act() && Holds(effect);
			},
			what);
	}

	/// <summary>Types into the field that has a label, and leaves it, which is what hands the value to the page.</summary>
	/// <param name="label">The label of the field.</param>
	/// <param name="text">What to type.</param>
	/// <returns><see langword="true"/> when the field was there and took the text.</returns>
	public bool TryType(string label, string text)
	{
		try
		{
			string? id = _driver.FindElement(By.XPath($"//label[normalize-space(.)='{label}']")).GetDomAttribute("for");
			IWebElement input = _driver.FindElement(By.Id(id ?? string.Empty));
			input.Clear();
			input.SendKeys(text);
			// The field gives its value to the page when it loses the focus, not on every key.
			input.SendKeys(Keys.Tab);

			return true;
		}
		catch (Exception exception) when (IsStale(exception))
		{
			return false;
		}
	}

	/// <summary>Clicks an element once.</summary>
	/// <param name="locator">The element.</param>
	/// <returns><see langword="true"/> when the click was taken.</returns>
	public bool TryClick(By locator)
	{
		try
		{
			_driver.FindElement(locator).Click();
			return true;
		}
		catch (Exception exception) when (IsStale(exception))
		{
			return false;
		}
	}

	/// <summary>Chooses a colour mode in the appearance panel, waits until the shell has kept the choice and closes the panel.</summary>
	/// <param name="mode">The name of the mode.</param>
	public void ChooseMode(string mode)
	{
		WaitUntil(
			() =>
			{
				if (!IsShown(AppearanceMode(mode)))
				{
					if (!IsShown(AppearanceModeDropDown))
					{
						ClickUntil(AppearanceButton, () => IsShown(AppearanceModeDropDown), "the appearance panel");
					}

					ClickUntil(AppearanceModeDropDown, () => IsShown(AppearanceMode(mode)), $"the mode '{mode}' of the drop-down");
				}

				// Chosen before the shell's script has loaded, a choice is shown but not kept: then choose again.
				return TryClick(AppearanceMode(mode)) && Holds(() => IsModeKept(mode));
			},
			$"the mode '{mode}'");
		WaitUntil(
			() =>
			{
				if (!IsShown(AppearanceModeDropDown))
				{
					return true;
				}

				// A page rendered on the server hands the focus back a round trip after the choice, and Escape needs it.
				Press(Keys.Escape);

				return Holds(() => !IsShown(AppearanceModeDropDown));
			},
			"the appearance panel to close");
		// The colours of the controls change over a moment, and a scan in the middle of it reads neither mode.
		WaitUntil(
			() => (bool)Script("return !document.getAnimations().some(animation => animation instanceof CSSTransition);")!,
			"the colours to settle");
	}

	/// <summary>
	/// Makes the shell start in a colour mode, as it does for a user who chose it before: the choice is what it keeps in
	/// the browser and in the cookie the server reads. The page is loaded again.
	/// </summary>
	/// <param name="mode">The name of the mode, as the menu has it.</param>
	public void UseMode(string mode)
	{
		ArgumentNullException.ThrowIfNull(mode);

		Script(
			"""
			const value = JSON.stringify({ mode: arguments[0].toLowerCase(), scheme: 'goldbull', style: 'default', baseColor: 'slate', radius: 0.5 });
			localStorage.setItem('ui.pref.shell.appearance', value);
			document.cookie = `ui.pref.shell.appearance=${encodeURIComponent(value)}; path=/; max-age=3600; samesite=lax`;
			""",
			mode);
		Reload();
	}

	/// <summary>Gets whether the shell keeps a colour mode.</summary>
	/// <param name="mode">The name of the mode, as the menu has it.</param>
	/// <returns><see langword="true"/> when the cookie holds it.</returns>
	public bool IsModeKept(string mode)
		=> (bool)Script("return decodeURIComponent(document.cookie).includes(`\"mode\":\"${arguments[0].toLowerCase()}\"`);", mode)!;

	/// <summary>Presses a key, or types text, on the focused element.</summary>
	/// <param name="key">One of <see cref="Keys"/>, or the text to type.</param>
	public void Press(string key) => new Actions(_driver).SendKeys(key).Perform();

	/// <summary>
	/// Moves the focus with Tab, and then back with Shift+Tab, until it is where expected: wherever the focus starts, the
	/// element is before or after it.
	/// </summary>
	/// <param name="isTarget">Whether an element is the expected one.</param>
	/// <param name="what">Said when it is never reached.</param>
	public void TabTo(Func<IWebElement, bool> isTarget, string what)
	{
		ArgumentNullException.ThrowIfNull(isTarget);

		if (!MovesFocusTo(() => Press(Keys.Tab), isTarget)
			&& !MovesFocusTo(() => new Actions(_driver).KeyDown(Keys.Shift).SendKeys(Keys.Tab).KeyUp(Keys.Shift).Perform(), isTarget))
		{
			Assert.Fail($"Neither Tab nor Shift+Tab reached {what}.{Environment.NewLine}Address: {_driver.Url}");
		}
	}

	/// <summary>Moves the focus to an element with Tab, whichever way it is.</summary>
	/// <param name="locator">The element.</param>
	/// <param name="what">Said when it is never reached.</param>
	public void TabTo(By locator, string what) => TabTo(element => IsSame(element, locator), what);

	/// <summary>Moves the focus to an element with Tab, whichever way it is, and presses a key on it.</summary>
	/// <param name="locator">The element.</param>
	/// <param name="what">Said when it is never reached.</param>
	/// <param name="key">The key to press once it has the focus; one of <see cref="Keys"/>.</param>
	public void TabToAndPress(By locator, string what, string key)
	{
		TabTo(element => IsSame(element, locator), what);
		Press(key);
	}

	/// <summary>Reads the findings of axe that are serious or critical, as lines to show.</summary>
	/// <param name="context">What was scanned, which each line says.</param>
	/// <returns>One line per finding; none when the page is clean.</returns>
	public IReadOnlyList<string> SevereViolations(string context)
	{
		SettleMotion();

		AxeResult result = new AxeBuilder(_driver).Analyze();

		return
		[
			.. result.Violations
				.Where(static violation => violation.Impact is "serious" or "critical")
				.Select(violation => $"{context}: [{violation.Impact}] {violation.Id}: {violation.Description}"
					+ $" -- {string.Join(", ", violation.Nodes.Select(static node => node.Target.ToString()))} ({violation.HelpUrl})"),
		];
	}

	/// <inheritdoc/>
	public void Dispose()
	{
		_driver.Quit();
		_driver.Dispose();
	}

	// A colour that is still changing when axe reads it is measured half way between the two. Transitions and animations
	// are switched off for the scan, which also ends the ones that are running, so every colour is the one it settles on.
	private void SettleMotion()
		=> Script(
			"""
			if (!document.getElementById('wf-test-settled')) {
				const style = document.createElement('style');
				style.id = 'wf-test-settled';
				style.textContent = '*, *::before, *::after { transition: none !important; animation: none !important; }';
				document.head.appendChild(style);
			}
			""");

	// A page that was rendered ahead is replaced under the reader once it is interactive, so an element that was found can
	// be gone before its text is read. Reading it again from the element's locator is what a reader would do.
	private static T Stable<T>(Func<T> read)
	{
		for (int attempt = 1; ; attempt++)
		{
			try
			{
				return read();
			}
			catch (StaleElementReferenceException) when (attempt < MAXIMUM_STALE_READS)
			{
				Thread.Sleep(STALE_READ_PAUSE_MILLISECONDS);
			}
		}
	}

	private static bool Shows(Func<bool> effect)
	{
		try
		{
			return effect();
		}
		catch (Exception exception) when (IsStale(exception))
		{
			return false;
		}
	}

	private static bool IsStale(Exception exception) => exception is NoSuchElementException
		or StaleElementReferenceException
		or ElementClickInterceptedException
		or ElementNotInteractableException;

	private static bool IsSame(IWebElement element, By locator)
	{
		// Compared by what the locator finds, so that the focus can be on the element or on a node that replaced it.
		ReadOnlyCollection<IWebElement> found = ((IWrapsDriver)element).WrappedDriver.FindElements(locator);

		return found.Any(candidate => candidate.Equals(element));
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

	// Whether the effect of an action shows soon; when not, the caller acts again.
	private bool Holds(Func<bool> effect)
	{
		WebDriverWait wait = new(_driver, _attemptTimeout);
		wait.IgnoreExceptionTypes(typeof(StaleElementReferenceException), typeof(NoSuchElementException));

		try
		{
			return wait.Until(_ => effect());
		}
		catch (WebDriverTimeoutException)
		{
			return false;
		}
	}

	private void Wait(Func<bool> condition)
	{
		WebDriverWait wait = new(_driver, _timeout);
		wait.IgnoreExceptionTypes(typeof(StaleElementReferenceException), typeof(NoSuchElementException));
		wait.Until(_ => condition());
	}

	private string Describe(string what, List<string> console)
	{
		string text;

		try
		{
			text = MainText;
		}
		catch (Exception exception) when (IsStale(exception))
		{
			text = "(the page has no content)";
		}

		return $"Timed out waiting for {what}.{Environment.NewLine}Address: {_driver.Url}{Environment.NewLine}"
			+ $"Page: {(text.Length > PAGE_TEXT_LIMIT ? text[..PAGE_TEXT_LIMIT] : text)}{Environment.NewLine}"
			+ $"Console:{Environment.NewLine}{string.Join(Environment.NewLine, console)}";
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "Not every driver has a browser log, and a report of a failure must not fail with another.")]
	private List<string> ReadConsole()
	{
		try
		{
			return [.. _driver.Manage().Logs.GetLog(OpenQA.Selenium.LogType.Browser).Select(static entry => $"[{entry.Level}] {entry.Message}")];
		}
		catch (Exception)
		{
			return ["(this browser keeps no console log)"];
		}
	}
}
