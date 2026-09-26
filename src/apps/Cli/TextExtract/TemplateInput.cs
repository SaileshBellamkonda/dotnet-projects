// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace GoldBull.Apps.Cli.TextExtract;

/// <summary>
/// What <c>run</c> and <c>schema</c> read: one template file, or the templates that the catalog of a directory selects for a
/// platform and a command.
/// </summary>
internal sealed class TemplateInput
{
	private TemplateInput(string name, IExtractor? extractor, IReadOnlyList<ColumnDefinition> columns, IReadOnlyList<Diagnostic> diagnostics)
	{
		Name = name;
		Extractor = extractor;
		Columns = columns;
		Diagnostics = diagnostics;
	}

	/// <summary>
	/// Gets the file that a diagnostic of reading is about when it names no template: the template file, or the catalog.
	/// </summary>
	internal string Name { get; }

	/// <summary>
	/// Gets the template or the template set; <see langword="null"/> when reading found an error.
	/// </summary>
	internal IExtractor? Extractor { get; }

	/// <summary>
	/// Gets the columns of a record, in order; empty when reading found an error.
	/// </summary>
	internal IReadOnlyList<ColumnDefinition> Columns { get; }

	/// <summary>
	/// Gets the diagnostics of reading: of the template, or of the catalog and the templates of its entry.
	/// </summary>
	internal IReadOnlyList<Diagnostic> Diagnostics { get; }

	/// <summary>
	/// Reads the template that the arguments name.
	/// </summary>
	/// <param name="arguments">The arguments of the command.</param>
	/// <param name="input">What was read, with or without errors of reading; <see langword="null"/> for a usage error.</param>
	/// <param name="error">A one-line reason for a usage error; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="false"/> when a file or directory cannot be used or no entry of the catalog matches.</returns>
	internal static bool TryLoad(
		RunArguments arguments,
		[NotNullWhen(true)] out TemplateInput? input,
		[NotNullWhen(false)] out string? error)
	{
		ArgumentNullException.ThrowIfNull(arguments);

		return arguments.CatalogDirectory is { } directory
			? TryLoadFromCatalog(directory, arguments.Platform!, arguments.Command!, out input, out error)
			: TryLoadFile(arguments.TemplatePath!, out input, out error);
	}

	/// <summary>
	/// Writes a diagnostic as one line: the file, the position, the severity, the code and the message.
	/// </summary>
	/// <param name="name">The file the diagnostic is about, when it names no template itself.</param>
	/// <param name="diagnostic">The diagnostic.</param>
	/// <returns>The line, ending with a line feed.</returns>
	internal static string Line(string name, Diagnostic diagnostic)
	{
		ArgumentNullException.ThrowIfNull(name);

		return DiagnosticText.Sanitize(diagnostic.Source ?? name)
			+ ":" + diagnostic.Line.ToString(CultureInfo.InvariantCulture)
			+ ":" + diagnostic.Column.ToString(CultureInfo.InvariantCulture)
			+ ": " + diagnostic.Severity
			+ " " + diagnostic.Code
			+ ": " + DiagnosticText.Sanitize(diagnostic.Message)
			+ "\n";
	}

	/// <summary>
	/// Finds the catalog file of a directory.
	/// </summary>
	/// <param name="directory">The directory.</param>
	/// <param name="path">The catalog file when the directory has one; otherwise <see langword="null"/>.</param>
	/// <param name="error">A one-line reason when there is none; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the directory has a catalog.</returns>
	internal static bool TryFindCatalog(string directory, [NotNullWhen(true)] out string? path, [NotNullWhen(false)] out string? error)
	{
		ArgumentNullException.ThrowIfNull(directory);

		path = null;
		if (!Directory.Exists(directory))
		{
			error = "the catalog directory '" + directory + "' does not exist";
			return false;
		}

		string file = Path.Combine(directory, BundleNames.CATALOG_FILE);
		if (!File.Exists(file))
		{
			error = "the directory '" + directory + "' has no '" + BundleNames.CATALOG_FILE + "' file";
			return false;
		}

		path = file;
		error = null;
		return true;
	}

