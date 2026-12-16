// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

/// <summary>
/// Creates the diagnostics of the template reader and of the extraction runner with the exact message of each code.
/// </summary>
/// <remarks>
/// <para>
/// Every method takes the position of the diagnostic first, then the values that fill the placeholders of the message.
/// Text that comes from the template author is cut to 64 characters and shown without control characters; numbers are
/// written with the invariant culture.
/// </para>
/// </remarks>
internal static partial class DiagnosticFactory
{
	/// <summary>
	/// Creates the diagnostic for a text longer than the size limit; it is positioned at 1:1.
	/// </summary>
	/// <param name="length">The value that fills the placeholder of the message.</param>
	/// <param name="limit">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0001</c> diagnostic.</returns>
	internal static Diagnostic TextTooLarge(int length, int limit) =>
		Create(DiagnosticCodes.TX0001, DiagnosticSeverity.Error, "The text has " + Format(length) + " characters; the limit is " + Format(limit) + ".", 1, 1);

	/// <summary>
	/// Creates the diagnostic for a first directive that is not the header.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0002</c> diagnostic.</returns>
	internal static Diagnostic MissingHeader(int line, int column) =>
		Create(DiagnosticCodes.TX0002, DiagnosticSeverity.Error, "The first directive must be 'textextract 1', 'textextract 2' or 'textextract 3'.", line, column);

	/// <summary>
	/// Creates the diagnostic for a header whose version is not 1, 2 or 3.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="version">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0003</c> diagnostic.</returns>
	internal static Diagnostic UnsupportedVersion(int line, int column, string version) =>
		Create(DiagnosticCodes.TX0003, DiagnosticSeverity.Error, "Format version '" + TextCutter.Cut(version) + "' is not supported; this engine reads versions 1 to 3.", line, column);

	/// <summary>
	/// Creates the diagnostic for a character that cannot be part of any token.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="shown">The value that fills the placeholder of the message.</param>
	/// <param name="codePoint">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0004</c> diagnostic.</returns>
	internal static Diagnostic InvalidCharacter(int line, int column, string shown, int codePoint) =>
		Create(DiagnosticCodes.TX0004, DiagnosticSeverity.Error, "Unexpected character '" + shown + "' (U+" + FormatCodePoint(codePoint) + "); patterns go in backticks and strings in double quotes.", line, column);

	/// <summary>
	/// Creates the diagnostic for a control character inside a literal.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="codePoint">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0005</c> diagnostic.</returns>
	internal static Diagnostic ControlCharacter(int line, int column, int codePoint) =>
		Create(DiagnosticCodes.TX0005, DiagnosticSeverity.Error, "Control character U+" + FormatCodePoint(codePoint) + " is not allowed in a pattern or string.", line, column);

	/// <summary>
	/// Creates the diagnostic for a pattern literal that is not closed on its line.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0006</c> diagnostic.</returns>
	internal static Diagnostic UnterminatedPattern(int line, int column) =>
		Create(DiagnosticCodes.TX0006, DiagnosticSeverity.Error, "The pattern starting here is not closed by a backtick on the same line.", line, column);

	/// <summary>
	/// Creates the diagnostic for a string literal that is not closed on its line.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0007</c> diagnostic.</returns>
	internal static Diagnostic UnterminatedString(int line, int column) =>
		Create(DiagnosticCodes.TX0007, DiagnosticSeverity.Error, "The string starting here is not closed by a double quote on the same line.", line, column);

	/// <summary>
	/// Creates the diagnostic for an unsupported backslash sequence in a string.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0008</c> diagnostic.</returns>
	internal static Diagnostic InvalidStringEscape(int line, int column) =>
		Create(DiagnosticCodes.TX0008, DiagnosticSeverity.Error, "Only \\\" and \\\\ may follow a backslash in a string.", line, column);

	/// <summary>
	/// Creates the diagnostic for a second header line.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="keyword">The keyword of the first header line, <c>textextract</c> or <c>catalog</c>.</param>
	/// <param name="version">The version token of the first header line as written, or the empty text when it has none.</param>
	/// <returns>The <c>TX0009</c> diagnostic.</returns>
	internal static Diagnostic DuplicateHeader(int line, int column, string keyword, string version) =>
		Create(DiagnosticCodes.TX0009, DiagnosticSeverity.Error, "The header '" + keyword + (version.Length == 0 ? string.Empty : " " + TextCutter.Cut(version)) + "' appears more than once.", line, column);

