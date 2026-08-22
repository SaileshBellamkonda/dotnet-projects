// What the flow canvas of RunGraphCanvas does not do itself: the keys that move and zoom the view, zooming about the
// pointer with the wheel only while Ctrl or Meta is held (a plain wheel keeps scrolling the page), bringing a node the
// keyboard reached into view, what each node is described by, and the parts of a preview a style sheet cannot do (dismissing it with
// Escape and choosing the side it opens on).

const PREVIEW_ROOM = 220;
const VIEW_KEYS = ["ArrowLeft", "ArrowRight", "ArrowUp", "ArrowDown", "+", "=", "-", "0"];
// The wheel zooms in doublings: so many for each pixel turned, and at most one step of the view (1.2) at a time.
const ZOOM_PER_PIXEL = 0.01;
const LARGEST_ZOOM = Math.log2(1.2);
const PIXELS_PER_LINE = 16;

export function attach(root, view) {
	const viewport = root.querySelector(".wf-graph-viewport");
	const listeners = [];

	const listen = (target, type, handler, options) => {
		target.addEventListener(type, handler, options);
		listeners.push(() => target.removeEventListener(type, handler, options));
	};

	// The canvas builds a node's host; the template inside it holds what is the graph's own.
	const hostOf = element => element instanceof Element ? element.closest("[data-flow-node]") : null;
	const contentOf = host => host?.querySelector(".wf-graph-node") ?? null;
	const pane = () => root.querySelector('[data-slot="flow-pane"]');

	// A node says what it follows and what it holds. It is no option of a list, so it is not called selected or not.
	function describe() {
		for (const host of root.querySelectorAll("[data-flow-node]")) {
			const describedBy = contentOf(host)?.dataset.describedby;

			if (describedBy) {
				host.setAttribute("aria-describedby", describedBy);
			}

			host.removeAttribute("aria-selected");
		}
	}

	function placePreview(host) {
		const content = contentOf(host);

		if (!content) {
			return;
		}

		const frame = viewport.getBoundingClientRect();
		const box = host.getBoundingClientRect();
		const below = frame.bottom - box.bottom;
		const zoom = Number(pane()?.dataset.flowViewport?.split("|")[2]) || 1;
		// Previews keep their size however far the graph is zoomed.
		content.style.setProperty("--wf-graph-unscale", String(1 / zoom));
		content.toggleAttribute("data-preview-above", below < PREVIEW_ROOM && box.top - frame.top > below);
	}

	// Whether a node has the focus the keyboard gives; a click focuses too, and is handled as a pointer.
	const hasKeyboardFocus = host => host.matches(":focus-visible");

	const restore = host => contentOf(host)?.removeAttribute("data-preview-dismissed");

	listen(viewport, "keydown", event => {
		if (event.target !== viewport || event.ctrlKey || event.metaKey || event.altKey || !VIEW_KEYS.includes(event.key)) {
			return;
		}

		event.preventDefault();
		view.invokeMethodAsync("PressAsync", event.key).catch(() => { });
	});

	// A pinch sends many small wheel events. They are summed and sent at most once a frame, and not again before the view
	// has taken the last, so that on a slow connection too the zoom stops when the gesture does.
	let zoom = 0;
	let pointer = null;
	let frame = 0;
	let sending = false;

	function schedule() {
		if (!sending && !frame && zoom !== 0) {
			frame = requestAnimationFrame(send);
		}
	}

	function send() {
		const factor = 2 ** zoom;
		frame = 0;
		zoom = 0;
		sending = true;
		view.invokeMethodAsync("ZoomAsync", factor, pointer.x, pointer.y)
			.catch(() => { })
			.finally(() => {
				sending = false;
				schedule();
			});
	}

	listen(viewport, "wheel", event => {
		if (!event.ctrlKey && !event.metaKey) {
			return;
		}

		event.preventDefault();

		// A wheel turned sideways zooms nothing.
		if (event.deltaY === 0) {
			return;
		}

		const box = (pane() ?? viewport).getBoundingClientRect();
		const unit = event.deltaMode === 0 ? 1 : event.deltaMode === 1 ? PIXELS_PER_LINE : box.height;

		pointer = { x: event.clientX - box.left, y: event.clientY - box.top };
		zoom = Math.max(-LARGEST_ZOOM, Math.min(LARGEST_ZOOM, zoom - (event.deltaY * unit * ZOOM_PER_PIXEL)));
		schedule();
	}, { passive: false });

	// The clipped pane never scrolls by itself; the view is moved by panning alone.
	listen(viewport, "scroll", event => {
		if (event.target instanceof Element) {
			event.target.scrollLeft = 0;
			event.target.scrollTop = 0;
		}
	}, { capture: true });

	// Only for the keyboard: panning on a click would move the node from under the pointer before the click lands.
	listen(root, "focusin", event => {
		const host = hostOf(event.target);

		if (!host || !hasKeyboardFocus(host)) {
			return;
		}

		const frame = viewport.getBoundingClientRect();
		const box = host.getBoundingClientRect();

		if (box.left < frame.left || box.right > frame.right || box.top < frame.top || box.bottom > frame.bottom) {
			view.invokeMethodAsync("RevealAsync", host.dataset.flowNode).catch(() => { });
		}

		placePreview(host);
	});

	// Hovering a node anew shows its preview again, even one dismissed while the node kept the focus.
	listen(root, "pointerover", event => {
		const host = hostOf(event.target);

		if (host && !host.contains(event.relatedTarget)) {
			restore(host);
			placePreview(host);
		}
	});

	// A dismissed preview comes back once the node has been left, by the pointer and by the keyboard.
	listen(root, "pointerout", event => {
		const host = hostOf(event.target);

		if (host && !host.contains(event.relatedTarget) && !hasKeyboardFocus(host)) {
			restore(host);
		}
	});

	listen(root, "focusout", event => {
		const host = hostOf(event.target);

		if (host && !host.contains(event.relatedTarget) && !host.matches(":hover")) {
			restore(host);
		}
	});

	// Escape dismisses the preview without moving the pointer or the focus.
	listen(document, "keydown", event => {
		if (event.key !== "Escape") {
			return;
		}

		for (const host of root.querySelectorAll("[data-flow-node]")) {
			if (host.matches(":hover") || hasKeyboardFocus(host)) {
				contentOf(host)?.setAttribute("data-preview-dismissed", "");
			}
		}
	});

	// A large graph draws its nodes as they come into view, and a run that goes on gains some.
	const added = new MutationObserver(describe);
	added.observe(root, { childList: true, subtree: true, attributes: true, attributeFilter: ["data-describedby"] });
	describe();

	return {
		dispose: () => {
			cancelAnimationFrame(frame);
			zoom = 0;
			added.disconnect();
			listeners.forEach(remove => remove());
		}
	};
}
