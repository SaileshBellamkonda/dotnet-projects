// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Ui.Services;

/// <summary>
/// Hands a drafted connector document from the import screen to the publish screen. One per circuit or browser
/// application, so that the document travels neither in an address nor through the browser.
/// </summary>
internal sealed class ConnectorDraft
{
	private (string TaskHub, string Document)? _draft;

	/// <summary>Keeps a draft for the publish screen of a hub.</summary>
	/// <param name="taskHub">The hub the draft was made for.</param>
	/// <param name="document">The document text.</param>
	public void Keep(string taskHub, string document) => _draft = (taskHub, document);

	/// <summary>Takes the draft of a hub. A draft is given once.</summary>
	/// <param name="taskHub">The hub that asks.</param>
	/// <returns>The document, or <see langword="null"/> when none is kept for the hub.</returns>
	public string? Take(string taskHub)
	{
		string? document = _draft is { } draft && string.Equals(draft.TaskHub, taskHub, StringComparison.Ordinal) ? draft.Document : null;
		_draft = null;

		return document;
	}
}