	/// <summary>
	/// Reads and parses the catalog of a directory.
	/// </summary>
	/// <param name="directory">The directory.</param>
	/// <param name="path">The catalog file; <see langword="null"/> when it cannot be read.</param>
	/// <param name="parsed">What parsing gave, with or without errors; <see langword="null"/> when the file cannot be read.</param>
	/// <param name="error">A one-line reason when the file cannot be read; otherwise <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when the file was read.</returns>
	internal static bool TryReadCatalog(
		string directory,
		[NotNullWhen(true)] out string? path,
		[NotNullWhen(true)] out CatalogParseResult? parsed,
		[NotNullWhen(false)] out string? error)
	{
		parsed = null;
		if (!TryFindCatalog(directory, out path, out error))
		{
			return false;
		}

		if (!SourceFileReader.TryReadText(path, path, out string? text, out error))
		{
			path = null;
			return false;
		}

		parsed = TemplateCatalog.Parse(text);
		return true;
	}

	/// <summary>
	/// Gives the template texts of a catalog directory: the file named after the template.
	/// </summary>
	/// <param name="directory">The directory of the catalog.</param>
	/// <param name="onUnreadable">Called with the one-line reason when a template file exists but cannot be read.</param>
	/// <returns>The source for a <see cref="TemplateLibrary"/>; it gives <see langword="null"/> for a name without a readable file.</returns>
	internal static Func<string, string?> TemplateSource(string directory, Action<string> onUnreadable)
	{
		ArgumentNullException.ThrowIfNull(directory);
		ArgumentNullException.ThrowIfNull(onUnreadable);

		// A catalog names a template by letters, digits, '_', '-' and '.', starting with none of the last two, so it names a file of the directory.
		return name =>
		{
			string file = Path.Combine(directory, name + BundleNames.TEMPLATE_EXTENSION);
			if (!File.Exists(file))
			{
				return null;
			}

			if (SourceFileReader.TryReadText(file, file, out string? template, out string? failure))
			{
				return template;
			}

			onUnreadable(failure);
			return null;
		};
	}

	private static bool TryLoadFile(string path, [NotNullWhen(true)] out TemplateInput? input, [NotNullWhen(false)] out string? error)
	{
		input = null;
		if (!TryReadExistingFile("template file", path, out string? text, out error))
		{
			return false;
		}

		TemplateParseResult parsed = TextExtractTemplate.Parse(text);
		input = new TemplateInput(path, parsed.Template, parsed.Template?.Columns ?? [], parsed.Diagnostics);
		return true;
	}

	private static bool TryLoadFromCatalog(
		string directory,
		string platform,
		string command,
		[NotNullWhen(true)] out TemplateInput? input,
		[NotNullWhen(false)] out string? error)
	{
		input = null;
		if (!TryReadCatalog(directory, out string? path, out CatalogParseResult? parsed, out error))
		{
			return false;
		}

		if (parsed.Catalog is not { } catalog)
		{
			input = new TemplateInput(path, null, [], parsed.Diagnostics);
			return true;
		}

		string? unreadable = null;
		TemplateLibrary library = new(catalog, TemplateSource(directory, failure => unreadable ??= failure));

		LibraryLookup? lookup = library.Find(platform, command);
		if (unreadable is not null)
		{
			error = unreadable;
			return false;
		}

		if (lookup is null)
		{
			error = "no entry of the catalog '" + path + "' matches the platform '" + platform + "' and the command '" + command + "'";
			return false;
		}

		input = new TemplateInput(path, lookup.Set, lookup.Set?.Columns ?? [], [.. parsed.Diagnostics, .. lookup.Diagnostics]);
		return true;
	}

	// A usage error names a directory and a missing file apart from a file that cannot be read.
	private static bool TryReadExistingFile(string kind, string path, [NotNullWhen(true)] out string? text, [NotNullWhen(false)] out string? error)
	{
		text = null;
		if (Directory.Exists(path))
		{
			error = "the " + kind + " '" + path + "' is a directory";
			return false;
		}

		if (!File.Exists(path))
		{
			error = "the " + kind + " '" + path + "' does not exist";
			return false;
		}

		return SourceFileReader.TryReadText(path, path, out text, out error);
	}
}
