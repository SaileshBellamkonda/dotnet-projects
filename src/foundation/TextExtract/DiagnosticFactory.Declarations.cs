// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

internal static partial class DiagnosticFactory
{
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
}
