// Keeps what Lumeo applies to the page in step with what the shell stores. The document loads it once, after the theme
// script of Lumeo, as a classic script: it works on pages without a circuit, and its listeners survive enhanced
// navigation.
(() => {
	// The key of the preferences store of the component kit, and the name of its cookie.
	const name = "ui.pref.shell.appearance";
	const dark = window.matchMedia("(prefers-color-scheme: dark)");
	let following = false;

	// Both, because the store reads local storage first and rewrites the cookie from it when the two differ.
	const save = () => {
		if (following) {
			return;
		}

		const value = JSON.stringify({
			mode: themeManager.getMode(),
			scheme: themeManager.getScheme(),
			style: themeManager.getStyle(),
			baseColor: themeManager.getBaseColor(),
			radius: Number(themeManager.getRadius())
		});

		try {
			window.localStorage.setItem(name, value);

			// The attributes of the cookies of the component kit.
			const base = new URL(document.baseURI).pathname;
			const path = base.length > 1 ? base.replace(/\/$/, "") : base;
			const secure = location.protocol === "https:" ? "; Secure" : "";

			document.cookie = `${name}=${encodeURIComponent(value)}; Path=${path}; Max-Age=31536000; SameSite=Lax${secure}`;
		} catch {
			// A browser that blocks storage or cookies keeps the choice for this page only.
		}
	};

	document.addEventListener("lumeo:theme-changed", save);

	// Lumeo follows the system only for pages that registered a .NET listener; every page of the shell has to. Nothing
	// is stored: the choice is still "the system".
	dark.addEventListener("change", () => {
		if (themeManager.getMode() === "system") {
			document.documentElement.classList.toggle("dark", dark.matches);
			following = true;
			document.dispatchEvent(new CustomEvent("lumeo:theme-changed"));
			following = false;
		}
	});

	// An enhanced navigation replaces the attributes of the page by those of the response, which has no "dark" class for
	// the mode of the system. The theme script puts the appearance back.
	document.addEventListener("DOMContentLoaded", () => window.Blazor?.addEventListener("enhancedload", () => themeManager.init()));
})();
