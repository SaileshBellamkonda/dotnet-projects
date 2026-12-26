// Browser helpers of the component kit. Imported on demand by the components that need them.

// Tells the .NET object whenever the tab is hidden or shown, and once right away when it starts hidden.
export function watchVisibility(dotNetReference) {
	const report = () => {
		dotNetReference.invokeMethodAsync("SetVisibilityAsync", document.visibilityState === "visible").catch(() => { });
	};

	document.addEventListener("visibilitychange", report);

	if (document.visibilityState !== "visible") {
		report();
	}

	return {
		dispose: () => document.removeEventListener("visibilitychange", report)
	};
}

// The IANA identifier of the time zone of the browser, such as "Europe/Paris".
export function getTimeZone() {
	return Intl.DateTimeFormat().resolvedOptions().timeZone;
}

// A browser may block cookies or local storage, by a setting or a policy. The helpers below then answer null and keep
// nothing instead of throwing.

// The attributes every cookie of the kit is written with: scoped to the application base and sent with navigations only
// from the same site.
function cookieAttributes(maxAge) {
	const base = new URL(document.baseURI).pathname;
	const path = base.length > 1 ? base.replace(/\/$/, "") : base;
	const secure = location.protocol === "https:" ? "; Secure" : "";

	return `; Path=${path}; Max-Age=${maxAge}; SameSite=Lax${secure}`;
}

// The value of a cookie, or null.
export function readCookie(name) {
	try {
		const prefix = `${name}=`;
		const entry = document.cookie.split("; ").find(part => part.startsWith(prefix));

		return entry ? decodeURIComponent(entry.slice(prefix.length)) : null;
	} catch {
		return null;
	}
}

// Kept for a year, so that the server can read it with the next request.
export function writeCookie(name, value) {
	try {
		document.cookie = `${name}=${encodeURIComponent(value)}${cookieAttributes(31536000)}`;
	} catch {
		return null;
	}
}

// A cookie that is already expired replaces the one of the same name and path, which removes both.
export function removeCookie(name) {
	try {
		document.cookie = `${name}=${cookieAttributes(0)}`;
	} catch {
		return null;
	}
}

// The value in local storage, or null.
export function readStorage(key) {
	try {
		return window.localStorage.getItem(key);
	} catch {
		return null;
	}
}

// Keeps a value in local storage and answers whether it did: the browser may block it, or its quota may be used up.
export function writeStorage(key, value) {
	try {
		window.localStorage.setItem(key, value);
		return true;
	} catch {
		return false;
	}
}

// Whether local storage can be read. A full one can; a blocked one throws.
export function isStorageAvailable() {
	try {
		window.localStorage.getItem("ui.pref.");
		return true;
	} catch {
		return false;
	}
}

// Removes a value from local storage.
export function removeStorage(key) {
	try {
		window.localStorage.removeItem(key);
	} catch {
		return null;
	}
}

// Tells the .NET object when another tab changes local storage under the prefix: which key, and whether it is gone. A
// null key means that the other tab cleared everything. The values themselves are not sent; .NET reads what it needs.
export function watchStorage(dotNetReference, prefix) {
	const report = event => {
		if (event.key === null || event.key.startsWith(prefix)) {
			dotNetReference.invokeMethodAsync("ReportStorageChange", event.key, event.newValue === null).catch(() => { });
		}
	};

	window.addEventListener("storage", report);

	return {
		dispose: () => window.removeEventListener("storage", report)
	};
}

// The code editor draws a text box of its own, which nothing names. This copies the label and the description of the
// group around it onto that box, whenever the editor builds it or they change. The observer goes with the element.
export function nameEditorTextBox(element) {
	try {
		const copy = () => {
			const group = element.querySelector(".ui-json-code");
			const box = element.querySelector(".cm-content");

			if (!group || !box) {
				return;
			}

			for (const name of ["aria-labelledby", "aria-describedby"]) {
				const value = group.getAttribute(name);

				if (value === null) {
					box.removeAttribute(name);
				} else if (value !== box.getAttribute(name)) {
					box.setAttribute(name, value);
				}
			}
		};

		new MutationObserver(copy).observe(element, { childList: true, subtree: true, attributeFilter: ["aria-labelledby", "aria-describedby"] });
		copy();
	} catch {
		return null;
	}
}
