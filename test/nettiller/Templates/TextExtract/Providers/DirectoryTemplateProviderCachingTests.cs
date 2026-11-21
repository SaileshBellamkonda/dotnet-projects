// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;

namespace GoldBull.NetTiller.Templates.TextExtract.Providers;

/// <summary>
/// Tests of the caching of <see cref="DirectoryTemplateProvider"/>: a library that was built is kept for the life of the provider, whatever happens to the files, and a new provider reads the files again.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DirectoryTemplateProviderCachingTests : IDisposable
{
	private static readonly Dictionary<string, string> _widgets = new() { [WIDGET_TEMPLATE_NAME] = WIDGET_TEMPLATE };

	private readonly TemporaryTemplateDirectory _directory = new();

	/// <summary>Deletes the temporary directory.</summary>
	public void Dispose() => _directory.Dispose();

	/// <summary>Once the library is built, the catalog is not read again: deleting it changes nothing.</summary>
	[Fact]
	public void Find_CatalogDeletedAfterTheLibraryWasBuilt_StillReturnsTheSameSet()
	{
		// Arrange
		string folder = _directory.WriteCollection(WIDGET_CATALOG, _widgets);
		DirectoryTemplateProvider provider = new(folder);
		LibraryLookup first = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND)!;
		File.Delete(Path.Combine(folder, "index.textextract-catalog"));
		File.Delete(Path.Combine(folder, WIDGET_TEMPLATE_NAME + ".textextract"));

		// Act
		LibraryLookup? second = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND);

		// Assert
		Assert.NotNull(second);
		Assert.Same(first.Set, second.Set);
	}

	/// <summary>A new catalog entry written after the library was built is not seen by that provider.</summary>
	[Fact]
	public void Find_EntryAddedAfterTheLibraryWasBuilt_IsNotSeen()
	{
		// Arrange
		_ = _directory.WriteCollection(WIDGET_CATALOG, _widgets);
		DirectoryTemplateProvider provider = new(_directory.FullPath);
		_ = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND);
		_ = _directory.WriteText("index.textextract-catalog", Catalog((WIDGET_PLATFORM, WIDGET_COMMAND, WIDGET_TEMPLATE_NAME), (WIDGET_PLATFORM, "show more", WIDGET_TEMPLATE_NAME)));

		// Act
		LibraryLookup? lookup = provider.Find(WIDGET_PLATFORM, "show more");

		// Assert
		Assert.Null(lookup);
	}

	/// <summary>A template that was read is not read again: rewriting its file changes nothing for that provider.</summary>
	[Fact]
	public void Find_TemplateRewrittenAfterItWasRead_ReturnsTheSameSet()
	{
		// Arrange
		_ = _directory.WriteCollection(WIDGET_CATALOG, _widgets);
		DirectoryTemplateProvider provider = new(_directory.FullPath);
		LibraryLookup first = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND)!;
		_ = _directory.WriteText(WIDGET_TEMPLATE_NAME + ".textextract", Identified("OTHER"));

		// Act
		LibraryLookup? second = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND);

		// Assert
		Assert.NotNull(second);
		Assert.Same(first.Set, second.Set);
		Assert.Equal(["NAME", "SIZE", "TAGS"], second.Set!.FieldNames);
	}

	/// <summary>A template that was read by name is cached by name.</summary>
	[Fact]
	public void GetTemplate_SameNameTwice_ReturnsTheSameTemplate()
	{
		// Arrange
		_ = _directory.WriteCollection(WIDGET_CATALOG, _widgets);
		DirectoryTemplateProvider provider = new(_directory.FullPath);
		TemplateParseResult first = provider.GetTemplate(WIDGET_TEMPLATE_NAME);
		_ = _directory.WriteText(WIDGET_TEMPLATE_NAME + ".textextract", Identified("OTHER"));

		// Act
		TemplateParseResult second = provider.GetTemplate(WIDGET_TEMPLATE_NAME);

		// Assert
		Assert.NotNull(first.Template);
		Assert.Same(first.Template, second.Template);
	}

	/// <summary>The failed lookup of a missing template file is cached as well: writing the file afterwards does not repair that provider.</summary>
	[Fact]
	public void Find_TemplateFileWrittenAfterAFailedLookup_StaysFailedForTheSameProvider()
	{
		// Arrange
		_ = _directory.WriteCollection(WIDGET_CATALOG, new Dictionary<string, string>());
		DirectoryTemplateProvider provider = new(_directory.FullPath);
		Assert.False(provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND)!.Succeeded);
		_ = _directory.WriteText(WIDGET_TEMPLATE_NAME + ".textextract", WIDGET_TEMPLATE);

		// Act
		LibraryLookup? lookup = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND);

		// Assert
		Assert.NotNull(lookup);
		Assert.False(lookup.Succeeded);
	}

	/// <summary>The templates that the catalog names are read when the library is built: one that no lookup had asked for is not read again, so rewriting its file changes nothing.</summary>
	[Fact]
	public void Find_TemplateRewrittenBeforeItWasAskedFor_ReadsTheTextOfWhenTheLibraryWasBuilt()
	{
		// Arrange
		string catalog = Catalog((WIDGET_PLATFORM, WIDGET_COMMAND, WIDGET_TEMPLATE_NAME), (WIDGET_PLATFORM, "show more", "more_template"));
		_ = _directory.WriteCollection(catalog, new Dictionary<string, string> { [WIDGET_TEMPLATE_NAME] = WIDGET_TEMPLATE, ["more_template"] = Identified("FIRST") });
		DirectoryTemplateProvider provider = new(_directory.FullPath);
		_ = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND);
		_ = _directory.WriteText("more_template.textextract", Identified("LATER"));

		// Act
		LibraryLookup? lookup = provider.Find(WIDGET_PLATFORM, "show more");

		// Assert
		Assert.NotNull(lookup);
		Assert.True(lookup.Succeeded);
		Assert.Equal(["FIRST"], lookup.Set!.FieldNames);
	}

	/// <summary>A new provider over the same directory reads the files again, which is how a changed collection is picked up.</summary>
	[Fact]
	public void Find_NewProviderAfterTheFilesChanged_ReadsTheChangedFiles()
	{
		// Arrange
		_ = _directory.WriteCollection(WIDGET_CATALOG, new Dictionary<string, string>());
		DirectoryTemplateProvider stale = new(_directory.FullPath);
		Assert.False(stale.Find(WIDGET_PLATFORM, WIDGET_COMMAND)!.Succeeded);
		_ = _directory.WriteText(WIDGET_TEMPLATE_NAME + ".textextract", WIDGET_TEMPLATE);

		// Act
		DirectoryTemplateProvider fresh = new(_directory.FullPath);
		LibraryLookup? lookup = fresh.Find(WIDGET_PLATFORM, WIDGET_COMMAND);

		// Assert
		Assert.NotNull(lookup);
		Assert.True(lookup.Succeeded);
	}

	/// <summary>Many threads that ask a fresh provider at the same moment all get the one set, and none fails.</summary>
	[Fact]
	public void Find_ManyThreadsOnAFreshProvider_AllGetTheSameSet()
	{
		// Arrange
		_ = _directory.WriteCollection(WIDGET_CATALOG, _widgets);
		DirectoryTemplateProvider provider = new(_directory.FullPath);

		// Act
		TemplateSet?[] sets = ConcurrentRunner.Run(16, _ => provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND)?.Set);

		// Assert
		Assert.NotNull(sets[0]);
		Assert.All(sets, set => Assert.Same(sets[0], set));
	}

	/// <summary>Many threads that read the same template by name from a fresh provider all get the one template.</summary>
	[Fact]
	public void GetTemplate_ManyThreadsOnAFreshProvider_AllGetTheSameTemplate()
	{
		// Arrange
		_ = _directory.WriteCollection(WIDGET_CATALOG, _widgets);
		DirectoryTemplateProvider provider = new(_directory.FullPath);

		// Act
		TextExtractTemplate?[] templates = ConcurrentRunner.Run(16, _ => provider.GetTemplate(WIDGET_TEMPLATE_NAME).Template);

		// Assert
		Assert.NotNull(templates[0]);
		Assert.All(templates, template => Assert.Same(templates[0], template));
	}
}
