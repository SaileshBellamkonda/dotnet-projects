// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

internal static partial class DiagnosticFactory
{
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
}
