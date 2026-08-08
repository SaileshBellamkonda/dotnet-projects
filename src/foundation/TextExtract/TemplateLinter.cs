// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Linting;

namespace GoldBull.TextExtract;

/// <summary>
/// Looks for problems in a template that was read without error: states, fields and rules that can never matter, rules that
/// repeat each other, patterns that may backtrack catastrophically, carried values that can be emitted on their own, types that
/// no text of a field can have, examples that fail and names that read like keywords of format version 2.
/// </summary>
/// <remarks>
/// <para>
/// Reading checks that a template is valid; the linter asks whether it is good. Every finding is an ordinary
/// <see cref="Diagnostic"/> of severity <see cref="DiagnosticSeverity.Warning"/> or <see cref="DiagnosticSeverity.Info"/>,
/// never an error: a template that was read is valid whatever the linter says, and no finding changes the format version of
/// a template. The linter reads the template and nothing else. It never changes the template, never extracts and runs no
/// input except the inputs of the embedded examples of a template of format version 2 or later.
/// </para>
/// <para>
/// The findings are these. <c>TX0601</c> is a state that no goto from a state that can be entered leads to, although some
/// goto names it. <c>TX0602</c> is a field that is referenced, but only by rules that never run or abort, so no record
/// holds its value. <c>TX0603</c> is a rule that repeats an earlier rule of the same state, same pattern and same actions.
/// <c>TX0604</c> is a pattern whose repeated parts can split the same text in many ways. <c>TX0605</c> is a state whose name
/// differs only in case from an earlier state. <c>TX0606</c> is a field or state of a template of format version 1 whose name
/// is a keyword of format version 2 (<c>example</c>, <c>input</c>, <c>expect</c>). <c>TX0607</c> is a rule that can never fire,
/// because an earlier rule of its state matches every line and does not fall through. <c>TX0608</c> is a template that emits at
/// the end of the input, carries a field and requires no field, so that a record of carried values alone can be emitted.
/// <c>TX0609</c> is a typed field whose pattern cannot match any text of its type. The checks of <c>TX0607</c> and <c>TX0609</c>
/// are conservative: they report what they can show from the characters of a pattern. The failing examples of a template of
/// format version 2 or later are reported with the codes <c>TX1110</c>, <c>TX1111</c> and <c>TX1112</c> of
/// <see cref="TextExtractTemplate.CheckExamples(ExtractOptions?, CancellationToken)"/>, unchanged.
/// </para>
/// <para>
/// Reading already reports some problems as warnings or information and the linter does not repeat them: a field that no rule
/// references (<c>TX0112</c>, a warning), a state that no goto names (<c>TX0206</c>, a warning) and a rule that runs on the
/// backtracking engine (<c>TX0310</c>, information). Reading rejects what cannot work, so a regular expression that does not compile, a duplicate field name
/// and an unknown goto target are errors of <see cref="TextExtractTemplate.Parse(string, TemplateOptions?)"/> and are never
/// findings.
/// </para>
/// <para>
/// The check for a pattern that may backtrack catastrophically is a conservative heuristic over the text of the expanded
/// pattern, not an analysis of the regular-expression engine: it reports only a repetition that it can show to be ambiguous,
/// so it misses some risky patterns and does not flag the common linear shapes such as <c>\S+</c>, <c>.*</c> or
/// <c>\S+(\s\S+)*</c>. A repeated group that can stop after its first repetition and ends the pattern, with nothing after it
/// that can fail, is not reported, because the match is then complete when the loop ends. The finding says what the pattern can cost the engine; how much that matters
/// depends on the rule. A rule with a screen runs the backtracking engine only on the lines it matches, because the screen
/// rejects any other line in linear time; a rule without a screen (<c>TX0310</c>) runs it on every line. Its work is bounded
/// for every pattern.
/// </para>
/// <para>
/// A finding about a rule is positioned at the line of the rule with column 0; the rule of <c>TX0607</c> is the one that can
/// never fire. A finding about a state or a field is positioned at the line and column of its name: the state of <c>TX0601</c> and
/// <c>TX0605</c> (the later of the two), the field of <c>TX0602</c>, <c>TX0609</c> and <c>TX0608</c> (the first carried field) and
/// the field or state of <c>TX0606</c>. The findings of the examples keep the position of the <c>example</c>
/// keyword. <see cref="Diagnostic.Source"/> is <see langword="null"/>. The findings are ordered by line, then column, then code;
/// findings with the same position and code keep the order in which the linter found them, which depends on the template only.
/// The same template always gives the same list.
/// </para>
/// </remarks>
/// <seealso cref="Diagnostic"/>
/// <seealso cref="DiagnosticCodes"/>
/// <seealso cref="TextExtractTemplate"/>
public static class TemplateLinter
{
	/// <summary>
	/// Lints a template and returns its findings.
	/// </summary>
	/// <param name="template">The template to lint, as returned by <see cref="TextExtractTemplate.Parse(string, TemplateOptions?)"/>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe before each rule and typed field is examined and while the examples are checked.</param>
	/// <returns>
	/// The findings, ordered by line, then column, then code; the list is empty when the template has none. The list cannot be
	/// changed by the caller.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="template"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is observed cancelled.</exception>
	/// <remarks>
	/// <para>
	/// The method never throws for a template that was read: every problem it finds is a finding. It reads no file and
	/// changes nothing, so it is safe to call from several threads on the same template. A cancelled call returns no partial
	/// list.
	/// </para>
	/// </remarks>
	public static IReadOnlyList<Diagnostic> Lint(TextExtractTemplate template, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(template);

		cancellationToken.ThrowIfCancellationRequested();
		List<Diagnostic> findings = [];
		StructureFindings.Collect(template, findings, cancellationToken);
		PatternFindings.Collect(template, findings, cancellationToken);
		TypeFindings.Collect(template, findings, cancellationToken);
		NameFindings.Collect(template, findings);
		findings.AddRange(template.CheckExamples(cancellationToken: cancellationToken));

		// The sort is stable, so findings with the same position and code keep the order in which they were found.
		Diagnostic[] ordered = [.. findings.OrderBy(static finding => finding.Line).ThenBy(static finding => finding.Column).ThenBy(static finding => finding.Code, StringComparer.Ordinal)];
		return Array.AsReadOnly(ordered);
	}
}
