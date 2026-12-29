// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Utils.Markers;

namespace GoldBull.Workflow.Steps.GitHub.Internal;

/// <summary>The hidden comment under a text that names the idempotency key it was made for.</summary>
internal static class GitHubMarker
{
	/// <summary>The comment for a key.</summary>
	/// <param name="key">The idempotency key.</param>
	/// <returns>The comment, which GitHub keeps and does not show.</returns>
	/// <exception cref="ArgumentException">The key is <see langword="null"/>, empty or blank.</exception>
	public static string Comment(string key) => $"<!-- {IdempotencyMarker.For(key)} -->";

	/// <summary>Puts the comment of a key under a text.</summary>
	/// <param name="text">The text, or <see langword="null"/>.</param>
	/// <param name="comment">The comment.</param>
	/// <returns>The text with the comment under it.</returns>
	public static string Under(string? text, string comment) => string.IsNullOrEmpty(text) ? comment : $"{text}\n\n{comment}";

	/// <summary>Breaks what looks like a marker in a text of workflow input, so that it cannot claim a key.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The text without such a comment.</returns>
	public static string Break(string text) => text.Replace("<!-- gb-idem-", "<!-- gb idem ", StringComparison.Ordinal);
}
