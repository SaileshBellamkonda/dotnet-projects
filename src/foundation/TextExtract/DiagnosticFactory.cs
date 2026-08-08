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
internal static class DiagnosticFactory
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
	/// Creates the diagnostic for a field declared after a state.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0101</c> diagnostic.</returns>
	internal static Diagnostic FieldAfterState(int line, int column) =>
		Create(DiagnosticCodes.TX0101, DiagnosticSeverity.Error, "Fields must be declared before the first state.", line, column);

	/// <summary>
	/// Creates the diagnostic for a field line without a name and a pattern.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0102</c> diagnostic.</returns>
	internal static Diagnostic MalformedField(int line, int column) =>
		Create(DiagnosticCodes.TX0102, DiagnosticSeverity.Error, "Expected: field NAME PATTERN [options].", line, column);

	/// <summary>
	/// Creates the diagnostic for an invalid field name.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <param name="limit">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0103</c> diagnostic.</returns>
	internal static Diagnostic InvalidFieldName(int line, int column, string name, int limit) =>
		Create(DiagnosticCodes.TX0103, DiagnosticSeverity.Error, "'" + TextCutter.Cut(name) + "' is not a valid field name: use letters, digits and underscores, do not start with a digit, at most " + Format(limit) + " characters.", line, column);

	/// <summary>
	/// Creates the diagnostic for a field name that repeats an earlier one.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <param name="firstLine">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0104</c> diagnostic.</returns>
	internal static Diagnostic DuplicateField(int line, int column, string name, int firstLine) =>
		Create(DiagnosticCodes.TX0104, DiagnosticSeverity.Error, "Field '" + TextCutter.Cut(name) + "' duplicates the field declared at line " + Format(firstLine) + " (names are compared ignoring case).", line, column);

	/// <summary>
	/// Creates the diagnostic for an unknown field option.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="word">The value that fills the placeholder of the message.</param>
	/// <param name="formatVersion">The format version in force; from version 2 the list of options ends with <c>as</c>, and version 3 adds <c>default</c>.</param>
	/// <param name="suggestion">The option that was probably meant, or <see langword="null"/> for none.</param>
	/// <returns>The <c>TX0105</c> diagnostic.</returns>
	internal static Diagnostic UnknownFieldOption(int line, int column, string word, int formatVersion, string? suggestion) =>
		Create(
			DiagnosticCodes.TX0105,
			DiagnosticSeverity.Error,
			"'" + TextCutter.Cut(word) + "' is not a field option; the options are carry, backfill, collect, required, key"
				+ (formatVersion >= 3 ? ", placeholder, as and default." : formatVersion >= 2 ? ", placeholder and as." : " and placeholder.")
				+ DidYouMean(suggestion),
			line,
			column);

	/// <summary>
	/// Creates the diagnostic for a repeated field option.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="word">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0106</c> diagnostic.</returns>
	internal static Diagnostic DuplicateFieldOption(int line, int column, string word) =>
		Create(DiagnosticCodes.TX0106, DiagnosticSeverity.Error, "Option '" + TextCutter.Cut(word) + "' is given twice.", line, column);

	/// <summary>
	/// Creates the diagnostic for a placeholder option without a string.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0107</c> diagnostic.</returns>
	internal static Diagnostic PlaceholderNeedsText(int line, int column) =>
		Create(DiagnosticCodes.TX0107, DiagnosticSeverity.Error, "'placeholder' must be followed by a double-quoted string.", line, column);

	/// <summary>
	/// Creates the diagnostic for two field options that cannot be combined.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="first">The value that fills the placeholder of the message.</param>
	/// <param name="second">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0108</c> diagnostic.</returns>
	internal static Diagnostic IncompatibleOptions(int line, int column, string first, string second) =>
		Create(DiagnosticCodes.TX0108, DiagnosticSeverity.Error, "'" + first + "' cannot be combined with '" + second + "'.", line, column);

	/// <summary>
	/// Creates the diagnostic for a placeholder option without the collect option.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0108</c> diagnostic.</returns>
	internal static Diagnostic PlaceholderNeedsCollect(int line, int column) =>
		Create(DiagnosticCodes.TX0108, DiagnosticSeverity.Error, "'placeholder' can only be used together with 'collect'.", line, column);

	/// <summary>
	/// Creates the diagnostic for a fragment line that is not a name followed by a pattern.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0701</c> diagnostic.</returns>
	internal static Diagnostic MalformedFragment(int line, int column) =>
		Create(DiagnosticCodes.TX0701, DiagnosticSeverity.Error, "A fragment line must be: fragment NAME `pattern`.", line, column);

	/// <summary>
	/// Creates the diagnostic for a fragment declared after the first state.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0702</c> diagnostic.</returns>
	internal static Diagnostic FragmentAfterState(int line, int column) =>
		Create(DiagnosticCodes.TX0702, DiagnosticSeverity.Error, "Fragments must be declared before the first state.", line, column);

	/// <summary>
	/// Creates the diagnostic for a fragment name that is not a valid name.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <param name="limit">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0703</c> diagnostic.</returns>
	internal static Diagnostic InvalidFragmentName(int line, int column, string name, int limit) =>
		Create(
			DiagnosticCodes.TX0703,
			DiagnosticSeverity.Error,
			"'" + TextCutter.Cut(name) + "' is not a valid fragment name: use letters, digits and underscores, do not start with a digit, at most " + Format(limit) + " characters.",
			line,
			column);

	/// <summary>
	/// Creates the diagnostic for a second fragment of the same name.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <param name="firstLine">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0704</c> diagnostic.</returns>
	internal static Diagnostic DuplicateFragment(int line, int column, string name, int firstLine) =>
		Create(
			DiagnosticCodes.TX0704,
			DiagnosticSeverity.Error,
			"Fragment '" + TextCutter.Cut(name) + "' duplicates the fragment declared at line " + Format(firstLine) + " (names are compared ignoring case).",
			line,
			column);

	/// <summary>
	/// Creates the diagnostic for an empty fragment pattern.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0705</c> diagnostic.</returns>
	internal static Diagnostic EmptyFragmentPattern(int line, int column) =>
		Create(DiagnosticCodes.TX0705, DiagnosticSeverity.Error, "A fragment pattern must not be empty.", line, column);

	/// <summary>
	/// Creates the diagnostic for a fragment that is not a valid regular expression.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="reason">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0706</c> diagnostic.</returns>
	internal static Diagnostic InvalidFragmentPattern(int line, int column, string reason) =>
		Create(DiagnosticCodes.TX0706, DiagnosticSeverity.Error, "The fragment cannot be compiled (" + reason + ").", line, column);

	/// <summary>
	/// Creates the diagnostic for a field reference in a fragment.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0707</c> diagnostic.</returns>
	internal static Diagnostic FieldReferenceInFragment(int line, int column) =>
		Create(DiagnosticCodes.TX0707, DiagnosticSeverity.Error, "A fragment cannot reference fields.", line, column);

	/// <summary>
	/// Creates the diagnostic for a reference to a fragment that is not declared on an earlier line.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <param name="suggestion">The fragment that was probably meant, or <see langword="null"/> for none.</param>
	/// <returns>The <c>TX0708</c> diagnostic.</returns>
	internal static Diagnostic UnknownFragment(int line, int column, string name, string? suggestion) =>
		Create(DiagnosticCodes.TX0708, DiagnosticSeverity.Error, "Fragment '" + TextCutter.Cut(name) + "' is not declared on an earlier line." + DidYouMean(suggestion), line, column);

	/// <summary>
	/// Creates the warning for a fragment that no pattern references.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0710</c> diagnostic.</returns>
	internal static Diagnostic UnusedFragment(int line, int column, string name) =>
		Create(DiagnosticCodes.TX0710, DiagnosticSeverity.Warning, "Fragment '" + TextCutter.Cut(name) + "' is never referenced.", line, column);

	/// <summary>
	/// Creates the diagnostic for a default option without a string.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0711</c> diagnostic.</returns>
	internal static Diagnostic DefaultNeedsText(int line, int column) =>
		Create(DiagnosticCodes.TX0711, DiagnosticSeverity.Error, "'default' must be followed by a double-quoted string.", line, column);

	/// <summary>
	/// Creates the diagnostic for a default that is not valid for the type of its field.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <param name="type">The type word of the field, in lower case.</param>
	/// <returns>The <c>TX0712</c> diagnostic.</returns>
	internal static Diagnostic InvalidDefaultValue(int line, int column, string name, string type) =>
		Create(DiagnosticCodes.TX0712, DiagnosticSeverity.Error, "The default of field '" + TextCutter.Cut(name) + "' is not a valid " + type + ".", line, column);

	/// <summary>
	/// Creates the diagnostic for a template without fields; it is positioned at 1:1.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0109</c> diagnostic.</returns>
	internal static Diagnostic NoFields(int line, int column) =>
		Create(DiagnosticCodes.TX0109, DiagnosticSeverity.Error, "The template declares no fields.", line, column);

	/// <summary>
	/// Creates the diagnostic for a field beyond the field limit.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="limit">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0110</c> diagnostic.</returns>
	internal static Diagnostic TooManyFields(int line, int column, int limit) =>
		Create(DiagnosticCodes.TX0110, DiagnosticSeverity.Error, "More than " + Format(limit) + " fields are declared.", line, column);

	/// <summary>
	/// Creates the diagnostic for a field or state name that is a reserved word.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0111</c> diagnostic.</returns>
	internal static Diagnostic ReservedName(int line, int column, string name) =>
		Create(DiagnosticCodes.TX0111, DiagnosticSeverity.Error, "'" + TextCutter.Cut(name) + "' is a reserved word and cannot be used as a name.", line, column);

	/// <summary>
	/// Creates the warning for a field that no rule references.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0112</c> diagnostic.</returns>
	internal static Diagnostic UnusedField(int line, int column, string name) =>
		Create(DiagnosticCodes.TX0112, DiagnosticSeverity.Warning, "Field '" + TextCutter.Cut(name) + "' is never referenced by a rule; its value is always empty.", line, column);

	/// <summary>
	/// Creates the diagnostic for a field with a non-empty default that no rule references.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0112</c> diagnostic.</returns>
	internal static Diagnostic UnusedDefaultedField(int line, int column, string name) =>
		Create(DiagnosticCodes.TX0112, DiagnosticSeverity.Warning, "Field '" + TextCutter.Cut(name) + "' is never referenced by a rule; its value is always its default.", line, column);

	/// <summary>
	/// Creates the diagnostic for an empty field pattern.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0113</c> diagnostic.</returns>
	internal static Diagnostic EmptyFieldPattern(int line, int column) =>
		Create(DiagnosticCodes.TX0113, DiagnosticSeverity.Error, "A field pattern must not be empty.", line, column);

	/// <summary>
	/// Creates the diagnostic for an at-end line without emit or discard.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0114</c> diagnostic.</returns>
	internal static Diagnostic MalformedAtEnd(int line, int column) =>
		Create(DiagnosticCodes.TX0114, DiagnosticSeverity.Error, "Expected: at-end emit  or  at-end discard.", line, column);

	/// <summary>
	/// Creates the diagnostic for a second at-end line.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="firstLine">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0115</c> diagnostic.</returns>
	internal static Diagnostic DuplicateAtEnd(int line, int column, int firstLine) =>
		Create(DiagnosticCodes.TX0115, DiagnosticSeverity.Error, "at-end is already set at line " + Format(firstLine) + ".", line, column);

	/// <summary>
	/// Creates the diagnostic for a state line without a name.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0201</c> diagnostic.</returns>
	internal static Diagnostic MalformedState(int line, int column) =>
		Create(DiagnosticCodes.TX0201, DiagnosticSeverity.Error, "Expected: state NAME.", line, column);

	/// <summary>
	/// Creates the diagnostic for an invalid state name.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <param name="limit">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0202</c> diagnostic.</returns>
	internal static Diagnostic InvalidStateName(int line, int column, string name, int limit) =>
		Create(DiagnosticCodes.TX0202, DiagnosticSeverity.Error, "'" + TextCutter.Cut(name) + "' is not a valid state name: use letters, digits and underscores, at most " + Format(limit) + " characters.", line, column);

	/// <summary>
	/// Creates the diagnostic for a state name that repeats an earlier one.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <param name="firstLine">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0203</c> diagnostic.</returns>
	internal static Diagnostic DuplicateState(int line, int column, string name, int firstLine) =>
		Create(DiagnosticCodes.TX0203, DiagnosticSeverity.Error, "State '" + TextCutter.Cut(name) + "' is already declared at line " + Format(firstLine) + ".", line, column);

	/// <summary>
	/// Creates the diagnostic for a template without states; it is positioned at 1:1.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0204</c> diagnostic.</returns>
	internal static Diagnostic NoStates(int line, int column) =>
		Create(DiagnosticCodes.TX0204, DiagnosticSeverity.Error, "The template declares no states.", line, column);

	/// <summary>
	/// Creates the diagnostic for a state beyond the state limit.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="limit">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0205</c> diagnostic.</returns>
	internal static Diagnostic TooManyStates(int line, int column, int limit) =>
		Create(DiagnosticCodes.TX0205, DiagnosticSeverity.Error, "More than " + Format(limit) + " states are declared.", line, column);

	/// <summary>
	/// Creates the warning for a state that no rule goes to.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0206</c> diagnostic.</returns>
	internal static Diagnostic UnreachableState(int line, int column, string name) =>
		Create(DiagnosticCodes.TX0206, DiagnosticSeverity.Warning, "State '" + TextCutter.Cut(name) + "' is never the target of goto and is not the first state.", line, column);

	/// <summary>
	/// Creates the diagnostic for a match line before any state line.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0210</c> diagnostic.</returns>
	internal static Diagnostic RuleOutsideState(int line, int column) =>
		Create(DiagnosticCodes.TX0210, DiagnosticSeverity.Error, "A match line must follow a state line.", line, column);

	/// <summary>
	/// Creates the diagnostic for a match line without a pattern.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0211</c> diagnostic.</returns>
	internal static Diagnostic MalformedRule(int line, int column) =>
		Create(DiagnosticCodes.TX0211, DiagnosticSeverity.Error, "Expected: match PATTERN [then ACTION, ACTION, ...].", line, column);

	/// <summary>
	/// Creates the diagnostic for a token other than then after the pattern of a rule.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0212</c> diagnostic.</returns>
	internal static Diagnostic ExpectedThen(int line, int column) =>
		Create(DiagnosticCodes.TX0212, DiagnosticSeverity.Error, "Expected 'then' before the actions.", line, column);

	/// <summary>
	/// Creates the diagnostic for an unknown action.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="word">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0213</c> diagnostic.</returns>
	internal static Diagnostic UnknownAction(int line, int column, string word) =>
		Create(DiagnosticCodes.TX0213, DiagnosticSeverity.Error, "Unknown action '" + TextCutter.Cut(word) + "'; actions are emit, reset, reset-all, fall-through, goto, stop, finish and abort.", line, column);

	/// <summary>
	/// Creates the diagnostic for a goto without a state name.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0214</c> diagnostic.</returns>
	internal static Diagnostic MissingGotoTarget(int line, int column) =>
		Create(DiagnosticCodes.TX0214, DiagnosticSeverity.Error, "goto must be followed by a state name.", line, column);

	/// <summary>
	/// Creates the diagnostic for a malformed action list.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0215</c> diagnostic.</returns>
	internal static Diagnostic MalformedActionList(int line, int column) =>
		Create(DiagnosticCodes.TX0215, DiagnosticSeverity.Error, "Actions are separated by single commas and the list must not end with a comma.", line, column);

	/// <summary>
	/// Creates the diagnostic for two record actions or two flow actions in one rule.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="later">The value that fills the placeholder of the message.</param>
	/// <param name="earlier">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0216</c> diagnostic.</returns>
	internal static Diagnostic ConflictingActions(int line, int column, string later, string earlier) =>
		Create(DiagnosticCodes.TX0216, DiagnosticSeverity.Error, "'" + later + "' conflicts with '" + earlier + "': a rule has at most one record action (emit, reset, reset-all) and at most one flow action (fall-through, goto, stop, finish, abort).", line, column);

	/// <summary>
	/// Creates the diagnostic for abort combined with another action.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0217</c> diagnostic.</returns>
	internal static Diagnostic AbortCombined(int line, int column) =>
		Create(DiagnosticCodes.TX0217, DiagnosticSeverity.Error, "abort cannot be combined with other actions.", line, column);

	/// <summary>
	/// Creates the diagnostic for a rule beyond the rule limit.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="limit">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0218</c> diagnostic.</returns>
	internal static Diagnostic TooManyRules(int line, int column, int limit) =>
		Create(DiagnosticCodes.TX0218, DiagnosticSeverity.Error, "More than " + Format(limit) + " rules are declared.", line, column);

	/// <summary>
	/// Creates the diagnostic for a rule beyond the per-state rule limit.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="state">The value that fills the placeholder of the message.</param>
	/// <param name="limit">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0219</c> diagnostic.</returns>
	internal static Diagnostic TooManyRulesInState(int line, int column, string state, int limit) =>
		Create(DiagnosticCodes.TX0219, DiagnosticSeverity.Error, "State '" + TextCutter.Cut(state) + "' has more than " + Format(limit) + " rules.", line, column);

	/// <summary>
	/// Creates the diagnostic for a goto target that is not a declared state.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <param name="suggestion">The state that was probably meant, or <see langword="null"/> for none.</param>
	/// <returns>The <c>TX0220</c> diagnostic.</returns>
	internal static Diagnostic UnknownState(int line, int column, string name, string? suggestion) =>
		Create(DiagnosticCodes.TX0220, DiagnosticSeverity.Error, "State '" + TextCutter.Cut(name) + "' is not declared." + DidYouMean(suggestion), line, column);

	/// <summary>
	/// Creates the diagnostic for a rule pattern that is not a valid regular expression.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="reason">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0301</c> diagnostic.</returns>
	internal static Diagnostic InvalidPattern(int line, int column, string reason) =>
		Create(DiagnosticCodes.TX0301, DiagnosticSeverity.Error, "The pattern cannot be compiled (" + reason + ").", line, column);

	/// <summary>
	/// Creates the diagnostic for a pattern literal longer than the pattern limit.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="length">The value that fills the placeholder of the message.</param>
	/// <param name="limit">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0302</c> diagnostic.</returns>
	internal static Diagnostic PatternTooLong(int line, int column, int length, int limit) =>
		Create(DiagnosticCodes.TX0302, DiagnosticSeverity.Error, "The pattern has " + Format(length) + " characters; the limit is " + Format(limit) + ".", line, column);

	/// <summary>
	/// Creates the diagnostic for an expanded pattern longer than the expanded-pattern limit.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="length">The value that fills the placeholder of the message.</param>
	/// <param name="limit">The value that fills the placeholder of the message.</param>
	/// <param name="formatVersion">The format version in force; from version 3 the message names the fragments too.</param>
	/// <returns>The <c>TX0303</c> diagnostic.</returns>
	internal static Diagnostic ExpandedPatternTooLong(int line, int column, long length, int limit, int formatVersion) =>
		Create(
			DiagnosticCodes.TX0303,
			DiagnosticSeverity.Error,
			"The pattern has " + Format(length) + (formatVersion >= 3 ? " characters after fragments and field patterns are inserted" : " characters after field patterns are inserted")
				+ "; the limit is " + Format(limit) + ".",
			line,
			column);

	/// <summary>
	/// Creates the diagnostic for a capture group that is not a field reference.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0304</c> diagnostic.</returns>
	internal static Diagnostic ForeignCapture(int line, int column, string name) =>
		Create(DiagnosticCodes.TX0304, DiagnosticSeverity.Error, "The pattern defines a capture group named '" + TextCutter.Cut(name) + "'; only {{NAME}} references may capture.", line, column);

	/// <summary>
	/// Creates the diagnostic for a double brace that does not start a well-formed reference.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="formatVersion">The format version in force; from version 3 the message names the reference to a fragment too.</param>
	/// <returns>The <c>TX0305</c> diagnostic.</returns>
	internal static Diagnostic MalformedReference(int line, int column, int formatVersion) =>
		Create(
			DiagnosticCodes.TX0305,
			DiagnosticSeverity.Error,
			formatVersion >= 3
				? "'{{' must start a reference of the form {{NAME}} or {{@NAME}}; write \\{ for a literal brace."
				: "'{{' must start a reference of the form {{NAME}}; write \\{ for a literal brace.",
			line,
			column);

	/// <summary>
	/// Creates the diagnostic for a reference to a field that is not declared.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <param name="suggestion">The field that was probably meant, or <see langword="null"/> for none.</param>
	/// <returns>The <c>TX0306</c> diagnostic.</returns>
	internal static Diagnostic UnknownFieldReference(int line, int column, string name, string? suggestion) =>
		Create(DiagnosticCodes.TX0306, DiagnosticSeverity.Error, "Field '" + TextCutter.Cut(name) + "' is not declared." + DidYouMean(suggestion), line, column);

	/// <summary>
	/// Creates the diagnostic for a field referenced twice in one pattern.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0307</c> diagnostic.</returns>
	internal static Diagnostic DuplicateReference(int line, int column, string name) =>
		Create(DiagnosticCodes.TX0307, DiagnosticSeverity.Error, "Field '" + TextCutter.Cut(name) + "' is referenced twice in one pattern.", line, column);

	/// <summary>
	/// Creates the diagnostic for a reference inside a field pattern.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0308</c> diagnostic.</returns>
	internal static Diagnostic ReferenceInFieldPattern(int line, int column) =>
		Create(DiagnosticCodes.TX0308, DiagnosticSeverity.Error, "A field pattern cannot reference other fields.", line, column);

	/// <summary>
	/// Creates the diagnostic for a field pattern that is not a valid regular expression.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="reason">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0309</c> diagnostic.</returns>
	internal static Diagnostic InvalidFieldPattern(int line, int column, string reason) =>
		Create(DiagnosticCodes.TX0309, DiagnosticSeverity.Error, "The field pattern cannot be compiled (" + reason + ").", line, column);

	/// <summary>
	/// Creates the information for a rule that cannot be screened.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0310</c> diagnostic.</returns>
	internal static Diagnostic BacktrackingRule(int line, int column) =>
		Create(DiagnosticCodes.TX0310, DiagnosticSeverity.Info, "This rule runs on the backtracking engine because its pattern uses a construct the non-backtracking engine does not support.", line, column);

	/// <summary>
	/// Creates the diagnostic for a rule without a screen when screens are required.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="reason">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0311</c> diagnostic.</returns>
	internal static Diagnostic ScreenlessRuleRejected(int line, int column, string reason) =>
		Create(DiagnosticCodes.TX0311, DiagnosticSeverity.Error, "This rule has no screen and screens are required: " + reason + ".", line, column);

	/// <summary>
	/// Creates the diagnostic for a rule whose pattern may backtrack catastrophically when such rules are rejected.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="reason">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0312</c> diagnostic.</returns>
	internal static Diagnostic BacktrackingRiskRejected(int line, int column, string reason) =>
		Create(DiagnosticCodes.TX0312, DiagnosticSeverity.Error, "This rule is rejected because its pattern may backtrack catastrophically: " + reason + ".", line, column);

	/// <summary>
	/// Creates the diagnostic for a word after <c>as</c> that is not the name of a type.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="word">The value that fills the placeholder of the message.</param>
	/// <param name="formatVersion">The format version in force; version 3 has three more types.</param>
	/// <param name="suggestion">The type word that was probably meant, or <see langword="null"/> for none.</param>
	/// <returns>The <c>TX0401</c> diagnostic.</returns>
	internal static Diagnostic UnknownFieldType(int line, int column, string word, int formatVersion, string? suggestion) =>
		Create(
			DiagnosticCodes.TX0401,
			DiagnosticSeverity.Error,
			"'" + TextCutter.Cut(word) + "' is not a field type; the types are int, uint, bool, ipv4, ipv6, mac, duration"
				+ (formatVersion >= 3 ? ", bytes, decimal, cidr4 and cidr6." : " and bytes.")
				+ DidYouMean(suggestion),
			line,
			column);

	/// <summary>
	/// Creates the diagnostic for an <c>as</c> option without a word after it.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0402</c> diagnostic.</returns>
	internal static Diagnostic TypeNeedsName(int line, int column) =>
		Create(DiagnosticCodes.TX0402, DiagnosticSeverity.Error, "'as' must be followed by a type name.", line, column);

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
	/// Creates the diagnostic for an <c>abort</c> rule that fired; it is positioned at the input line.
	/// </summary>
	/// <param name="line">The 1-based number of the input line.</param>
	/// <param name="ruleLine">The 1-based line of the rule in the template.</param>
	/// <param name="state">The name of the state the rule belongs to.</param>
	/// <param name="text">The text of the <c>abort</c> action, or <see langword="null"/> or empty when it has none.</param>
	/// <param name="lineText">The text of the input line, of which the message shows an excerpt.</param>
	/// <returns>The <c>TX1001</c> diagnostic.</returns>
	internal static Diagnostic Aborted(int line, int ruleLine, string state, string? text, string lineText)
	{
		string detail = string.IsNullOrEmpty(text) ? string.Empty : " (" + TextCutter.Cut(text) + ")";
		string message = "Extraction aborted by the rule at template line " + Format(ruleLine) + " in state '" + TextCutter.Cut(state) + "'" + detail
			+ ": input line " + Format(line) + " is '" + TextCutter.Cut(lineText) + "'.";
		return Create(DiagnosticCodes.TX1001, DiagnosticSeverity.Error, message, line, 0);
	}

	/// <summary>
	/// Creates the diagnostic for an input longer than the input limit.
	/// </summary>
	/// <param name="line">The 1-based number of the input line that exceeded the limit, or <c>0</c> for a text checked as a whole.</param>
	/// <param name="limit">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX1002</c> diagnostic.</returns>
	internal static Diagnostic InputTooLarge(int line, int limit) =>
		Create(DiagnosticCodes.TX1002, DiagnosticSeverity.Error, "The input exceeds " + Format(limit) + " characters.", line, 0);

	/// <summary>
	/// Creates the diagnostic for an input line longer than the line limit.
	/// </summary>
	/// <param name="line">The 1-based number of the input line.</param>
	/// <param name="length">The value that fills the placeholder of the message.</param>
	/// <param name="limit">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX1003</c> diagnostic.</returns>
	internal static Diagnostic LineTooLong(int line, int length, int limit) =>
		Create(DiagnosticCodes.TX1003, DiagnosticSeverity.Error, "Input line " + Format(line) + " has " + Format(length) + " characters; the limit is " + Format(limit) + ".", line, 0);

	/// <summary>
	/// Creates the diagnostic for a line of a reader longer than the line limit; the engine does not as a rule read such a line to
	/// its end, so the message gives no length.
	/// </summary>
	/// <param name="line">The 1-based number of the input line.</param>
	/// <param name="limit">The value that fills both placeholders of the message that name the limit.</param>
	/// <returns>The <c>TX1003</c> diagnostic.</returns>
	internal static Diagnostic ReaderLineTooLong(int line, int limit) =>
		Create(DiagnosticCodes.TX1003, DiagnosticSeverity.Error, "Input line " + Format(line) + " has more than " + Format(limit) + " characters; the limit is " + Format(limit) + ".", line, 0);

	/// <summary>
	/// Creates the diagnostic for an <c>emit</c> that would exceed the record limit.
	/// </summary>
	/// <param name="line">The 1-based number of the input line, or <c>0</c> for the <c>emit</c> of the end-of-input handling.</param>
	/// <param name="limit">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX1004</c> diagnostic.</returns>
	internal static Diagnostic TooManyRecords(int line, int limit) =>
		Create(DiagnosticCodes.TX1004, DiagnosticSeverity.Error, "More than " + Format(limit) + " records were produced.", line, 0);

	/// <summary>
	/// Creates the diagnostic for a regular-expression match that exceeded the match timeout.
	/// </summary>
	/// <param name="line">The 1-based number of the input line.</param>
	/// <param name="ruleLine">The 1-based line of the rule in the template.</param>
	/// <param name="timeout">The match timeout, shown in milliseconds.</param>
	/// <returns>The <c>TX1005</c> diagnostic.</returns>
	internal static Diagnostic MatchTimeout(int line, int ruleLine, TimeSpan timeout) =>
		Create(
			DiagnosticCodes.TX1005,
			DiagnosticSeverity.Error,
			"Matching input line " + Format(line) + " against the rule at template line " + Format(ruleLine) + " exceeded " + FormatMilliseconds(timeout) + " ms.",
			line,
			0);

	/// <summary>
	/// Creates the warning for a successful extraction in which lines were read but no rule fired.
	/// </summary>
	/// <param name="lines">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX1010</c> diagnostic.</returns>
	internal static Diagnostic NoRuleMatched(long lines) =>
		Create(DiagnosticCodes.TX1010, DiagnosticSeverity.Warning, Format(lines) + " lines were read but no rule matched any of them.", 0, 0);

	/// <summary>
	/// Creates the warning for a typed field whose cells hold texts that are not valid for the type; it has no input line.
	/// </summary>
	/// <param name="name">The name of the field.</param>
	/// <param name="count">The number of cells of the result whose text is not valid.</param>
	/// <param name="record">The 1-based number of the first record that holds such a cell.</param>
	/// <param name="type">The type word of the field, in lower case.</param>
	/// <returns>The <c>TX1101</c> diagnostic.</returns>
	internal static Diagnostic InvalidTypedValue(string name, long count, long record, string type) =>
		Create(
			DiagnosticCodes.TX1101,
			DiagnosticSeverity.Warning,
			"Field '" + TextCutter.Cut(name) + "' has " + Format(count) + " values that are not a valid " + type + "; they stay texts, the first in record " + Format(record) + ".",
			0,
			0);

	/// <summary>
	/// Creates the diagnostic for the first cell that is not valid for its type when the extraction is strict; it has no input line.
	/// </summary>
	/// <param name="record">The 1-based number of the record that holds the cell.</param>
	/// <param name="type">The type word of the field, in lower case.</param>
	/// <param name="name">The name of the field.</param>
	/// <returns>The <c>TX1102</c> diagnostic.</returns>
	internal static Diagnostic TypedValueRejected(long record, string type, string name) =>
		Create(
			DiagnosticCodes.TX1102,
			DiagnosticSeverity.Error,
			"Record " + Format(record) + " holds a value that is not a valid " + type + " for field '" + TextCutter.Cut(name) + "'.",
			0,
			0);

	/// <summary>
	/// Creates the warning for an example that expects another number of records than its input gives.
	/// </summary>
	/// <param name="line">The 1-based line of the <c>example</c> keyword.</param>
	/// <param name="column">The 1-based column of the <c>example</c> keyword.</param>
	/// <param name="name">The name of the example.</param>
	/// <param name="expected">The number of <c>expect</c> lines.</param>
	/// <param name="actual">The number of records the input gives.</param>
	/// <returns>The <c>TX1110</c> diagnostic.</returns>
	internal static Diagnostic ExampleRecordCount(int line, int column, string name, int expected, int actual) =>
		Create(
			DiagnosticCodes.TX1110,
			DiagnosticSeverity.Warning,
			"Example '" + TextCutter.Cut(name) + "' expects " + Format(expected) + " records and the input gives " + Format(actual) + ".",
			line,
			column);

	/// <summary>
	/// Creates the warning for the first cell of an example that differs from the expected one.
	/// </summary>
	/// <param name="line">The 1-based line of the <c>example</c> keyword.</param>
	/// <param name="column">The 1-based column of the <c>example</c> keyword.</param>
	/// <param name="name">The name of the example.</param>
	/// <param name="record">The 1-based number of the record.</param>
	/// <param name="field">The name of the field.</param>
	/// <param name="expected">The expected value as it is shown, already shortened.</param>
	/// <param name="actual">The value of the input as it is shown, already shortened.</param>
	/// <returns>The <c>TX1111</c> diagnostic.</returns>
	internal static Diagnostic ExampleCellDiffers(int line, int column, string name, int record, string field, string expected, string actual) =>
		Create(
			DiagnosticCodes.TX1111,
			DiagnosticSeverity.Warning,
			"Example '" + TextCutter.Cut(name) + "': record " + Format(record) + ", field '" + TextCutter.Cut(field) + "' expects " + expected + " and the input gives " + actual + ".",
			line,
			column);

	/// <summary>
	/// Creates the warning for an example whose input could not be extracted.
	/// </summary>
	/// <param name="line">The 1-based line of the <c>example</c> keyword.</param>
	/// <param name="column">The 1-based column of the <c>example</c> keyword.</param>
	/// <param name="name">The name of the example.</param>
	/// <param name="code">The code of the error diagnostic of the extraction.</param>
	/// <returns>The <c>TX1112</c> diagnostic.</returns>
	internal static Diagnostic ExampleRunFailed(int line, int column, string name, string code) =>
		Create(
			DiagnosticCodes.TX1112,
			DiagnosticSeverity.Warning,
			"Example '" + TextCutter.Cut(name) + "': the extraction failed with " + code + ".",
			line,
			column);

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

	/// <summary>
	/// Creates the diagnostic for a template set created without a template; it is positioned at 0:0.
	/// </summary>
	/// <returns>The <c>TX2001</c> diagnostic.</returns>
	internal static Diagnostic EmptySet() =>
		Create(DiagnosticCodes.TX2001, DiagnosticSeverity.Error, "A template set needs at least one template.", 0, 0);

	/// <summary>
	/// Creates the diagnostic for a template without a key field in a set of several templates; it is positioned at 0:0.
	/// </summary>
	/// <param name="name">The name of the template, or its position written <c>#1</c>, <c>#2</c>, ... in an unnamed set.</param>
	/// <param name="source">The name that is stored as the source of the diagnostic, or <see langword="null"/> in an unnamed set.</param>
	/// <returns>The <c>TX2002</c> diagnostic.</returns>
	internal static Diagnostic SetMissingKey(string name, string? source) =>
		Create(DiagnosticCodes.TX2002, DiagnosticSeverity.Error, "Template '" + TextCutter.Cut(name) + "' declares no key field, but sets of several templates join their rows on key fields.", 0, 0, source);

	/// <summary>
	/// Creates the diagnostic for a template whose key fields differ from those of the first template; it is positioned at 0:0.
	/// </summary>
	/// <param name="name">The name of the later template, or its position written <c>#2</c>, <c>#3</c>, ... in an unnamed set.</param>
	/// <param name="keys">The key field names of the later template in declaration order.</param>
	/// <param name="first">The name of the first template, or <c>#1</c> in an unnamed set.</param>
	/// <param name="firstKeys">The key field names of the first template in declaration order.</param>
	/// <param name="source">The name that is stored as the source of the diagnostic, or <see langword="null"/> in an unnamed set.</param>
	/// <returns>The <c>TX2003</c> diagnostic.</returns>
	internal static Diagnostic SetKeyMismatch(string name, IReadOnlyList<string> keys, string first, IReadOnlyList<string> firstKeys, string? source) =>
		Create(
			DiagnosticCodes.TX2003,
			DiagnosticSeverity.Error,
			"Template '" + TextCutter.Cut(name) + "' has key fields (" + TextCutter.Cut(string.Join(", ", keys)) + ") that differ from those of '"
				+ TextCutter.Cut(first) + "' (" + TextCutter.Cut(string.Join(", ", firstKeys)) + ").",
			0,
			0,
			source);

	/// <summary>
	/// Creates the warning for a non-key field that repeats the name of a column of an earlier template; it is positioned at 0:0.
	/// </summary>
	/// <param name="name">The name of the field.</param>
	/// <param name="template">The name of the template that declares the field, or its position written <c>#2</c>, <c>#3</c>, ... in an unnamed set.</param>
	/// <param name="source">The name that is stored as the source of the diagnostic, or <see langword="null"/> in an unnamed set.</param>
	/// <returns>The <c>TX2004</c> diagnostic.</returns>
	internal static Diagnostic SetDuplicateColumn(string name, string template, string? source) =>
		Create(DiagnosticCodes.TX2004, DiagnosticSeverity.Warning, "Field '" + TextCutter.Cut(name) + "' of template '" + TextCutter.Cut(template) + "' is hidden by the field of the same name in an earlier template.", 0, 0, source);

	/// <summary>
	/// Creates the diagnostic for a catalog whose first directive is not the header.
	/// </summary>
	/// <param name="line">The 1-based line of the catalog.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX2010</c> diagnostic.</returns>
	internal static Diagnostic CatalogMissingHeader(int line, int column) =>
		Create(DiagnosticCodes.TX2010, DiagnosticSeverity.Error, "The first directive must be 'catalog 1'.", line, column);

	/// <summary>
	/// Creates the diagnostic for a catalog header whose version is not 1.
	/// </summary>
	/// <param name="line">The 1-based line of the catalog.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="version">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX2011</c> diagnostic.</returns>
	internal static Diagnostic CatalogUnsupportedVersion(int line, int column, string version) =>
		Create(DiagnosticCodes.TX2011, DiagnosticSeverity.Error, "Catalog format version '" + TextCutter.Cut(version) + "' is not supported; this engine reads version 1.", line, column);

	/// <summary>
	/// Creates the diagnostic for an entry line that does not follow the grammar of a catalog entry.
	/// </summary>
	/// <param name="line">The 1-based line of the catalog.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX2012</c> diagnostic.</returns>
	internal static Diagnostic MalformedEntry(int line, int column) =>
		Create(DiagnosticCodes.TX2012, DiagnosticSeverity.Error, "Expected: entry PLATFORM-PATTERN COMMAND-PATTERN uses TEMPLATE[, TEMPLATE ...].", line, column);

	/// <summary>
	/// Creates the diagnostic for an entry pattern that is not a valid regular expression.
	/// </summary>
	/// <param name="line">The 1-based line of the catalog.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="which">The value that fills the placeholder of the message: <c>platform</c> or <c>command</c>.</param>
	/// <param name="reason">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX2013</c> diagnostic.</returns>
	internal static Diagnostic InvalidEntryPattern(int line, int column, string which, string reason) =>
		Create(DiagnosticCodes.TX2013, DiagnosticSeverity.Error, "The " + which + " pattern cannot be compiled (" + reason + ").", line, column);

	/// <summary>
	/// Creates the diagnostic for a template that the template source of a library does not have.
	/// </summary>
	/// <param name="line">The 1-based line of the catalog entry, or <c>0</c> for a template requested by name.</param>
	/// <param name="name">The name of the template; it is also the source of the diagnostic.</param>
	/// <returns>The <c>TX2014</c> diagnostic, positioned at <paramref name="line"/>:0.</returns>
	internal static Diagnostic UnknownTemplate(int line, string name) =>
		Create(DiagnosticCodes.TX2014, DiagnosticSeverity.Error, "Template '" + TextCutter.Cut(name) + "' was not found by the template source.", line, 0, name);

	/// <summary>
	/// Creates the diagnostic for a template of a catalog entry that does not parse.
	/// </summary>
	/// <param name="line">The 1-based line of the catalog entry.</param>
	/// <param name="name">The name of the template; it is also the source of the diagnostic.</param>
	/// <returns>The <c>TX2015</c> diagnostic, positioned at <paramref name="line"/>:0.</returns>
	internal static Diagnostic TemplateFailed(int line, string name) =>
		Create(DiagnosticCodes.TX2015, DiagnosticSeverity.Error, "Template '" + TextCutter.Cut(name) + "' has errors; see the diagnostics with that source.", line, 0, name);

	/// <summary>
	/// Creates the diagnostic for an entry beyond the entry limit.
	/// </summary>
	/// <param name="line">The 1-based line of the catalog.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="limit">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX2016</c> diagnostic.</returns>
	internal static Diagnostic TooManyEntries(int line, int column, int limit) =>
		Create(DiagnosticCodes.TX2016, DiagnosticSeverity.Error, "More than " + Format(limit) + " entries are declared.", line, column);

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
