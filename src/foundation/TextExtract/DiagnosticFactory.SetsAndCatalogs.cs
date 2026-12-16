// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

internal static partial class DiagnosticFactory
{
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
}
