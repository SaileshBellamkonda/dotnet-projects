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

	/// <summary>Presses Shift+Tab.</summary>
	public void PressBack() => new Actions(_driver).KeyDown(Keys.Shift).SendKeys(Keys.Tab).KeyUp(Keys.Shift).Perform();

	/// <summary>
	/// Moves the focus with Tab, and then back with Shift+Tab, until it is where expected: wherever the focus starts, the
	/// element is before or after it.
	/// </summary>
	/// <param name="isTarget">Whether an element is the expected one.</param>
	/// <param name="what">Said when it is never reached.</param>
	public void TabTo(Func<IWebElement, bool> isTarget, string what)
	{
		if (!MovesFocusTo(() => Press(Keys.Tab), isTarget)
			&& !MovesFocusTo(PressBack, isTarget))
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
}
