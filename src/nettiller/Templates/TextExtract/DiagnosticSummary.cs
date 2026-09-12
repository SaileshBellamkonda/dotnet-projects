// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// Describes the diagnostics of the engine in forms that are safe to show, because they never hold a line of the device output: a short text and the failure and warnings of a parse outcome.
/// </summary>
/// <remarks>
/// <para>
/// The message of a diagnostic is not used: the abort diagnostic (TX1001) echoes up to 64 characters of the input line, and other messages echo template text. What is written is the source (the name of
/// the template), the code and the name of the code, and for a problem in a template or a catalog its line and column. A run-time diagnostic (the codes TX1001 to TX1010) names a line of the input,
/// not a position in a template, so its line is left out.
/// </para>
/// </remarks>
internal static class DiagnosticSummary
{
	private const int MAX_LISTED = 5;
	private const string RUN_TIME_PREFIX = "TX1";

	/// <summary>Describes the errors of a list of diagnostics.</summary>
	/// <param name="diagnostics">The diagnostics; warnings and infos are skipped.</param>
	/// <returns>The errors separated by semicolons, at most five of them followed by a count of the rest; the empty text when there is no error.</returns>
	internal static string Describe(IReadOnlyList<Diagnostic> diagnostics)
	{
		ArgumentNullException.ThrowIfNull(diagnostics);

		StringBuilder builder = new();
		int errors = 0;
		foreach (Diagnostic diagnostic in diagnostics)
		{
			if (diagnostic.Severity != DiagnosticSeverity.Error)
			{
				continue;
			}

			errors++;
			if (errors > MAX_LISTED)
			{
				continue;
			}

			if (builder.Length > 0)
			{
				builder.Append("; ");
			}

			Append(builder, diagnostic);
		}

		if (errors > MAX_LISTED)
		{
			builder.Append(CultureInfo.InvariantCulture, $"; and {errors - MAX_LISTED} more");
		}

		return builder.ToString();
	}

	/// <summary>Says where and why a parse failed: the first error of a list of diagnostics.</summary>
	/// <param name="diagnostics">The diagnostics; warnings and infos are skipped.</param>
	/// <param name="ruleLine">The line, in its template, of the rule that failed the run, or <c>0</c>.</param>
	/// <returns>
	/// The code and the source of the first error and, for a run-time diagnostic, its line of the output (a position in a template or a catalog is not one, so the line of another diagnostic is
	/// <c>0</c>); <see langword="null"/> when there is no error.
	/// </returns>
	internal static ParseFailure? FailureOf(IReadOnlyList<Diagnostic> diagnostics, int ruleLine)
	{
		ArgumentNullException.ThrowIfNull(diagnostics);

		foreach (Diagnostic diagnostic in diagnostics)
		{
			if (diagnostic.Severity == DiagnosticSeverity.Error)
			{
				return new ParseFailure(diagnostic.Code, diagnostic.Source, IsRunTime(diagnostic.Code) ? diagnostic.Line : 0, ruleLine);
			}
		}

		return null;
	}

	/// <summary>Lists the warnings of the diagnostics of a run.</summary>
	/// <param name="diagnostics">The diagnostics of an extraction, whose lines are lines of the output.</param>
	/// <returns>One warning per diagnostic of the severity <see cref="DiagnosticSeverity.Warning"/>, in their order; the empty list when there is none.</returns>
	internal static IReadOnlyList<ParseWarning> WarningsOf(IReadOnlyList<Diagnostic> diagnostics)
	{
		ArgumentNullException.ThrowIfNull(diagnostics);

		List<ParseWarning>? warnings = null;
		foreach (Diagnostic diagnostic in diagnostics)
		{
			if (diagnostic.Severity == DiagnosticSeverity.Warning)
			{
				(warnings ??= []).Add(new ParseWarning(diagnostic.Code, diagnostic.Source, diagnostic.Line));
			}
		}

		return warnings is null ? [] : warnings.AsReadOnly();
	}

	private static bool IsRunTime(string code) => code.StartsWith(RUN_TIME_PREFIX, StringComparison.Ordinal);

	private static void Append(StringBuilder builder, Diagnostic diagnostic)
	{
		if (diagnostic.Source is { Length: > 0 } source)
		{
			builder.Append(source).Append(": ");
		}

		builder.Append(diagnostic.Code);
		if (DiagnosticCodes.GetName(diagnostic.Code) is { } name)
		{
			builder.Append(' ').Append(name);
		}

		if (diagnostic.Line > 0 && !IsRunTime(diagnostic.Code))
		{
			builder.Append(CultureInfo.InvariantCulture, $" at {diagnostic.Line}:{diagnostic.Column}");
		}
	}
}