	/// <summary>
	/// Creates the diagnostic for a line that starts with a literal or a comma.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="keywords">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0010</c> diagnostic.</returns>
	internal static Diagnostic ExpectedKeyword(int line, int column, string keywords) =>
		Create(DiagnosticCodes.TX0010, DiagnosticSeverity.Error, "A line must start with a keyword: " + keywords + ".", line, column);

	/// <summary>
	/// Creates the diagnostic for a line that starts with an unknown word.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="word">The value that fills the placeholder of the message.</param>
	/// <param name="suggestion">The word that was probably meant, or <see langword="null"/> for none; the reader of catalogs gives none.</param>
	/// <returns>The <c>TX0011</c> diagnostic.</returns>
	internal static Diagnostic UnknownKeyword(int line, int column, string word, string? suggestion = null) =>
		Create(DiagnosticCodes.TX0011, DiagnosticSeverity.Error, "Unknown keyword '" + TextCutter.Cut(word) + "'." + DidYouMean(suggestion), line, column);

	/// <summary>
	/// Creates the diagnostic for extra tokens after a complete directive.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="text">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0012</c> diagnostic.</returns>
	internal static Diagnostic UnexpectedToken(int line, int column, string text) =>
		Create(DiagnosticCodes.TX0012, DiagnosticSeverity.Error, "Unexpected '" + TextCutter.Cut(text) + "'; the line should end here.", line, column);

	/// <summary>
	/// Creates the diagnostic for an <c>example</c> line that is not followed by a string.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0501</c> diagnostic.</returns>
	internal static Diagnostic MalformedExample(int line, int column) =>
		Create(DiagnosticCodes.TX0501, DiagnosticSeverity.Error, "Expected: example \"NAME\".", line, column);

	/// <summary>
	/// Creates the diagnostic for an <c>input</c> or <c>expect</c> line before any <c>example</c> line.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0503</c> diagnostic.</returns>
	internal static Diagnostic ClauseOutsideExample(int line, int column) =>
		Create(DiagnosticCodes.TX0503, DiagnosticSeverity.Error, "An input or expect line must follow an example line.", line, column);

	/// <summary>
	/// Creates the diagnostic for an <c>input</c> line that is not followed by a pattern literal.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0504</c> diagnostic.</returns>
	internal static Diagnostic MalformedInput(int line, int column) =>
		Create(DiagnosticCodes.TX0504, DiagnosticSeverity.Error, "Expected: input `TEXT`.", line, column);

	/// <summary>
	/// Creates the diagnostic for an <c>expect</c> line with no cell, or a cell that is not a name followed by a value.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0505</c> diagnostic.</returns>
	internal static Diagnostic MalformedExpectation(int line, int column) =>
		Create(DiagnosticCodes.TX0505, DiagnosticSeverity.Error, "Expected: expect NAME VALUE[, NAME VALUE ...]; a VALUE is an integer, true, false or a \"string\".", line, column);

	/// <summary>
	/// Creates the diagnostic for an <c>expect</c> line whose cells are not separated by single commas.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0506</c> diagnostic.</returns>
	internal static Diagnostic MalformedCellList(int line, int column) =>
		Create(DiagnosticCodes.TX0506, DiagnosticSeverity.Error, "Cells are separated by single commas, and the line must not start or end with a comma.", line, column);

	/// <summary>
	/// Creates the diagnostic for a name in an <c>expect</c> line that is not a declared field.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0507</c> diagnostic.</returns>
	internal static Diagnostic UnknownExampleField(int line, int column, string name) =>
		Create(DiagnosticCodes.TX0507, DiagnosticSeverity.Error, "Field '" + TextCutter.Cut(name) + "' is not declared.", line, column);

	/// <summary>
	/// Creates the diagnostic for a scalar field that an <c>expect</c> line gives more than once.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0508</c> diagnostic.</returns>
	internal static Diagnostic DuplicateExampleCell(int line, int column, string name) =>
		Create(DiagnosticCodes.TX0508, DiagnosticSeverity.Error, "Field '" + TextCutter.Cut(name) + "' is given twice in one expect line; only a list field takes several items.", line, column);

