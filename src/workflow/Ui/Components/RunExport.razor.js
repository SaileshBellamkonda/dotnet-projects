// Hands a file that RunExport.razor made to the browser as a download. The content comes as a .NET stream reference,
// which works the same over a server's circuit and in the browser.

export async function download(fileName, contentType, content) {
	const buffer = await content.arrayBuffer();
	const url = URL.createObjectURL(new Blob([buffer], { type: contentType }));
	const link = document.createElement("a");

	link.href = url;
	link.download = fileName;
	document.body.append(link);
	link.click();
	link.remove();

	// Revoked later: a browser may read the address only after the click has returned.
	setTimeout(() => URL.revokeObjectURL(url), 10000);
}
