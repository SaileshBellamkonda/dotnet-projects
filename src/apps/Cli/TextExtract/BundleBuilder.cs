// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Apps.Cli.TextExtract.Import;

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// Converts every file of a collection in memory with the importer and collects the diagnostics, the observations and the
/// files of the bundle.
/// </summary>
/// <remarks>
/// <para>
/// Nothing is written here. The files are converted in the order of the source: the templates in the ordinal order of their
/// file names, the index last. The bundle files follow the same order: the converted templates, the catalog, the licence
/// file and the version file.
/// </para>
/// <para>
/// With a platform list every file is still converted and every diagnostic is still reported; only what is returned for
/// writing is narrowed: the catalog entries whose platform pattern matches a listed platform, the templates those entries
/// name and the catalog text without the other entries (see <see cref="PlatformFilter"/>). A template that no entry names is
/// not returned. When the platform list has a problem the bundle is not narrowed and the report holds the error.
/// </para>
/// </remarks>
internal static class BundleBuilder
{
	/// <summary>
	/// Converts a collection.
	/// </summary>
	/// <param name="directory">The classified source directory.</param>
	/// <param name="contents">The content of its files.</param>
	/// <param name="tag">The release tag of the notices.</param>
	/// <param name="sourcePrefix">The text put before a legacy file name to form the source path of a notice.</param>
	/// <param name="platforms">The platforms to keep, or <see langword="null"/> to keep everything.</param>
	/// <param name="cancellationToken">The token that cancels the run; it is observed before each file.</param>
	/// <returns>The report and the files of the bundle.</returns>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	internal static BundleBuild Build(
		SourceDirectory directory,
		SourceContents contents,
		string tag,
		string sourcePrefix,
		PlatformList? platforms,
		CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(directory);
		ArgumentNullException.ThrowIfNull(contents);
		ArgumentNullException.ThrowIfNull(tag);
		ArgumentNullException.ThrowIfNull(sourcePrefix);

		ConversionReport report = new();
		List<BundleFile> files = [];

		foreach (LegacySource template in contents.Templates)
		{
			cancellationToken.ThrowIfCancellationRequested();
			ConvertTemplate(template, tag, sourcePrefix, report, files);
		}

		cancellationToken.ThrowIfCancellationRequested();
		ConvertIndex(directory, contents, tag, sourcePrefix, platforms, report, files);

		files.Add(new BundleFile { Name = BundleNames.LICENSE_FILE, Content = contents.License });
		files.Add(new BundleFile { Name = BundleNames.VERSION_FILE, Content = TextEncodings.Encode(tag + "\n") });

