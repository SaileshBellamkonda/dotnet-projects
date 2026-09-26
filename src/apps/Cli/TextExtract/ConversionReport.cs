// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text;

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// The report of a run: the diagnostics of every file, the observations about the collection and the summary line.
/// </summary>
/// <remarks>
/// <para>
/// The report is text of LF-terminated lines, in this order: the diagnostics (one line each, after the name of the file;
/// the problems of a platform file come last among them), the observations (templates the index does not name, index
/// names without a template file, ignored entries), with <c>--platforms</c> one line with the numbers kept and dropped (only
/// when the run has no error, because only then is anything written), and the summary. Control characters in a file name are replaced, so that one item is always one line.
/// </para>
/// </remarks>
internal sealed class ConversionReport
{
	private readonly List<string> _diagnosticLines = [];

	private readonly List<string> _observationLines = [];

	private int _errorCount;

	private int _warningCount;

	private int _infoCount;

	/// <summary>
	/// Gets the number of error diagnostics added so far.
	/// </summary>
	internal int ErrorCount => _errorCount;

	/// <summary>
	/// Gets the number of templates converted without error.
	/// </summary>
	internal int ConvertedTemplates { get; private set; }

	/// <summary>
	/// Gets the number of entries of the converted catalog; <c>0</c> when the index failed.
	/// </summary>
	internal int IndexEntries { get; private set; }

	/// <summary>
	/// Gets a value indicating whether the numbers of templates and entries kept by the platform file were recorded.
	/// </summary>
	internal bool IsFiltered { get; private set; }

	/// <summary>
	/// Gets the number of templates the platform file keeps; <c>0</c> unless <see cref="IsFiltered"/>.
	/// </summary>
	internal int KeptTemplates { get; private set; }

	/// <summary>
	/// Gets the number of catalog entries the platform file keeps; <c>0</c> unless <see cref="IsFiltered"/>.
	/// </summary>
	internal int KeptEntries { get; private set; }

	/// <summary>
	/// Adds a diagnostic to the report and counts it by severity.
	/// </summary>
	/// <param name="fileName">The name of the file the diagnostic is reported for.</param>
	/// <param name="diagnostic">The diagnostic.</param>
	internal void AddDiagnostic(string fileName, Diagnostic diagnostic)
	{
		ArgumentNullException.ThrowIfNull(fileName);

		_diagnosticLines.Add(DiagnosticText.Sanitize(fileName) + ": " + diagnostic.ToString());

		switch (diagnostic.Severity)
		{
			case DiagnosticSeverity.Error:
				_errorCount++;
				break;
			case DiagnosticSeverity.Warning:
				_warningCount++;
				break;
			case DiagnosticSeverity.Info:
			default:
				_infoCount++;
				break;
		}
	}

	/// <summary>
	/// Adds a problem of the platform file to the report and counts it as an error.
	/// </summary>
	/// <param name="fileName">The name of the platform file, without its directory.</param>
	/// <param name="lineNumber">The 1-based line of the platform file the problem is about.</param>
	/// <param name="message">The description of the problem.</param>
	internal void AddPlatformProblem(string fileName, int lineNumber, string message)
	{
		ArgumentNullException.ThrowIfNull(fileName);
		ArgumentNullException.ThrowIfNull(message);

		_diagnosticLines.Add(DiagnosticText.Sanitize(fileName) + ": line " + lineNumber.ToString(CultureInfo.InvariantCulture) + ": " + DiagnosticText.Sanitize(message));
		_errorCount++;
	}

	/// <summary>
	/// Records the numbers of templates and catalog entries that the platform file keeps; the rest of the converted ones are
	/// dropped.
	/// </summary>
	/// <param name="templates">The number of templates kept.</param>
	/// <param name="entries">The number of catalog entries kept.</param>
	internal void SetKept(int templates, int entries)
	{
		IsFiltered = true;
		KeptTemplates = templates;
		KeptEntries = entries;
	}

	/// <summary>
	/// Counts a template that was converted without error.
	/// </summary>
	internal void AddConvertedTemplate() => ConvertedTemplates++;

	/// <summary>
	/// Records the number of entries of the converted catalog.
	/// </summary>
	/// <param name="count">The number of entries.</param>
	internal void SetIndexEntries(int count) => IndexEntries = count;

	/// <summary>
	/// Adds the observation that no entry of the index names a template file.
	/// </summary>
	/// <param name="fileName">The name of the template file.</param>
	internal void AddNotReferenced(string fileName)
	{
		ArgumentNullException.ThrowIfNull(fileName);

		_observationLines.Add(DiagnosticText.Sanitize(fileName) + ": not referenced by the index");
	}

	/// <summary>
	/// Adds the observation that the index names a template that has no file.
	/// </summary>
	/// <param name="templateName">The name of the template.</param>
	internal void AddMissingFile(string templateName)
	{
		ArgumentNullException.ThrowIfNull(templateName);

		_observationLines.Add("index: template '" + DiagnosticText.Sanitize(templateName) + "' has no file");
	}

	/// <summary>
	/// Adds the observation that an entry of the source directory is ignored.
	/// </summary>
	/// <param name="entryName">The name of the entry.</param>
	internal void AddIgnored(string entryName)
	{
		ArgumentNullException.ThrowIfNull(entryName);

		_observationLines.Add(DiagnosticText.Sanitize(entryName) + ": ignored");
	}

	/// <summary>
	/// Renders the report.
	/// </summary>
	/// <returns>The lines of the report, each ended by a line feed, the summary line last.</returns>
	internal string Render()
	{
		StringBuilder builder = new();

		foreach (string line in _diagnosticLines)
		{
			builder.Append(line).Append('\n');
		}

		foreach (string line in _observationLines)
		{
			builder.Append(line).Append('\n');
		}

		if (IsFiltered && _errorCount == 0)
		{
			builder
				.Append("kept ").Append(KeptTemplates.ToString(CultureInfo.InvariantCulture))
				.Append(" templates and ").Append(KeptEntries.ToString(CultureInfo.InvariantCulture))
				.Append(" index entries; dropped ").Append((ConvertedTemplates - KeptTemplates).ToString(CultureInfo.InvariantCulture))
				.Append(" templates and ").Append((IndexEntries - KeptEntries).ToString(CultureInfo.InvariantCulture))
				.Append(" index entries.\n");
		}

		builder
			.Append("converted ").Append(ConvertedTemplates.ToString(CultureInfo.InvariantCulture))
			.Append(" templates and ").Append(IndexEntries.ToString(CultureInfo.InvariantCulture))
			.Append(" index entries; ").Append(_errorCount.ToString(CultureInfo.InvariantCulture))
			.Append(" errors, ").Append(_warningCount.ToString(CultureInfo.InvariantCulture))
			.Append(" warnings, ").Append(_infoCount.ToString(CultureInfo.InvariantCulture))
			.Append(" infos.\n");

		return builder.ToString();
	}
}
