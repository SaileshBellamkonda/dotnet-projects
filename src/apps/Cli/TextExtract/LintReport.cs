// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// What a run of the <c>lint</c> command found: the lines of the report, the lines of the errors and the counts that the summary and
/// the ceilings need.
/// </summary>
/// <remarks>
/// <para>
/// A diagnostic of severity error goes to the error lines and every other diagnostic to the report lines; every diagnostic is
/// counted by severity and by code. A file that could not be read is an error without a code: it is in the error lines and in the
/// error count only.
/// </para>
/// </remarks>
internal sealed class LintReport
{
	private readonly List<string> _findingLines = [];

	private readonly List<string> _errorLines = [];

	private readonly Dictionary<(string Code, DiagnosticSeverity Severity), int> _counts = [];

	private int _errorCount;

	private int _warningCount;

	private int _infoCount;

	/// <summary>
	/// Gets the number of errors: the diagnostics of severity error and the files that could not be read.
	/// </summary>
	internal int ErrorCount => _errorCount;

	/// <summary>
	/// Gets the number of templates that were read without error and linted.
	/// </summary>
	internal int LintedTemplates { get; private set; }

	/// <summary>
	/// Records a diagnostic of a file: a line of the report, or of the errors for an error.
	/// </summary>
	/// <param name="path">The path of the file as the report shows it.</param>
	/// <param name="diagnostic">The diagnostic.</param>
	internal void Add(string path, Diagnostic diagnostic)
	{
		ArgumentNullException.ThrowIfNull(path);

		string line = DiagnosticText.Sanitize(path)
			+ ":" + diagnostic.Line.ToString(CultureInfo.InvariantCulture)
			+ ":" + diagnostic.Column.ToString(CultureInfo.InvariantCulture)
			+ ": " + SeverityName(diagnostic.Severity)
			+ " " + diagnostic.Code
			+ ": " + DiagnosticText.Sanitize(diagnostic.Message);

		(string Code, DiagnosticSeverity Severity) key = (diagnostic.Code, diagnostic.Severity);
		_counts[key] = _counts.GetValueOrDefault(key) + 1;

		switch (diagnostic.Severity)
		{
			case DiagnosticSeverity.Error:
				_errorLines.Add(line);
				_errorCount++;
				break;
			case DiagnosticSeverity.Warning:
				_findingLines.Add(line);
				_warningCount++;
				break;
			case DiagnosticSeverity.Info:
			default:
				_findingLines.Add(line);
				_infoCount++;
				break;
		}
	}

	/// <summary>
	/// Records a file that could not be read.
	/// </summary>
	/// <param name="message">The one-line reason, without the leading <c>error: </c>.</param>
	internal void AddUnreadable(string message)
	{
		ArgumentNullException.ThrowIfNull(message);

		_errorLines.Add("error: " + DiagnosticText.Sanitize(message));
		_errorCount++;
	}

	/// <summary>
	/// Records a template that was read without error and linted.
	/// </summary>
	internal void AddLintedTemplate() => LintedTemplates++;

	/// <summary>
	/// Counts the warnings with a code, over all files.
	/// </summary>
	/// <param name="code">The diagnostic code.</param>
	/// <returns>The number of diagnostics with the code and the severity warning.</returns>
	internal int WarningCount(string code)
	{
		ArgumentNullException.ThrowIfNull(code);

		return _counts.GetValueOrDefault((code, DiagnosticSeverity.Warning));
	}

