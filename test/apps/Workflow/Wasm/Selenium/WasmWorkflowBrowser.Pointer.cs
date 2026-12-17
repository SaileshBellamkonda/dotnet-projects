// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

using OpenQA.Selenium.Interactions;

namespace GoldBull.Apps.Workflow.Wasm.Selenium;

internal sealed partial class WasmWorkflowBrowser
{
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
}
