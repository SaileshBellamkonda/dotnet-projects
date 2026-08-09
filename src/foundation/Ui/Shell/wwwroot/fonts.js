// Loads the fonts of the shell from the font service, and from the package when that does not work. ShellFonts renders
// the element of this script with the two addresses and the family names, and the style sheet in use is put beside it,
// where enhanced navigation leaves it alone. A script asks the service, so that its style sheet does not hold up the first
// paint; a file of its own, without inline handlers, also suits a strict content security policy.
(() => {
	const script = document.currentScript;
	const { cdn, fallback } = script.dataset;
	const families = script.dataset.families.split(",");
	// What the service gets, in milliseconds, for its style sheet and then again for the font files: behind a firewall a
	// request can stay open instead of failing.
	const patience = 3000;

	const styleSheet = address => {
		const link = document.createElement("link");
		link.rel = "stylesheet";
		link.href = address;

		return link;
	};

	const remote = styleSheet(cdn);
	let settled = false;
	let timer;

	const settle = () => {
		settled = true;
		clearTimeout(timer);
	};

	const fallBack = () => {
		if (!settled) {
			settle();
			// Taken out, so that an answer that comes late cannot mix the two.
			remote.remove();
			script.after(styleSheet(fallback));
		}
	};

	const wait = () => {
		clearTimeout(timer);
		timer = setTimeout(fallBack, patience);
	};

	remote.addEventListener("error", fallBack);
	remote.addEventListener("load", () => {
		if (!settled) {
			// The style sheet came. The font files are elsewhere and may still not: ask for one of each family.
			wait();
			Promise.all(families.map(family => document.fonts.load(`1em "${family}"`))).then(
				loaded => loaded.every(faces => faces.length > 0) ? settle() : fallBack(),
				fallBack);
		}
	});

	wait();
	script.after(remote);
})();
