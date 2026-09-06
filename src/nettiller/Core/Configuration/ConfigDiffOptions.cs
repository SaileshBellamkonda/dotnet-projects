// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Options for <see cref="ConfigDiff.Compare(string, string, ConfigDiffOptions)"/>.
/// </summary>
/// <remarks>
/// <para>
/// An immutable set of <see langword="init"/>-only settings for <see cref="ConfigDiff.Compare(string, string, ConfigDiffOptions)"/>, which uses the defaults when it is
/// given <see langword="null"/>. An instance can be shared across calls and threads.
/// </para>
/// <para>
/// The size bounds protect the process rather than shape the result: a comparison that exceeds <see cref="MaxLines"/> lines per side or an edit script longer than
/// <see cref="MaxEditDistance"/> does not throw, it returns a <see cref="ConfigDiffResult"/> flagged <see cref="ConfigDiffResult.TooLarge"/>. Out-of-range values are
/// refused by <c>Compare</c> with an <see cref="ArgumentException"/>: a negative <see cref="ContextLines"/>, a bound that is not positive, and a
/// <see cref="MaxEditDistance"/> above <see cref="MAX_SUPPORTED_EDIT_DISTANCE"/> (the memory of the search grows with the square of the distance).
/// </para>
/// <para>
/// <see cref="IgnorePatterns"/> removes volatile lines from both sides before they are compared. The patterns run culture invariant and are built for the linear-time regular expression engine
/// whenever the pattern allows it. A pattern with a construct that engine does not support (such as a lookaround or a back reference) runs on the backtracking engine with a match timeout, and a pattern
/// that exceeds it makes <c>Compare</c> throw a <see cref="RegexMatchTimeoutException"/>.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed record ConfigDiffOptions
{
	/// <summary>The default number of context lines around a change.</summary>
	public const int DEFAULT_CONTEXT_LINES = 3;

	/// <summary>The default cap on the size of the edit script before the diff gives up.</summary>
	public const int DEFAULT_MAX_EDIT_DISTANCE = 2000;

	/// <summary>The default cap on the number of lines per side before the diff gives up.</summary>
	public const int DEFAULT_MAX_LINES = 200_000;

	/// <summary>The largest value <see cref="MaxEditDistance"/> may have.</summary>
	/// <remarks>
	/// The diff keeps one snapshot of its search state per edit it tries, so its memory grows with the square of the edit distance: at this bound the worst case is
	/// about 100 MB (5,000 squared integers of 4 bytes), and an unbounded value would let two large, unrelated configurations exhaust the memory of the process before the
	/// diff gives up.
	/// </remarks>
	public const int MAX_SUPPORTED_EDIT_DISTANCE = 5_000;

	/// <summary>Gets the number of unchanged context lines shown around each change.</summary>
	/// <value>A non-negative count. Defaults to <see cref="DEFAULT_CONTEXT_LINES"/>.</value>
	public int ContextLines { get; init; } = DEFAULT_CONTEXT_LINES;

	/// <summary>Gets regular expressions for lines that are excluded from the comparison.</summary>
	/// <value>Patterns matched against each line (a line that matches any is ignored on both sides); <see langword="null"/> or empty for none.</value>
	/// <remarks>
	/// Typically the volatile-line patterns of a platform, or <see cref="ConfigNormalizer"/> already applied. Patterns
	/// run culture invariant, on the linear-time engine when the pattern allows it and otherwise with a match timeout.
	/// </remarks>
	public IReadOnlyList<string>? IgnorePatterns { get; init; }

	/// <summary>Gets the largest edit script (added plus removed lines) the diff computes.</summary>
	/// <value>A positive count of at most <see cref="MAX_SUPPORTED_EDIT_DISTANCE"/>. Defaults to
	/// <see cref="DEFAULT_MAX_EDIT_DISTANCE"/>. Beyond it the result is <see cref="ConfigDiffResult.TooLarge"/>. A larger
	/// value makes <see cref="ConfigDiff.Compare(string, string, ConfigDiffOptions)"/> throw an
	/// <see cref="ArgumentException"/>.</value>
	public int MaxEditDistance { get; init; } = DEFAULT_MAX_EDIT_DISTANCE;

	/// <summary>Gets the largest number of lines per side the diff accepts.</summary>
	/// <value>A positive count. Defaults to <see cref="DEFAULT_MAX_LINES"/>. Beyond it the result is <see cref="ConfigDiffResult.TooLarge"/>.</value>
	public int MaxLines { get; init; } = DEFAULT_MAX_LINES;
}
