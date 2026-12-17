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
internal sealed partial class WasmWorkflowBrowser : IDisposable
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