		return new BundleBuild { Report = report, Files = files };
	}

	private static void ConvertTemplate(LegacySource template, string tag, string sourcePrefix, ConversionReport report, List<BundleFile> files)
	{
		if (template.Text is null)
		{
			report.AddDiagnostic(
				template.FileName,
				new Diagnostic(
					ImportDiagnosticCodes.TX3104,
					DiagnosticSeverity.Error,
					"'" + DiagnosticText.Cut(template.TemplateName) + "' is not a valid template name.",
					0,
					0));
			return;
		}

		ImportOptions options = new() { SourcePath = sourcePrefix + template.FileName, UpstreamTag = tag };
		ImportResult result = LegacyTemplateImporter.Convert(template.Text, options);
		string outputName = template.TemplateName + BundleNames.TEMPLATE_EXTENSION;

		AddDiagnostics(report, template.FileName, outputName, result, template.Text.Length > options.Limits.MaxTemplateChars);

		if (result.Succeeded)
		{
			report.AddConvertedTemplate();
			files.Add(new BundleFile { Name = outputName, Content = TextEncodings.Encode(result.Text) });
		}
	}

	private static void ConvertIndex(
		SourceDirectory directory,
		SourceContents contents,
		string tag,
		string sourcePrefix,
		PlatformList? platforms,
		ConversionReport report,
		List<BundleFile> files)
	{
		ImportOptions options = new() { SourcePath = sourcePrefix + BundleNames.INDEX_FILE, UpstreamTag = tag };
		ImportResult result = LegacyIndexImporter.Convert(contents.IndexText, options);

		AddDiagnostics(report, BundleNames.INDEX_FILE, BundleNames.CATALOG_FILE, result, contents.IndexText.Length > options.CatalogLimits.MaxCatalogChars);

		if (result.Succeeded)
		{
			CatalogParseResult parsed = TemplateCatalog.Parse(result.Text, options.CatalogLimits);
			IReadOnlyList<CatalogEntry> entries = parsed.Catalog?.Entries ?? [];
			report.SetIndexEntries(entries.Count);
			AddIndexObservations(contents, entries, report);

			string catalogText = platforms is null ? result.Text : ApplyPlatforms(platforms, entries, result.Text, options, report, files);
			files.Add(new BundleFile { Name = BundleNames.CATALOG_FILE, Content = TextEncodings.Encode(catalogText) });
		}

		foreach (string ignored in directory.IgnoredEntries)
		{
			report.AddIgnored(ignored);
		}
	}

	/// <summary>
	/// Narrows the bundle to the listed platforms: reports the problems of the platform list and, when it has none, removes the
	/// templates that no kept entry names from the files and returns the catalog text without the other entries.
	/// </summary>
	/// <returns>The text of the catalog to write; the converted text itself when the platform list has a problem.</returns>
	private static string ApplyPlatforms(
		PlatformList platforms,
		IReadOnlyList<CatalogEntry> entries,
		string catalogText,
		ImportOptions options,
		ConversionReport report,
		List<BundleFile> files)
	{
		PlatformSelection selection = PlatformFilter.Select(entries, platforms.Entries, options.CatalogLimits.MatchTimeout);

		foreach (PlatformProblem problem in selection.Problems)
		{
			report.AddPlatformProblem(platforms.FileName, problem.LineNumber, problem.Message);
		}

		if (selection.Problems.Count > 0)
		{
			return catalogText;
		}

		HashSet<string> keptTemplates = new(StringComparer.Ordinal);
		foreach (CatalogEntry entry in selection.KeptEntries)
		{
			foreach (string name in entry.TemplateNames)
			{
				keptTemplates.Add(name);
			}
		}

		// At this point the files are the converted templates; the catalog is added after this call.
		files.RemoveAll(file => !keptTemplates.Contains(file.Name[..^BundleNames.TEMPLATE_EXTENSION.Length]));
		report.SetKept(files.Count, selection.KeptEntries.Count);

		return PlatformFilter.FilterCatalog(catalogText, selection.DroppedEntries, platforms.FileName);
	}

	private static void AddIndexObservations(SourceContents contents, IReadOnlyList<CatalogEntry> entries, ConversionReport report)
	{
		HashSet<string> referenced = new(StringComparer.Ordinal);
		foreach (CatalogEntry entry in entries)
		{
			foreach (string name in entry.TemplateNames)
			{
				referenced.Add(name);
			}
		}

		HashSet<string> present = new(StringComparer.Ordinal);
		foreach (LegacySource template in contents.Templates)
		{
			present.Add(template.TemplateName);
			if (!referenced.Contains(template.TemplateName))
			{
				report.AddNotReferenced(template.FileName);
			}
		}

		List<string> missing = [.. referenced.Where(name => !present.Contains(name))];
		missing.Sort(StringComparer.Ordinal);
		foreach (string name in missing)
		{
			report.AddMissingFile(name);
		}
	}

	private static void AddDiagnostics(ConversionReport report, string legacyName, string outputName, ImportResult result, bool legacyTextTooLong)
	{
		foreach (Diagnostic diagnostic in result.Diagnostics)
		{
			// The positions of the importer's own diagnostics (TX3xxx, and the size check of the legacy text) refer to the
			// legacy file; those of the verification parse refer to the converted text.
			bool refersToLegacy = diagnostic.Code.StartsWith("TX3", StringComparison.Ordinal)
				|| (legacyTextTooLong && string.Equals(diagnostic.Code, DiagnosticCodes.TX0001, StringComparison.Ordinal));

			report.AddDiagnostic(refersToLegacy ? legacyName : outputName, diagnostic);
		}
	}
}
