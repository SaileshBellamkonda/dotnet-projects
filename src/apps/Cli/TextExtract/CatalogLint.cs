// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// The catalog checks of <c>lint --catalog</c>: templates that no entry names, entries that name a missing template and entries that
/// can never be selected.
/// </summary>
/// <remarks>
/// <para>
/// The codes belong to the application, not to the engine: <c>CAT001</c> (warning) a template file below the directory that no
/// entry can name, <c>CAT002</c> (error) a name of an entry without a file, <c>CAT003</c> (warning) an entry that an earlier one
/// always wins against. The catalog's own diagnostics of reading are reported as well, and a catalog with an error is not
/// checked further.
/// </para>
/// <para>
/// An entry is reported as never selected only when that can be shown: an earlier entry with the same two patterns, or, for an
/// entry whose platform and command are plain text, an earlier entry that matches them. A command pattern matches from the start of
/// a command and ignores the rest, so the plain command also stands for every longer one; an earlier pattern that looks past the
/// end of its match (<c>$</c>, <c>\b</c>, a look-ahead, an atomic group and the like) is left out of the second check, because it
/// may not match all of them; an entry that only such a pattern shadows is not reported.
/// </para>
/// </remarks>
internal static class CatalogLint
{
	private const string UNREFERENCED = "CAT001";
	private const string MISSING = "CAT002";
	private const string SHADOWED = "CAT003";

	// The characters that give a catalog pattern another meaning than its own text.
	private static readonly System.Buffers.SearchValues<char> _special = System.Buffers.SearchValues.Create("\\.^$|?*+()[]{}");

	private static readonly string[] _lookingPast = ["$", "\\z", "\\Z", "\\b", "\\B", "(?=", "(?!", "(?>", "(?("];

	/// <summary>
	/// Lists the template files below a catalog directory.
	/// </summary>
	/// <param name="directory">The directory named by <c>--catalog</c>.</param>
	/// <param name="files">The files, in the order of the lint report; empty when the directory holds none.</param>
	/// <param name="error">A one-line reason when the directory cannot be used; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the directory has a catalog and can be listed.</returns>
	internal static bool TryCollect(
		string directory,
		[NotNullWhen(true)] out IReadOnlyList<LintFile>? files,
		[NotNullWhen(false)] out string? error)
	{
		ArgumentNullException.ThrowIfNull(directory);

		files = null;
		if (!TemplateInput.TryFindCatalog(directory, out _, out error))
		{
			return false;
		}

		// A directory of a catalog needs no template: its missing ones are findings, not a mistyped location.
		EnumerationOptions options = new() { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.None };
		if (!Directory.EnumerateFiles(directory, "*" + BundleNames.TEMPLATE_EXTENSION, options).Any())
		{
			files = [];
			error = null;
			return true;
		}

		return LintFileList.TryCollect([directory], out files, out error);
	}

	/// <summary>
	/// Checks the catalog of a directory and adds what it finds to a report.
	/// </summary>
	/// <param name="directory">The directory named by <c>--catalog</c>.</param>
	/// <param name="templates">The template files below the directory.</param>
	/// <param name="report">The report of the lint run.</param>
	/// <param name="cancellationToken">The token that cancels the run; it is observed before each entry is examined.</param>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is observed cancelled.</exception>
	internal static void Run(string directory, IReadOnlyList<LintFile> templates, LintReport report, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(directory);
		ArgumentNullException.ThrowIfNull(templates);
		ArgumentNullException.ThrowIfNull(report);

		string path = Path.Combine(directory, BundleNames.CATALOG_FILE);
		if (!SourceFileReader.TryReadText(path, path, out string? text, out string? error))
		{
			report.AddUnreadable(error);
			return;
		}

		CatalogParseResult parsed = TemplateCatalog.Parse(text);
		foreach (Diagnostic diagnostic in parsed.Diagnostics)
		{
			report.Add(path, diagnostic);
		}

		if (parsed.Catalog is not { } catalog)
		{
			return;
		}

		HashSet<string> named = new(StringComparer.Ordinal);
		Dictionary<(string Platform, string Command), int> patterns = [];
		for (int i = 0; i < catalog.Entries.Count; i++)
		{
			cancellationToken.ThrowIfCancellationRequested();
			CatalogEntry entry = catalog.Entries[i];
			foreach (string name in entry.TemplateNames)
			{
				if (named.Add(name) && !File.Exists(Path.Combine(directory, name + BundleNames.TEMPLATE_EXTENSION)))
				{
					report.Add(path, Finding(MISSING, DiagnosticSeverity.Error, entry.Line, "The entry names the template '" + DiagnosticText.Cut(name) + "', which the directory does not hold."));
				}
			}

			if (FindShadow(catalog.Entries, i, patterns) is { } reason)
			{
				report.Add(path, Finding(SHADOWED, DiagnosticSeverity.Warning, entry.Line, "This entry is never selected: " + reason));
			}

			_ = patterns.TryAdd((entry.PlatformPattern, entry.CommandPattern), entry.Line);
		}

		foreach (LintFile file in templates)
		{
			string relative = Path.GetRelativePath(directory, file.Path);
			if (relative.Contains(Path.DirectorySeparatorChar, StringComparison.Ordinal) || !named.Contains(Path.GetFileNameWithoutExtension(relative)))
			{
				report.Add(file.Path, Finding(UNREFERENCED, DiagnosticSeverity.Warning, 0, "No entry of the catalog names this template."));
			}
		}
	}

	// Why the entry at the index is never selected, or null when that cannot be shown.
	private static string? FindShadow(IReadOnlyList<CatalogEntry> entries, int index, Dictionary<(string Platform, string Command), int> patterns)
	{
		CatalogEntry entry = entries[index];
		if (patterns.TryGetValue((entry.PlatformPattern, entry.CommandPattern), out int same))
		{
			return "the entry at line " + same.ToString(CultureInfo.InvariantCulture) + " has the same platform and command patterns.";
		}

		string platform = entry.PlatformPattern;
		string command = entry.CommandPattern;
		if (platform.AsSpan().ContainsAny(_special) || command.AsSpan().ContainsAny(_special))
		{
			return null;
		}

		for (int i = 0; i < index; i++)
		{
			CatalogEntry earlier = entries[i];
			if (!Array.Exists(_lookingPast, part => earlier.CommandPattern.Contains(part, StringComparison.Ordinal)) && earlier.IsMatch(platform, command))
			{
				return "the entry at line " + earlier.Line.ToString(CultureInfo.InvariantCulture) + " matches its platform '" + DiagnosticText.Cut(platform)
					+ "' and command '" + DiagnosticText.Cut(command) + "' first.";
			}
		}

		return null;
	}

	private static Diagnostic Finding(string code, DiagnosticSeverity severity, int line, string message) => new(code, severity, message, line, 0, null);
}