	/// <summary>
	/// Renders the report for standard output: the finding lines, the count of each code and severity, and the summary line.
	/// </summary>
	/// <returns>The text; every line, the last included, ends with a line feed.</returns>
	internal string RenderReport()
	{
		StringBuilder builder = new();

		foreach (string line in _findingLines)
		{
			builder.Append(line).Append('\n');
		}

		foreach (KeyValuePair<(string Code, DiagnosticSeverity Severity), int> count in _counts
			.OrderBy(static pair => pair.Key.Code, StringComparer.Ordinal)
			.ThenBy(static pair => pair.Key.Severity))
		{
			builder
				.Append(count.Key.Code).Append(' ').Append(SeverityName(count.Key.Severity))
				.Append(' ').Append(count.Value.ToString(CultureInfo.InvariantCulture)).Append('\n');
		}

		builder
			.Append("linted ").Append(LintedTemplates.ToString(CultureInfo.InvariantCulture))
			.Append(" templates; ").Append(_errorCount.ToString(CultureInfo.InvariantCulture))
			.Append(" errors, ").Append(_warningCount.ToString(CultureInfo.InvariantCulture))
			.Append(" warnings, ").Append(_infoCount.ToString(CultureInfo.InvariantCulture))
			.Append(" infos.\n");

		return builder.ToString();
	}

	/// <summary>
	/// Renders the errors for standard error.
	/// </summary>
	/// <returns>The text, empty when there is no error; every line ends with a line feed.</returns>
	internal string RenderErrors()
	{
		StringBuilder builder = new();

		foreach (string line in _errorLines)
		{
			builder.Append(line).Append('\n');
		}

		return builder.ToString();
	}

	/// <summary>
	/// Finds the ceilings the run exceeds.
	/// </summary>
	/// <param name="ceilings">The ceilings of the command line.</param>
	/// <returns>One line for each ceiling with more warnings than it allows, in the ordinal order of the code, each ending with a line feed; empty when no ceiling is exceeded.</returns>
	internal IReadOnlyList<string> ExceededCeilings(IReadOnlyList<LintCeiling> ceilings)
	{
		ArgumentNullException.ThrowIfNull(ceilings);

		List<string> lines = [];
		foreach (LintCeiling ceiling in ceilings.OrderBy(static candidate => candidate.Code, StringComparer.Ordinal))
		{
			int found = WarningCount(ceiling.Code);
			if (found > ceiling.Maximum)
			{
				lines.Add(
					"error: ceiling exceeded for " + ceiling.Code
					+ ": " + found.ToString(CultureInfo.InvariantCulture)
					+ " warnings, at most " + ceiling.Maximum.ToString(CultureInfo.InvariantCulture) + " allowed\n");
			}
		}

		return lines;
	}

	/// <summary>
	/// Finds the ceilings that can never apply to this run: those for a code that the run reported, but never as a warning.
	/// </summary>
	/// <param name="ceilings">The ceilings of the command line.</param>
	/// <returns>One line for each such ceiling, in the ordinal order of the code, each ending with a line feed; empty when there is none.</returns>
	/// <remarks>
	/// Only warnings count against a ceiling, so a ceiling for a code that is an info or an error never applies. A code that the run did
	/// not report gets no line: the run cannot tell a clean set of templates from a code that is never a warning.
	/// </remarks>
	internal IReadOnlyList<string> CeilingsThatNeverApply(IReadOnlyList<LintCeiling> ceilings)
	{
		ArgumentNullException.ThrowIfNull(ceilings);

		List<string> lines = [];
		foreach (LintCeiling ceiling in ceilings.OrderBy(static candidate => candidate.Code, StringComparer.Ordinal))
		{
			if (WarningCount(ceiling.Code) > 0)
			{
				continue;
			}

			string[] reported =
			[
				.. _counts.Keys
					.Where(key => string.Equals(key.Code, ceiling.Code, StringComparison.Ordinal))
					.Select(static key => key.Severity)
					.Order()
					.Select(static severity => SeverityName(severity)),
			];
			if (reported.Length > 0)
			{
				lines.Add(
					"note: the ceiling for " + ceiling.Code
					+ " does not apply: this run reported the code as " + string.Join(" and ", reported)
					+ ", and only warnings count\n");
			}
		}

		return lines;
	}

	private static string SeverityName(DiagnosticSeverity severity) => severity switch
	{
		DiagnosticSeverity.Info => nameof(DiagnosticSeverity.Info),
		DiagnosticSeverity.Warning => nameof(DiagnosticSeverity.Warning),
		DiagnosticSeverity.Error => nameof(DiagnosticSeverity.Error),
		_ => ((int)severity).ToString(CultureInfo.InvariantCulture),
	};
}
