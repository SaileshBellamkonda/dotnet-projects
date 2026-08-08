// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

/// <summary>
/// Describes one problem found while reading a template, a catalog or a legacy text, or while running an extraction.
/// </summary>
/// <param name="Code">The stable identifier of the problem, for example <c>TX0104</c>; see <see cref="DiagnosticCodes"/>.</param>
/// <param name="Severity">How serious the problem is; only an error makes the operation fail.</param>
/// <param name="Message">English text produced from the message template of the code.</param>
/// <param name="Line">
/// The 1-based line of the template, catalog or legacy source for a read-time diagnostic, or the 1-based number of the
/// input line for a run-time diagnostic; <c>0</c> when no line applies.
/// </param>
/// <param name="Column">The 1-based column, counted in UTF-16 code units; <c>0</c> when not applicable.</param>
/// <param name="Source">The name of the template or catalog the diagnostic belongs to, when known.</param>
/// <remarks>
/// <para>
/// Equality is the structural equality of the record. The only diagnostic that echoes input text is the abort
/// diagnostic, and it shows at most 64 characters of the offending line; no diagnostic contains more than 64
/// characters of template text.
/// </para>
/// <para>
/// The name <c>Diagnostic</c> can collide with the type of the same name of the compiler platform in a project that
/// references both; such a consumer uses an alias.
/// </para>
/// </remarks>
public readonly record struct Diagnostic(
	string Code,
	DiagnosticSeverity Severity,
	string Message,
	int Line,
	int Column,
	string? Source = null)
{
	/// <summary>
	/// Returns the diagnostic as one line of text.
	/// </summary>
	/// <returns>
	/// The source and a colon when <see cref="Source"/> is not <see langword="null"/>, then the code, the severity name,
	/// <c> at Line:Column</c> only when <see cref="Line"/> is not <c>0</c>, a colon and the message.
	/// </returns>
	/// <remarks>
	/// The numbers are written with the invariant culture, so a column of <c>0</c> prints as <c>2:0</c>.
	/// </remarks>
	public override string ToString()
	{
		string prefix = Source is null ? string.Empty : Source + ": ";
		string position = Line == 0
			? string.Empty
			: " at " + Line.ToString(CultureInfo.InvariantCulture) + ":" + Column.ToString(CultureInfo.InvariantCulture);

		return prefix + Code + " " + GetSeverityName(Severity) + position + ": " + Message;
	}

	private static string GetSeverityName(DiagnosticSeverity severity) => severity switch
	{
		DiagnosticSeverity.Info => nameof(DiagnosticSeverity.Info),
		DiagnosticSeverity.Warning => nameof(DiagnosticSeverity.Warning),
		DiagnosticSeverity.Error => nameof(DiagnosticSeverity.Error),
		_ => ((int)severity).ToString(CultureInfo.InvariantCulture),
	};
}
