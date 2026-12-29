// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Utils.Markers;

namespace GoldBull.Workflow.Steps.Jira.Internal;

/// <summary>The label of an issue that names the idempotency key it was made for.</summary>
internal static class JiraMarker
{
	// Every marker of a key starts with this
	private const string PREFIX = "gb-idem-";

	/// <summary>The label for a key.</summary>
	/// <param name="key">The idempotency key.</param>
	/// <returns>The label.</returns>
	/// <exception cref="ArgumentException">The key is <see langword="null"/>, empty or blank.</exception>
	public static string Label(string key) => IdempotencyMarker.For(key);

	/// <summary>Says whether a label is the marker of a key.</summary>
	/// <param name="label">The label.</param>
	/// <returns><see langword="true"/> when it is one.</returns>
	public static bool IsMarker(string? label) => label?.StartsWith(PREFIX, StringComparison.OrdinalIgnoreCase) == true;

	/// <summary>Takes the labels of workflow input, none of which may claim a key.</summary>
	/// <param name="labels">The labels.</param>
	/// <returns>The labels.</returns>
	/// <exception cref="ArgumentException">A label is missing, holds white space or looks like the marker of a key.</exception>
	public static IReadOnlyList<string> Checked(IReadOnlyList<string> labels)
		=> labels.Any(static label => string.IsNullOrEmpty(label) || label.Any(char.IsWhiteSpace) || IsMarker(label))
			? throw new ArgumentException($"A label holds no white space and does not start with '{PREFIX}'.", nameof(labels))
			: labels;
}
