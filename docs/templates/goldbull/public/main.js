// Options of the DocFX modern template for the GoldBull site.
function meta(name) {
	return document.querySelector(`meta[name="docfx:${name}"]`)?.content;
}

export default {
	start: () => {
		// A page whose sidebar table of contents is the top menu's own is listed by the root toc only.
		if (meta('tocrel') === meta('navrel')) {
			document.body.classList.add('root-page');
		}
	}
};