	/// <summary>
	/// Creates the diagnostic for an expected value that is not valid for the type of its field.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <param name="type">The type word of the field, in lower case.</param>
	/// <returns>The <c>TX0509</c> diagnostic.</returns>
	internal static Diagnostic InvalidExampleValue(int line, int column, string name, string type) =>
		Create(DiagnosticCodes.TX0509, DiagnosticSeverity.Error, "The text for field '" + TextCutter.Cut(name) + "' is not a valid " + type + ".", line, column);

	/// <summary>
	/// Creates the diagnostic for a <c>field</c>, <c>state</c> or <c>match</c> line after an <c>example</c> line.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="keyword">The keyword of the line.</param>
	/// <returns>The <c>TX0510</c> diagnostic.</returns>
	internal static Diagnostic DirectiveAfterExamples(int line, int column, string keyword) =>
		Create(DiagnosticCodes.TX0510, DiagnosticSeverity.Error, "A " + keyword + " line cannot follow an example.", line, column);

	/// <summary>
	/// Creates the warning for a state that no goto from a state that can be entered leads to.
	/// </summary>
	/// <param name="line">The 1-based line of the template that declares the state.</param>
	/// <param name="column">The 1-based column of the name of the state.</param>
	/// <param name="name">The name of the state.</param>
	/// <returns>The <c>TX0601</c> diagnostic.</returns>
	internal static Diagnostic StateNeverEntered(int line, int column, string name) =>
		Create(DiagnosticCodes.TX0601, DiagnosticSeverity.Warning, "State '" + TextCutter.Cut(name) + "' can never be entered: every goto that names it is in a state that can never be entered.", line, column);

	/// <summary>
	/// Creates the warning for a field that only rules that never run or abort reference.
	/// </summary>
	/// <param name="line">The 1-based line of the template that declares the field.</param>
	/// <param name="column">The 1-based column of the name of the field.</param>
	/// <param name="name">The name of the field.</param>
	/// <returns>The <c>TX0602</c> diagnostic.</returns>
	internal static Diagnostic FieldNeverRecorded(int line, int column, string name) =>
		Create(DiagnosticCodes.TX0602, DiagnosticSeverity.Warning, "Field '" + TextCutter.Cut(name) + "' is never recorded: every rule that references it is in a state that can never be entered or aborts the extraction.", line, column);

	/// <summary>
	/// Creates the warning for a rule that repeats an earlier rule of the same state.
	/// </summary>
	/// <param name="line">The 1-based line of the repeated rule.</param>
	/// <param name="column">The 1-based column, or <c>0</c>.</param>
	/// <param name="firstLine">The line of the earlier rule.</param>
	/// <param name="state">The name of the state.</param>
	/// <returns>The <c>TX0603</c> diagnostic.</returns>
	internal static Diagnostic DuplicateRule(int line, int column, int firstLine, string state) =>
		Create(DiagnosticCodes.TX0603, DiagnosticSeverity.Warning, "This rule repeats the rule at line " + Format(firstLine) + " of state '" + TextCutter.Cut(state) + "': same pattern and same actions.", line, column);

	/// <summary>
	/// Creates the warning for a rule whose pattern may backtrack catastrophically.
	/// </summary>
	/// <param name="line">The 1-based line of the rule.</param>
	/// <param name="column">The 1-based column, or <c>0</c>.</param>
	/// <param name="reason">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0604</c> diagnostic.</returns>
	internal static Diagnostic BacktrackingRisk(int line, int column, string reason) =>
		Create(DiagnosticCodes.TX0604, DiagnosticSeverity.Warning, "The pattern of this rule may backtrack catastrophically: " + reason + ".", line, column);

	/// <summary>
	/// Creates the information for a state whose name differs only in case from an earlier state.
	/// </summary>
	/// <param name="line">The 1-based line of the template that declares the later state.</param>
	/// <param name="column">The 1-based column of the name of the later state.</param>
	/// <param name="name">The name of the later state.</param>
	/// <param name="other">The name of the earlier state.</param>
	/// <returns>The <c>TX0605</c> diagnostic.</returns>
	internal static Diagnostic StateNameDiffersInCase(int line, int column, string name, string other) =>
		Create(DiagnosticCodes.TX0605, DiagnosticSeverity.Info, "State '" + TextCutter.Cut(name) + "' differs only in case from state '" + TextCutter.Cut(other) + "' declared earlier; state names are case-sensitive, so they are two states.", line, column);

