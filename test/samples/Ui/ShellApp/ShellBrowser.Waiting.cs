// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

using OpenQA.Selenium.Chrome;
using OpenQA.Selenium.Interactions;

namespace GoldBull.Ui.ShellApp.Selenium;

internal sealed partial class ShellBrowser
{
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
}
