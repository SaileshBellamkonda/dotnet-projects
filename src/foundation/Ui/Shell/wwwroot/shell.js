// Browser helpers of the shell. Imported on demand by the components that need them.

// The parts of an appearance that Lumeo sets in the browser only.
export function setStyle(style) {
	themeManager.setStyle(style);
}

export function setRadius(radius) {
	themeManager.setRadius(radius);
}

export function setBaseColor(baseColor) {
	themeManager.setBaseColor(baseColor);
}

// What Lumeo applies now, as the shell stores it.
export function readAppearance() {
	return JSON.stringify({
		mode: themeManager.getMode(),
		scheme: themeManager.getScheme(),
		style: themeManager.getStyle(),
		baseColor: themeManager.getBaseColor(),
		radius: Number(themeManager.getRadius())
	});
}

// Tells the .NET object whenever Lumeo changed the appearance, whoever asked it to. Returns what stops listening.
export function watchAppearance(dotNetReference) {
	const report = () => {
		dotNetReference.invokeMethodAsync("ReportAppearanceChangeAsync").catch(() => { });
	};

	document.addEventListener("lumeo:theme-changed", report);

	return {
		dispose: () => document.removeEventListener("lumeo:theme-changed", report)
	};
}

// A dialog that keeps the rest of the page out of reach. A panel such as that of the appearance does not.
const MODAL_DIALOG = '[role="alertdialog"], [role="dialog"][aria-modal="true"]';

// Opens the command palette on Ctrl+K and Command+K, wherever the focus is, unless a modal dialog is open: that one is
// above the palette, which would open unseen and take the keys from it. Returns what stops listening.
export function watchPalette(dotNetReference) {
	const shortcut = event => {
		if ((event.ctrlKey || event.metaKey) && !event.altKey && !event.shiftKey && event.key.toLowerCase() === "k") {
			event.preventDefault();

			if (!document.querySelector(MODAL_DIALOG)) {
				dotNetReference.invokeMethodAsync("OpenPaletteAsync").catch(() => { });
			}
		}
	};

	document.addEventListener("keydown", shortcut);

	return {
		dispose: () => document.removeEventListener("keydown", shortcut)
	};
}

// What lies above the drawer and takes the keys itself.
const OVERLAY = '[role="dialog"], [role="alertdialog"], [role="menu"], [role="listbox"], dialog[open]';

const FOCUSABLE = 'a[href], button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])';

// Holds the keyboard for the drawer that covers the page: the focus moves into it, Tab and Shift+Tab stay in it and
// Escape closes it. Returns what stops holding, which gives the focus back to the button of the drawer if the focus was
// in the drawer or nowhere.
export function holdDrawer(dotNetReference) {
    const drawer = () => document.querySelector(".ui-shell-drawer");
    const stops = () => [...drawer()?.querySelectorAll(FOCUSABLE) ?? []].filter(element => element.getClientRects().length > 0);

    const enter = element => {
        if (element) {
            element.focus();
        } else if (drawer()) {
            // A menu that is still being loaded has nothing to focus yet.
            drawer().tabIndex = -1;
            drawer().focus();
        }
    };

    const keys = event => {
        // An overlay that is open or has the focus comes first.
        if (event.defaultPrevented || event.target.closest?.(OVERLAY) || document.querySelector(MODAL_DIALOG + ", dialog[open]")) {
            return;
        }

        if (event.key === "Escape") {
            event.preventDefault();
            dotNetReference.invokeMethodAsync("CloseNavigationAsync").catch(() => { });
        } else if (event.key === "Tab") {
            const elements = stops();
            const index = elements.indexOf(document.activeElement);
            const next = event.shiftKey ? index - 1 : index + 1;

            // Between its first and last stop the browser moves the focus by itself.
            if (index < 0 || next < 0 || next >= elements.length) {
                event.preventDefault();
                enter(elements.at(event.shiftKey ? -1 : 0));
            }
        }
    };

    // Before the overlays see the key, so that one that closes on it is still there to be seen.
    document.addEventListener("keydown", keys, true);
    enter(stops()[0]);

    return {
        dispose: () => {
            document.removeEventListener("keydown", keys, true);

            const focused = document.activeElement;

            if (matchMedia("(max-width: 767.98px)").matches && (!focused || focused === document.body || drawer()?.contains(focused))) {
                document.querySelector('[data-testid="nav-toggle"]')?.focus();
            }
        }
    };
}