	/// <summary>
	/// Creates the information for a field or state of a template of format version 1 whose name is a keyword of format version 2.
	/// </summary>
	/// <param name="line">The 1-based line of the template that declares the field or state.</param>
	/// <param name="column">The 1-based column of the name of the field or state.</param>
	/// <param name="kind">The value that fills the placeholder of the message: <c>Field</c> or <c>State</c>.</param>
	/// <param name="name">The name.</param>
	/// <returns>The <c>TX0606</c> diagnostic.</returns>
	internal static Diagnostic VersionTwoKeywordName(int line, int column, string kind, string name) =>
		Create(DiagnosticCodes.TX0606, DiagnosticSeverity.Info, kind + " '" + TextCutter.Cut(name) + "' is spelled like a keyword of format version 2; the name stays valid, but another name avoids confusion if the template moves to format version 2.", line, column);

	/// <summary>
	/// Creates the information for a rule that follows a rule of its state that matches every line and does not fall through.
	/// </summary>
	/// <param name="line">The 1-based line of the rule that can never fire.</param>
	/// <param name="column">The 1-based column, or <c>0</c>.</param>
	/// <param name="catchAllLine">The line of the rule that matches every line.</param>
	/// <param name="state">The name of the state.</param>
	/// <returns>The <c>TX0607</c> diagnostic.</returns>
	internal static Diagnostic DeadRuleAfterCatchAll(int line, int column, int catchAllLine, string state) =>
		Create(DiagnosticCodes.TX0607, DiagnosticSeverity.Info, "This rule can never fire: the rule at line " + Format(catchAllLine) + " of state '" + TextCutter.Cut(state) + "' matches every line and does not fall through.", line, column);

	/// <summary>
	/// Creates the information for a carried field of a template that emits at the end of the input and requires no field.
	/// </summary>
	/// <param name="line">The 1-based line of the template that declares the field.</param>
	/// <param name="column">The 1-based column of the name of the field.</param>
	/// <param name="name">The name of the field.</param>
	/// <returns>The <c>TX0608</c> diagnostic.</returns>
	internal static Diagnostic CarryEmitsAtEnd(int line, int column, string name) =>
		Create(DiagnosticCodes.TX0608, DiagnosticSeverity.Info, "Field '" + TextCutter.Cut(name) + "' is carried, the pending record is emitted at the end of the input and no field is required, so a record that holds only carried values can be emitted.", line, column);

	/// <summary>
	/// Creates the information for a typed field whose pattern cannot match a text of its type.
	/// </summary>
	/// <param name="line">The 1-based line of the template that declares the field.</param>
	/// <param name="column">The 1-based column of the name of the field.</param>
	/// <param name="name">The name of the field.</param>
	/// <param name="type">The type word of the field.</param>
	/// <returns>The <c>TX0609</c> diagnostic.</returns>
	internal static Diagnostic TypeNeverConverts(int line, int column, string name, string type) =>
		Create(DiagnosticCodes.TX0609, DiagnosticSeverity.Info, "The pattern of field '" + TextCutter.Cut(name) + "' cannot match any text of type " + type + ", so no captured text of the field has a typed value.", line, column);

	private static Diagnostic Create(string code, DiagnosticSeverity severity, string message, int line, int column, string? source = null) =>
		new(code, severity, message, line, column, source);

	// The sentence that ends a message about an unknown name or word when one is close to what was written.
	private static string DidYouMean(string? suggestion) =>
		suggestion is null ? string.Empty : " Did you mean '" + TextCutter.Cut(suggestion) + "'?";

	private static string Format(int value) => value.ToString(CultureInfo.InvariantCulture);

	private static string Format(long value) => value.ToString(CultureInfo.InvariantCulture);

	/// <summary>
	/// Writes a timeout as a number of milliseconds, without exponent or trailing zeros (<c>250</c>, <c>2000</c>, <c>0.5</c>).
	/// </summary>
	/// <remarks>
	/// The text is built from the ticks (a tenth of a microsecond each), so no floating-point rounding is involved.
	/// </remarks>
	private static string FormatMilliseconds(TimeSpan timeout)
	{
		long whole = timeout.Ticks / TimeSpan.TicksPerMillisecond;
		long fraction = timeout.Ticks % TimeSpan.TicksPerMillisecond;
		if (fraction == 0)
		{
			return Format(whole);
		}

		string digits = fraction.ToString("D4", CultureInfo.InvariantCulture).TrimEnd('0');
		return Format(whole) + "." + digits;
	}

	private static string FormatCodePoint(int codePoint) => codePoint.ToString("X4", CultureInfo.InvariantCulture);
}
