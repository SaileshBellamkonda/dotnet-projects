// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// Reads and lints the template files of the <c>lint</c> command.
/// </summary>
/// <remarks>
/// <para>
/// Each file is read as UTF-8 and parsed with the default options of the engine. The warnings and infos of reading are findings of
/// the file; the linter, which leaves out what reading already warns about, adds its own findings when reading found no error. The
/// findings of a file are ordered together by line, then column, then code. A file that cannot be read, or a template with an error,
/// is recorded and does not stop the run.
/// </para>
/// </remarks>
internal static class LintRunner
{
	/// <summary>
	/// Reads and lints the files.
	/// </summary>
	/// <param name="files">The files, in the order of the report.</param>
	/// <param name="cancellationToken">The token that cancels the run; it is observed before each file and while a template is linted.</param>
	/// <returns>What the run found.</returns>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is observed cancelled; no report is returned then.</exception>
	internal static LintReport Run(IReadOnlyList<LintFile> files, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(files);

		LintReport report = new();

		foreach (LintFile file in files)
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (!SourceFileReader.TryReadText(file.Path, file.Path, out string? text, out string? error))
			{
				report.AddUnreadable(error);
				continue;
			}

			TemplateParseResult parsed = TextExtractTemplate.Parse(text);

			List<Diagnostic> findings = [];
			foreach (Diagnostic diagnostic in parsed.Diagnostics)
			{
				if (diagnostic.Severity == DiagnosticSeverity.Error)
				{
					report.Add(file.Path, diagnostic);
				}
				else
				{
					findings.Add(diagnostic);
				}
			}

			if (parsed.Succeeded)
			{
				findings.AddRange(TemplateLinter.Lint(parsed.Template, cancellationToken));
				report.AddLintedTemplate();
			}

			// The sort is stable, so the findings of reading stay before those of the linter at the same position and code.
			foreach (Diagnostic finding in findings.OrderBy(static item => item.Line).ThenBy(static item => item.Column).ThenBy(static item => item.Code, StringComparer.Ordinal))
			{
				report.Add(file.Path, finding);
			}
		}

		return report;
	}
}
