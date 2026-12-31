// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

using OpenQA.Selenium.Interactions;

namespace GoldBull.Apps.Workflow.Server.Selenium;

internal sealed partial class WorkflowBrowser
{
	/// <summary>Waits until something holds.</summary>
	/// <param name="condition">What has to hold.</param>
	/// <param name="what">Said when it never does.</param>
	/// <param name="timeout">How long to wait, or <see langword="null"/> for the usual time.</param>
	public void WaitUntil(Func<bool> condition, string what, TimeSpan? timeout = null)
	{
		ArgumentNullException.ThrowIfNull(condition);

		WebDriverWait wait = new(_driver, timeout ?? _timeout);
		wait.IgnoreExceptionTypes(typeof(StaleElementReferenceException), typeof(NoSuchElementException));

		try
		{
			wait.Until(_ => condition());
		}
		catch (WebDriverTimeoutException exception)
		{
			throw new InvalidOperationException(Describe(what), exception);
		}
	}

	/// <summary>Waits for the heading of a page.</summary>
	/// <param name="title">The heading.</param>
	/// <param name="timeout">How long to wait, or <see langword="null"/> for the usual time; a page behind a sign-in takes longer.</param>
	public void WaitForHeading(string title, TimeSpan? timeout = null)
		=> WaitUntil(
			() => _driver.FindElements(By.TagName("h1")).Any(heading => string.Equals(heading.Text, title, StringComparison.Ordinal)),
			$"the heading '{title}'",
			timeout);

	/// <summary>Gets the text of every <c>h1</c> of the page; a page has one, and the view of a page that is not for the user is that heading.</summary>
	public IReadOnlyList<string> Headings => Stable(() => (IReadOnlyList<string>)[.. _driver.FindElements(By.TagName("h1")).Select(static heading => heading.Text)]);

	/// <summary>
	/// Waits for the view that tells the user a page, a hub or the whole product is not for them, and gives its text.
	/// </summary>
	/// <param name="title">The title, which is also the page's one <c>h1</c>.</param>
	/// <param name="timeout">How long to wait; a page behind a sign-in takes longer than usual.</param>
	/// <returns>The visible text of the main area once the heading was there.</returns>
	public string WaitForUnauthorizedView(string title, TimeSpan timeout)
	{
		WaitForHeading(title, timeout);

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

	/// <summary>
	/// Waits until the dialog that was just opened has taken the focus. Its buttons are there before that, and the focus it
	/// then takes moves it off whatever the keyboard had reached. A dialog that is closing also stays on the page for a
	/// moment, inert, so that its buttons are found although nothing can focus them.
	/// </summary>
	public void WaitForFocusInDialog()
		=> WaitUntil(() => (bool)Script("return document.activeElement?.closest('[role=dialog]') != null;")!, "the focus in the dialog");

	/// <summary>Waits until the run graph is interactive.</summary>
	public void WaitForInteractiveGraph() => WaitUntil(() => IsShown(ReadyGraph), "the run graph to be interactive");

	/// <summary>Waits until the text of the page holds something.</summary>
	/// <param name="text">What it has to hold.</param>
	/// <param name="timeout">How long to wait, or <see langword="null"/> for the usual time.</param>
	public void WaitForText(string text, TimeSpan? timeout = null)
		=> WaitUntil(() => MainText.Contains(text, StringComparison.Ordinal), $"the text '{text}'", timeout);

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

	private string Describe(string what)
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
			+ $"Console:{Environment.NewLine}{string.Join(Environment.NewLine, ReadConsole())}";
	}
}
