// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

using OpenQA.Selenium.Interactions;

namespace GoldBull.Apps.Workflow.Wasm.Selenium;

internal sealed partial class WasmWorkflowBrowser
{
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
}
