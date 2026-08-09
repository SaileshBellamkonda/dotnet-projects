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
