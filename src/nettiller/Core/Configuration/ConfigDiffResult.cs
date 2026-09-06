// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// The outcome of comparing two configuration texts.
/// </summary>
/// <remarks>
/// <para>
/// When <see cref="TooLarge"/> is <see langword="true"/> the diff was not computed: <see cref="Hunks"/> is empty and the
/// counts are a summary (the number of lines whose occurrence count differs), not an edit script. Diff text carries
/// configuration lines; redact the inputs first when the result leaves a trust boundary.
/// </para>
/// </remarks>
public sealed record ConfigDiffResult
{
	/// <summary>Gets whether the two texts are identical (after ignoring lines).</summary>
	/// <value><see langword="true"/> when there is nothing to show and the diff was not too large.</value>
	public bool AreEqual { get; init; }

	/// <summary>Gets whether the inputs exceeded the configured limits so that no edit script was computed.</summary>
	/// <value><see langword="true"/> for a summary-only result.</value>
	public bool TooLarge { get; init; }

	/// <summary>Gets the number of added lines.</summary>
	/// <value>An exact count, or a summary count when <see cref="TooLarge"/> is set.</value>
	public int AddedCount { get; init; }

	/// <summary>Gets the number of removed lines.</summary>
	/// <value>An exact count, or a summary count when <see cref="TooLarge"/> is set.</value>
	public int RemovedCount { get; init; }

	/// <summary>Gets the hunks of the diff in order.</summary>
	/// <value>The hunks; empty when the texts are equal or the diff was too large.</value>
	public IReadOnlyList<ConfigDiffHunk> Hunks { get; init; } = [];

	/// <summary>Renders the diff in unified diff format.</summary>
	/// <param name="oldLabel">The label of the old text in the <c>---</c> header.</param>
	/// <param name="newLabel">The label of the new text in the <c>+++</c> header.</param>
	/// <returns>The unified diff with <c>\n</c> line endings; empty when the texts are equal.</returns>
	/// <remarks>A too-large result renders a single comment line that states the added and removed counts.</remarks>
	public string ToUnifiedDiff(string oldLabel = "a", string newLabel = "b")
	{
		ArgumentNullException.ThrowIfNull(oldLabel);
		ArgumentNullException.ThrowIfNull(newLabel);

		if (TooLarge)
		{
			return string.Create(CultureInfo.InvariantCulture, $"# diff too large to compute: +{AddedCount} -{RemovedCount} lines differ\n");
		}

		if (Hunks.Count == 0)
		{
			return string.Empty;
		}

		StringBuilder builder = new();
		builder.Append("--- ").Append(oldLabel).Append('\n');
		builder.Append("+++ ").Append(newLabel).Append('\n');
		foreach (ConfigDiffHunk hunk in Hunks)
		{
			builder.Append(CultureInfo.InvariantCulture, $"@@ -{hunk.OldStart},{hunk.OldCount} +{hunk.NewStart},{hunk.NewCount} @@\n");
			foreach (ConfigDiffLine line in hunk.Lines)
			{
				builder.Append(line.Kind switch
				{
					ConfigDiffLineKind.Added => '+',
					ConfigDiffLineKind.Removed => '-',
					_ => ' ',
				});
				builder.Append(line.Text).Append('\n');
			}
		}

		return builder.ToString();
	}
}
