// The JavaScript initializer of the component kit. Blazor loads it by its name when it starts, in every application that
// references the package, so no screen and no host has to ask for it.

// The Select of Lumeo handles Enter and the space bar itself, and the browser then makes a click of the same key. That
// click closes the list that the key opened, or, where the key is handled at once as in WebAssembly, opens again the list
// that the key chose from. So no click is made of these two keys on the button of a select and on its list. Nothing else
// is stopped: Lumeo still receives the key, and a field that searches a list keeps its space bar.
const SELECT = "[data-slot='select-trigger'], [data-slot='select-content']";

function makeNoClick(event) {
	if ((event.key === "Enter" || event.key === " ") && event.target.matches?.(SELECT)) {
		event.preventDefault();
	}
}

// The listeners capture, because the list is gone from the page by the time its event would bubble up. The space bar
// clicks on its release in some browsers, so the release is covered too. The browser keeps one listener however often the
// same function is added.
function listen() {
	document.addEventListener("keydown", makeNoClick, true);
	document.addEventListener("keyup", makeNoClick, true);
}

// A Blazor Web App calls the first, a standalone WebAssembly or an older server application the second.
export function beforeWebStart() {
	listen();
}

export function beforeStart() {
	listen();
}
