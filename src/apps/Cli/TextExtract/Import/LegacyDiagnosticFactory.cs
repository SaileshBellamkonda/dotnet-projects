// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Import;

/// <summary>
/// Creates the diagnostics of the importer with the exact message of each code.
/// </summary>
/// <remarks>
/// <para>
/// Every method takes the 1-based line of the legacy source first, then the values that fill the placeholders of the
/// message. The column of an importer diagnostic is always 1. Text that comes from the legacy source is cut to 64
/// characters and shown without control characters.
/// </para>
/// </remarks>
internal static class LegacyDiagnosticFactory
{
	private const int COLUMN = 1;

	/// <summary>Creates the <c>TX3002</c> diagnostic: a Value line after a state header.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic ValueAfterState(int line) =>
		Error(ImportDiagnosticCodes.TX3002, "Value lines must come before the first state.", line);

	/// <summary>Creates the <c>TX3003</c> diagnostic: a malformed Value line.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic MalformedValue(int line) =>
		Error(ImportDiagnosticCodes.TX3003, "Expected: Value [options] NAME (regex).", line);

	/// <summary>Creates the <c>TX3004</c> diagnostic: an unknown value option.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <param name="word">The value that fills the placeholder of the message.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic UnknownValueOption(int line, string word) =>
		Error(ImportDiagnosticCodes.TX3004, "Unknown value option '" + TextCutter.Cut(word) + "'; options are Filldown, Fillup, Key, List and Required, separated by commas without spaces.", line);

	/// <summary>Creates the <c>TX3005</c> diagnostic: a repeated value option.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <param name="word">The value that fills the placeholder of the message.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic DuplicateValueOption(int line, string word) =>
		Error(ImportDiagnosticCodes.TX3005, "Option '" + TextCutter.Cut(word) + "' is given twice.", line);

	/// <summary>Creates the <c>TX3006</c> diagnostic: a value regex without a plain, balanced first group.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic InvalidValueRegex(int line) =>
		Error(ImportDiagnosticCodes.TX3006, "The value regex must start with a plain capturing group and end with ')', and that group must be balanced.", line);

	/// <summary>Creates the <c>TX3007</c> diagnostic: a value declared twice.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic DuplicateValue(int line, string name) =>
		Error(ImportDiagnosticCodes.TX3007, "Value '" + TextCutter.Cut(name) + "' is declared twice (names are compared ignoring case).", line);

	/// <summary>Creates the <c>TX3008</c> diagnostic: a value name that is not a field name.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic InvalidValueName(int line, string name) =>
		Error(ImportDiagnosticCodes.TX3008, "'" + TextCutter.Cut(name) + "' cannot be used as a field name in a TextExtract template.", line);

	/// <summary>Creates the <c>TX3010</c> diagnostic: a state header without a blank line before it.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic StateHeaderWithoutBlankLine(int line) =>
		Error(ImportDiagnosticCodes.TX3010, "A state header must be separated from the previous state by a blank line.", line);

	/// <summary>Creates the <c>TX3011</c> diagnostic: a state header that is not a valid state name.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic InvalidStateHeader(int line, string name) =>
		Error(ImportDiagnosticCodes.TX3011, "'" + TextCutter.Cut(name) + "' is not a valid state name.", line);

	/// <summary>Creates the <c>TX3012</c> diagnostic: a state header declared twice.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic DuplicateStateHeader(int line, string name) =>
		Error(ImportDiagnosticCodes.TX3012, "State '" + TextCutter.Cut(name) + "' is declared twice.", line);

	/// <summary>Creates the <c>TX3013</c> diagnostic: a rule under a reserved state.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic ReservedStateWithRules(int line, string name) =>
		Error(ImportDiagnosticCodes.TX3013, "The state '" + TextCutter.Cut(name) + "' is reserved and cannot contain rules.", line);

	/// <summary>Creates the <c>TX3014</c> diagnostic: no Start state.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic MissingStartState(int line) =>
		Error(ImportDiagnosticCodes.TX3014, "The template has no 'Start' state.", line);

	/// <summary>Creates the <c>TX3015</c> diagnostic: the Start state is not the first.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic StartNotFirst(int line) =>
		Error(ImportDiagnosticCodes.TX3015, "'Start' must be the first state of the template.", line);

	/// <summary>Creates the <c>TX3016</c> diagnostic: no Value lines.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic NoValues(int line) =>
		Error(ImportDiagnosticCodes.TX3016, "The template declares no Value lines.", line);

	/// <summary>Creates the <c>TX3020</c> diagnostic: a rule line outside a block.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic RuleOutsideBlock(int line) =>
		Error(ImportDiagnosticCodes.TX3020, "A rule line must follow a state header (or another rule) without a blank line in between.", line);

	/// <summary>Creates the <c>TX3021</c> diagnostic: a rule line that does not start with a caret.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic MalformedRuleLine(int line) =>
		Error(ImportDiagnosticCodes.TX3021, "A rule line must start with '^' after its indentation.", line);

	/// <summary>Creates the <c>TX3022</c> diagnostic: an arrow not followed by whitespace.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic MalformedArrow(int line) =>
		Error(ImportDiagnosticCodes.TX3022, "A '->' preceded by whitespace must be followed by whitespace or the end of the line.", line);

