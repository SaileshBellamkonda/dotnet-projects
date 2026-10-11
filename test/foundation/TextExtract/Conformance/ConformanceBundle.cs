// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Conformance;

/// <summary>
/// The converted bundles opened as section 4 of docs/dev/textextract/converter-spec.md says (&quot;Using a bundle&quot;), one for each folder of vendored templates that the test project lists: for each folder the catalog
/// <c>index.textextract-catalog</c> parsed with <see cref="TemplateCatalog.Parse(string, CatalogOptions?)"/> and a <see cref="TemplateLibrary"/> whose source returns the text of
/// <c>NAME.textextract</c> in the folder, or <see langword="null"/> when there is no such file. A lookup by platform and command, and a lookup of a template by name, ask the folders in the order of the list and
/// answer from the first that has the entry or the file, so a fixture runs against the folder that carries its platform. It is a class fixture, so a
/// test class reads and parses each template once (the library caches them) however many fixtures it runs.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects the fixture into the constructor of public test classes, which forces it to be public.")]
public sealed class ConformanceBundle
{
	/// <summary>The name of the catalog file of a bundle.</summary>
	internal const string CATALOG_FILE = "index.textextract-catalog";

	/// <summary>The extension of the template files of a bundle.</summary>
	internal const string TEMPLATE_EXTENSION = ".textextract";

	/// <summary>Initializes a new instance of the <see cref="ConformanceBundle"/> class over the bundles that the test project names.</summary>
	/// <exception cref="InvalidOperationException">The catalog of a bundle does not parse.</exception>
	public ConformanceBundle()
		: this(ConformanceLocations.BundleDirectories)
	{
	}

	/// <summary>Initializes a new instance of the <see cref="ConformanceBundle"/> class over the given folders.</summary>
	/// <param name="directories">The directories of the converted bundles, at least one.</param>
	/// <exception cref="ArgumentException">The list is empty.</exception>
	/// <exception cref="InvalidOperationException">The catalog of a bundle does not parse.</exception>
	internal ConformanceBundle(IReadOnlyList<string> directories)
	{
		ArgumentNullException.ThrowIfNull(directories);
		if (directories.Count == 0)
		{
			throw new ArgumentException("A bundle needs at least one directory.", nameof(directories));
		}

		Folders = [.. directories.Select(static directory => new BundleFolder(directory))];
		BundleDirectories = [.. directories];
		Source = name => Folders.Select(folder => folder.Source(name)).FirstOrDefault(static text => text is not null);
	}

	/// <summary>Gets the directories of the bundles, in the order of the list.</summary>
	public IReadOnlyList<string> BundleDirectories { get; }

	/// <summary>Gets the opened bundles, one for each directory, in the order of the list.</summary>
	internal IReadOnlyList<BundleFolder> Folders { get; }

	/// <summary>Gets the function that reads a template by name from the first folder that has a file for it, or gives <see langword="null"/> when none has.</summary>
	internal Func<string, string?> Source { get; }

	/// <summary>Looks up the template set of a platform and a command in the folders, in order.</summary>
	/// <param name="platform">The platform.</param>
	/// <param name="command">The command.</param>
	/// <returns>The lookup of the first folder whose catalog has an entry for them, or <see langword="null"/> when none has.</returns>
	internal LibraryLookup? Find(string platform, string command)
	{
		foreach (BundleFolder folder in Folders)
		{
			LibraryLookup? lookup = folder.Library.Find(platform, command);
			if (lookup is not null)
			{
				return lookup;
			}
		}

		return null;
	}

	/// <summary>Looks up the catalog entry of a platform and a command in the folders, in order.</summary>
	/// <param name="platform">The platform.</param>
	/// <param name="command">The command.</param>
	/// <returns>The entry of the first folder whose catalog has one, or <see langword="null"/> when none has.</returns>
	internal CatalogEntry? FindEntry(string platform, string command)
	{
		foreach (BundleFolder folder in Folders)
		{
			CatalogEntry? entry = folder.Catalog.Find(platform, command);
			if (entry is not null)
			{
				return entry;
			}
		}

		return null;
	}

	/// <summary>Gets the library that a fixture runs against: the library of the first folder whose catalog has an entry for its platform and command.</summary>
	/// <param name="fixture">The fixture.</param>
	/// <returns>That library; the library of the first folder when no folder has an entry, so that the runner reports the missing entry as it always did.</returns>
	internal TemplateLibrary LibraryFor(ConformanceFixture fixture)
	{
		ArgumentNullException.ThrowIfNull(fixture);
		foreach (BundleFolder folder in Folders)
		{
			if (folder.Catalog.Find(fixture.Platform, fixture.Command) is not null)
			{
				return folder.Library;
			}
		}

		return Folders[0].Library;
	}
}

/// <summary>One converted bundle opened: its directory, the parsed catalog, the library over it and the source that reads its templates.</summary>
internal sealed class BundleFolder
{
	/// <summary>Initializes a new instance of the <see cref="BundleFolder"/> class over a directory of a converted bundle.</summary>
	/// <param name="directory">The directory.</param>
	/// <exception cref="InvalidOperationException">The catalog of the bundle does not parse.</exception>
	internal BundleFolder(string directory)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(directory);
		Directory = directory;
		CatalogParseResult parsed = TemplateCatalog.Parse(Utf8Text.ReadAllText(Path.Combine(directory, ConformanceBundle.CATALOG_FILE)));
		if (!parsed.Succeeded || parsed.Catalog is null)
		{
			throw new InvalidOperationException("The catalog of the bundle '" + directory + "' does not parse: " + string.Join("; ", parsed.Diagnostics.Where(static d => d.Severity == DiagnosticSeverity.Error)));
		}

		Catalog = parsed.Catalog;
		Source = BundleTemplateSource.ForDirectory(directory);
		Library = new TemplateLibrary(Catalog, Source);
	}

	/// <summary>Gets the directory of the bundle.</summary>
	internal string Directory { get; }

	/// <summary>Gets the catalog of the bundle.</summary>
	internal TemplateCatalog Catalog { get; }

	/// <summary>Gets the library over the bundle.</summary>
	internal TemplateLibrary Library { get; }

	/// <summary>Gets the function that reads a template of the bundle by name.</summary>
	internal Func<string, string?> Source { get; }
}
