// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.AzureDevOps.Internal;

/// <summary>
/// Keeps text of workflow input from claiming an idempotency key. A work item names its key with a tag, a comment of a work item with a line at its
/// end, and a thread of a pull request with a hidden comment; each holds the marker of <see cref="GoldBull.Utils.Markers.IdempotencyMarker"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
internal static class AzureDevOpsMarker
{
	// The start of every marker
	private const string PREFIX = "gb-idem-";

	/// <summary>Says whether a tag would name a key.</summary>
	/// <param name="tag">The tag, without spaces around it.</param>
	/// <returns><see langword="true"/> when the tag starts as a marker does, in any casing.</returns>
	public static bool IsMarker(string tag) => tag.StartsWith(PREFIX, StringComparison.OrdinalIgnoreCase);

	/// <summary>Breaks what looks like a marker in a text, so that it cannot claim a key.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The text without such a marker.</returns>
	public static string Break(string text) => text.Replace(PREFIX, "gb idem ", StringComparison.OrdinalIgnoreCase);
}
