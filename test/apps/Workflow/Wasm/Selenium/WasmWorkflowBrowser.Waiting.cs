// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

using OpenQA.Selenium.Interactions;

namespace GoldBull.Apps.Workflow.Wasm.Selenium;

internal sealed partial class WasmWorkflowBrowser
{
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
		// The palette is shown before it takes the focus, and an Escape pressed until then goes to the page and is lost.
		WaitUntil(() => (bool)Script("return document.activeElement?.closest('.ui-shell-palette') != null;")!, "the focus in the command palette");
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
}