	/// <summary>Creates the <c>TX3023</c> diagnostic: several arrows.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic AmbiguousArrow(int line) =>
		Error(ImportDiagnosticCodes.TX3023, "The rule has several '->' preceded by whitespace; the action cannot be told apart from the pattern.", line);

	/// <summary>Creates the <c>TX3024</c> diagnostic: an action that cannot be read.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <param name="text">The value that fills the placeholder of the message.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic MalformedAction(int line, string text) =>
		Error(ImportDiagnosticCodes.TX3024, "Cannot read the action '" + TextCutter.Cut(text) + "'.", line);

	/// <summary>Creates the <c>TX3025</c> diagnostic: a misused dollar sign.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic UnsupportedDollar(int line) =>
		Error(ImportDiagnosticCodes.TX3025, "A '$' must be followed by '$' or by '{NAME}', and a reference must not follow a backslash.", line);

	/// <summary>Creates the <c>TX3026</c> diagnostic: a reference to a value that is not declared.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic UndeclaredValue(int line, string name) =>
		Error(ImportDiagnosticCodes.TX3026, "Value '" + TextCutter.Cut(name) + "' is not declared.", line);

	/// <summary>Creates the <c>TX3028</c> diagnostic: Continue combined with a state.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic ContinueWithState(int line) =>
		Error(ImportDiagnosticCodes.TX3028, "Continue cannot be combined with a new state.", line);

	/// <summary>Creates the <c>TX3029</c> diagnostic: an untranslatable construct in a value or a rule.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <param name="construct">The value that fills the placeholder of the message.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic UntranslatablePattern(int line, string construct) =>
		Error(ImportDiagnosticCodes.TX3029, "The pattern uses " + construct + ", which is not translated.", line);

	/// <summary>Creates the <c>TX3050</c> diagnostic: an arrow kept as pattern text.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic ArrowKeptAsPattern(int line) =>
		new(ImportDiagnosticCodes.TX3050, DiagnosticSeverity.Warning, "'->' without whitespace before it stays part of the pattern; the rule has no action.", line, COLUMN);

	/// <summary>Creates the <c>TX3051</c> diagnostic: a rewritten brace quantifier.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <param name="digits">The digits of the upper bound.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic BraceRewritten(int line, string digits) =>
		new(ImportDiagnosticCodes.TX3051, DiagnosticSeverity.Info, "'{," + digits + "}' was rewritten to '{0," + digits + "}'.", line, COLUMN);

	/// <summary>Creates the <c>TX3052</c> diagnostic: a value suffix repeated after each reference.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic ValueSuffixRepeated(int line, string name) =>
		new(ImportDiagnosticCodes.TX3052, DiagnosticSeverity.Info, "Text after the first group of value '" + TextCutter.Cut(name) + "' is repeated after each reference.", line, COLUMN);

	/// <summary>Creates the <c>TX3101</c> diagnostic: the column header of the index is missing.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic IndexHeaderMissing(int line) =>
		Error(ImportDiagnosticCodes.TX3101, "The first non-comment line must be the column header 'Template, Hostname, Platform, Command'.", line);

	/// <summary>Creates the <c>TX3102</c> diagnostic: an index entry without four fields.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic MalformedIndexEntry(int line) =>
		Error(ImportDiagnosticCodes.TX3102, "Expected four fields separated by commas: Template, Hostname, Platform, Command.", line);

	/// <summary>Creates the <c>TX3103</c> diagnostic: a hostname that is not a match-all pattern.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <param name="value">The value that fills the placeholder of the message.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic UnsupportedHostname(int line, string value) =>
		Error(ImportDiagnosticCodes.TX3103, "The hostname column '" + TextCutter.Cut(value) + "' is not a match-all pattern; hostname filters are not supported.", line);

	/// <summary>Creates the <c>TX3104</c> diagnostic: an invalid template name.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic InvalidIndexTemplateName(int line, string name) =>
		Error(ImportDiagnosticCodes.TX3104, "'" + TextCutter.Cut(name) + "' is not a valid template name.", line);

	/// <summary>Creates the <c>TX3105</c> diagnostic: an invalid completion group.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic InvalidCompletion(int line) =>
		Error(ImportDiagnosticCodes.TX3105, "The command contains an empty, nested or unbalanced '[[ ]]' group.", line);

	/// <summary>Creates the <c>TX3106</c> diagnostic: an untranslatable construct in an index pattern.</summary>
	/// <param name="line">The 1-based line of the legacy source.</param>
	/// <param name="which">The value that fills the placeholder of the message: <c>platform</c> or <c>command</c>.</param>
	/// <param name="construct">The value that fills the placeholder of the message.</param>
	/// <returns>The diagnostic.</returns>
	internal static Diagnostic UntranslatableIndexPattern(int line, string which, string construct) =>
		Error(ImportDiagnosticCodes.TX3106, "The " + which + " pattern uses " + construct + ", which is not translated.", line);

	private static Diagnostic Error(string code, string message, int line) =>
		new(code, DiagnosticSeverity.Error, message, line, COLUMN);
}
