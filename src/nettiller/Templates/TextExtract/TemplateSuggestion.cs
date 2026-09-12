// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// The template that <see cref="TemplateSuggester.Suggest(string, TemplateSuggestionOptions)"/> and <see cref="TemplateSuggester.Suggest(IReadOnlyList{string}, TemplateSuggestionOptions)"/> suggest for one or more samples, with the outcome of the check that the method makes on it.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Source"/> is the text of a template; <see cref="Template"/> is that text read by the engine. The check reads the text (the diagnostics of reading), lints the template and extracts each sample with it
/// (the diagnostics of the runs, in the order of the samples), in that order, and puts every diagnostic into <see cref="Diagnostics"/>. A suggestion is a starting point: a template that extracts the samples can still miss lines of
/// other outputs of the same command, so it is worth reviewing before it is kept.
/// </para>
/// <para>
/// The template holds only the text that names columns and keys (the header line of a table, the keys of the key and value lines); no value of the sample is copied into it.
/// </para>
/// </remarks>
public sealed record TemplateSuggestion
{
	/// <summary>Gets the text of the suggested template.</summary>
	/// <value>A template of format version 2, or of format version 1 when types were not inferred. Never empty.</value>
	public required string Source { get; init; }

	/// <summary>Gets the suggested template as the engine read it.</summary>
	/// <value>The template read from <see cref="Source"/>, or <see langword="null"/> when the engine refused the text; <see cref="Diagnostics"/> then holds the errors.</value>
	public TextExtractTemplate? Template { get; init; }

	/// <summary>Gets the diagnostics of the check that the method made on the suggestion.</summary>
	/// <value>The diagnostics of reading <see cref="Source"/>, then the findings of the linter, then the diagnostics of extracting each sample; empty when there is none. A template that extracted the samples cleanly has none of severity <see cref="DiagnosticSeverity.Warning"/> or above. A template for a table with columns at fixed positions has an information that its row rule runs on the backtracking engine.</value>
	public required IReadOnlyList<Diagnostic> Diagnostics { get; init; }

	/// <summary>Gets a value that tells whether the engine extracted every sample with the suggested template.</summary>
	/// <value>
	/// <see langword="true"/> when the template was read and, for every sample, the extraction succeeded and yielded one record for each row, block or line that the sample has in the shape of the suggestion, and at least one;
	/// otherwise <see langword="false"/>. The records are compared with those rows, blocks or lines value by value and not only counted, so a key and value line whose value no rule takes makes the value <see langword="false"/> too.
	/// In a table, a line between its header (its first row when it has none) and its last row that is not a row (a line whose cells the shape cannot place) makes the value <see langword="false"/>, also when a rule takes that line
	/// as a record, so a table that the template cannot take whole is not reported as extracted. So does a line of the header's words that its sample does not show to be a header (see <see cref="TemplateSuggester"/>), because it may be
	/// data that the template drops. So does a line above the header that has the shape of a row and would be passed over, although every row below the header gives its
	/// record: a line that looks like data (at least half of its cells repeat a value of their column, or have a digit where every value of the column has one), and, above a header that a sample borrowed from another for a table
	/// of words (see <see cref="TemplateSuggester"/>), every such line. Such a borrowing sample's own line of the header's words makes the value <see langword="false"/> too, because it may be data. Other text
	/// after the last row of a table is not judged.
	/// </value>
	public bool ExtractsSample { get; init; }
}
