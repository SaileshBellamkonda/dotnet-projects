// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Templates.TextExtract.Providers.PackSamples;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;

namespace GoldBull.NetTiller.Templates.TextExtract.Providers;

/// <summary>
/// Tests of the template packs in the sources of a container: where the pack providers sit in the order of the sources, that a pack is read when its format is the one of TextExtract, that the pack providers belong to the container,
/// and that a pack which is not asked about is not read.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PackTemplateSourcesTests : IDisposable
{
	private readonly TemporaryTemplateDirectory _directory = new();

	/// <summary>Deletes the temporary directory.</summary>
	public void Dispose() => _directory.Dispose();

	// The cache of a container whose drivers list every platform that the packs of these tests declare, the built-in ones and the invented ones.
	private static TemplateSourceCache NewCache() => new(static () => ListingDrivers.Registry("acme_os", "beta_os", SHARED_PLATFORM));

	private static Dictionary<string, string> TemplateOf(string name) => new() { [name] = Identified("X") };

	private static LibraryTemplateProvider ProviderAnswering(string templateName) =>
		Provider(Catalog((SHARED_PLATFORM, SHARED_COMMAND, templateName)), TemplateOf(templateName));

	private string DirectoryAnswering(string templateName) => _directory.WriteCollection(Catalog((SHARED_PLATFORM, SHARED_COMMAND, templateName)), TemplateOf(templateName));

	/// <summary>
	/// The sources are asked in this order: the directory, the providers of the host, the providers that were added, then the packs in the order they were added. Every source of the row answers the same
	/// platform and command with a template of its own, so the template of the answer says which source answered; the sources that a row leaves out let the next one answer.
	/// </summary>
	/// <param name="withDirectory">Whether the template directory is a source.</param>
	/// <param name="withProviders">Whether a provider of the host is a source.</param>
	/// <param name="withAdded">Whether a provider that was added is a source.</param>
	/// <param name="packCount">The number of packs: the first answers with <c>pack_one</c>, the second with <c>pack_two</c>.</param>
	/// <param name="expectedTemplate">The template of the source that answers.</param>
	[Theory]
	[InlineData(true, true, true, 2, "dir_t")]
	[InlineData(false, true, true, 2, "opt_t")]
	[InlineData(false, false, true, 2, "added_t")]
	[InlineData(false, false, false, 2, "pack_one")]
	[InlineData(false, false, false, 1, "pack_one")]
	public void Compose_AllSources_AskTheDirectoryTheProvidersTheAddedProvidersThenThePacks(bool withDirectory, bool withProviders, bool withAdded, int packCount, string expectedTemplate)
	{
		// Arrange
		TemplatePack[] all = [Answering("pack-one", "pack_one"), Answering("pack-two", "pack_two")];
		TemplatePack[] packs = [.. all.Take(packCount)];
		TemplateSources sources = new(
			withDirectory ? DirectoryAnswering("dir_t") : null,
			withProviders ? [ProviderAnswering("opt_t")] : [],
			TemplateOptions.Default,
			packs,
			NoChanges);
		IReadOnlyList<ITextExtractTemplateProvider> added = withAdded ? [ProviderAnswering("added_t")] : [];

		// Act
		LibraryLookup? lookup = sources.Compose(added, NewCache()).Find(SHARED_PLATFORM, SHARED_COMMAND);

		// Assert
		Assert.NotNull(lookup);
		Assert.Equal([expectedTemplate], lookup.Entry.TemplateNames);
	}

	/// <summary>The engine holds no template of its own: with no source at all the composition is a provider that finds nothing for a pair that every source of the other rows answers, does not know any template by name, and is no composite of sources.</summary>
	[Fact]
	public void Compose_NoSource_ReturnsAProviderThatHoldsNothing()
	{
		// Arrange
		TemplateSources sources = new(null, [], TemplateOptions.Default, [], NoChanges);

		// Act
		ITextExtractTemplateProvider composed = sources.Compose([], NewCache());
		LibraryLookup? lookup = composed.Find(SHARED_PLATFORM, SHARED_COMMAND);
		TemplateParseResult byName = composed.GetTemplate("pack_one");

		// Assert
		Assert.Null(lookup);
		Assert.False(byName.Succeeded);
		Assert.Equal(DiagnosticCodes.TX2014, Assert.Single(byName.Diagnostics).Code);
		Assert.IsNotType<CompositeTemplateProvider>(composed);
	}

	/// <summary>A pack with no variant in the format of TextExtract is not a source: the sources that follow it answer, and when none follows it the composition holds nothing and finds nothing.</summary>
	[Fact]
	public void Compose_PackOfAnotherFormat_IsNotASource()
	{
		// Arrange
		TemplatePack foreign = In("other-format", "foreign-pack", Source(Catalog((SHARED_PLATFORM, SHARED_COMMAND, "foreign_t")), TemplateOf("foreign_t")), [SHARED_PLATFORM]);
		TemplateSources alone = new(null, [], TemplateOptions.Default, [foreign], NoChanges);
		TemplateSources followed = new(null, [], TemplateOptions.Default, [foreign, Answering("pack-two", "pack_two")], NoChanges);

		// Act
		LibraryLookup? aloneLookup = alone.Compose([], NewCache()).Find(SHARED_PLATFORM, SHARED_COMMAND);
		LibraryLookup? followedLookup = followed.Compose([], NewCache()).Find(SHARED_PLATFORM, SHARED_COMMAND);

		// Assert
		Assert.Null(aloneLookup);
		Assert.NotNull(followedLookup);
		Assert.Equal(["pack_two"], followedLookup.Entry.TemplateNames);
	}

	/// <summary>A pack that is the only source is the source itself: a composition of one source adds no wrapper.</summary>
	[Fact]
	public void Compose_OnePackAndNothingElse_ReturnsThePackProviderItself()
	{
		// Arrange
		TemplateSources sources = new(null, [], TemplateOptions.Default, [Answering("pack-one", "pack_one")], NoChanges);

		// Act
		ITextExtractTemplateProvider composed = sources.Compose([], NewCache());

		// Assert
		_ = Assert.IsType<PackTemplateProvider>(composed);
	}

	/// <summary>The list of packs is copied when the sources are made, so a pack that is added to the list afterwards is not a source.</summary>
	[Fact]
	public void Compose_PackAddedToTheListAfterwards_IsNotASource()
	{
		// Arrange
		List<TemplatePack> packs = [Answering("pack-one", "pack_one")];
		TemplateSources sources = new(null, [], TemplateOptions.Default, packs, NoChanges);
		packs.Insert(0, Answering("pack-late", "pack_late"));

		// Act
		LibraryLookup? lookup = sources.Compose([], NewCache()).Find(SHARED_PLATFORM, SHARED_COMMAND);

		// Assert
		Assert.NotNull(lookup);
		Assert.Equal(["pack_one"], lookup.Entry.TemplateNames);
	}

	/// <summary>The pack providers belong to the container: every composition with the cache of one container shares the provider of a pack, so its catalog is read once, and a container with a cache of its own has a provider of its own.</summary>
	[Fact]
	public void Compose_TwiceWithOneCacheAndOnceWithAnother_SharesThePackProviderOnlyWithinTheContainer()
	{
		// Arrange
		CountingTemplateSource source = Source(WIDGET_CATALOG, TemplateOf(WIDGET_TEMPLATE_NAME));
		TemplateSources sources = new(null, [], TemplateOptions.Default, [Pack("pack-one", source, WIDGET_PLATFORM)], NoChanges);
		TemplateSourceCache container = NewCache();

		// Act
		ITextExtractTemplateProvider first = sources.Compose([], container);
		ITextExtractTemplateProvider second = sources.Compose([], container);
		ITextExtractTemplateProvider other = sources.Compose([], NewCache());
		_ = first.Find(WIDGET_PLATFORM, WIDGET_COMMAND);
		_ = second.Find(WIDGET_PLATFORM, WIDGET_COMMAND);
		string[] openedByTheContainer = [.. source.Opened];
		_ = other.Find(WIDGET_PLATFORM, WIDGET_COMMAND);
		string[] openedByBoth = [.. source.Opened];

		// Assert
		Assert.Same(first, second);
		Assert.NotSame(first, other);
		Assert.Equal(["index.textextract-catalog", "acme_show_widgets.textextract"], openedByTheContainer);
		Assert.Equal(["index.textextract-catalog", "acme_show_widgets.textextract", "index.textextract-catalog", "acme_show_widgets.textextract"], openedByBoth);
	}

	/// <summary>Many threads that ask the cache of a container for the provider of the same pack at once all get the one provider, in every round.</summary>
	[Fact]
	public void PackProvider_ManyThreadsOnTheSamePack_AllGetTheOneProvider()
	{
		// Arrange
		TemplatePack pack = Answering("pack-one", "pack_one");

		// Act
		PackTemplateProvider[][] rounds = [.. Enumerable.Range(0, 50).Select(_ =>
		{
			TemplateSourceCache cache = NewCache();
			return ConcurrentRunner.Run(16, _ => cache.PackProvider(pack, TemplateOptions.Default));
		})];

		// Assert
		Assert.All(rounds, providers => Assert.All(providers, provider => Assert.Same(providers[0], provider)));
	}

	/// <summary>A null pack is rejected by the cache of the pack providers, and the exception names the parameter.</summary>
	[Fact]
	public void PackProvider_NullPack_ThrowsArgumentNullException()
	{
		// Arrange
		TemplateSourceCache cache = NewCache();

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => cache.PackProvider(null!, TemplateOptions.Default));

		// Assert
		Assert.Equal("pack", exception.ParamName);
	}

	/// <summary>A catalog lookup opens the source of the pack that declares the platform and no other, so a pack that is not asked about costs no parse.</summary>
	[Fact]
	public void Find_PlatformOfTheSecondPack_NeverOpensTheFirstPack()
	{
		// Arrange
		CountingTemplateSource first = Source(Catalog(("acme_os", WIDGET_COMMAND, WIDGET_TEMPLATE_NAME)), TemplateOf(WIDGET_TEMPLATE_NAME));
		CountingTemplateSource second = Source(Catalog(("beta_os", WIDGET_COMMAND, "beta_show_widgets")), TemplateOf("beta_show_widgets"));
		TemplateSources sources = new(null, [], TemplateOptions.Default, [Pack("pack-one", first, "acme_os"), Pack("pack-two", second, "beta_os")], NoChanges);
		ITextExtractTemplateProvider composed = sources.Compose([], NewCache());

		// Act
		LibraryLookup? lookup = composed.Find("beta_os", WIDGET_COMMAND);

		// Assert
		Assert.NotNull(lookup);
		Assert.Equal(["beta_show_widgets"], lookup.Entry.TemplateNames);
		Assert.Empty(first.Opened);
		Assert.Equal(0, first.NameReads);
		Assert.Equal(["index.textextract-catalog", "beta_show_widgets.textextract"], second.Opened);
	}

	/// <summary>A template that is asked for by name is found in the pack that holds it, whatever platform that pack declares, and the packs before it are not parsed: the name is looked up in their resource names only.</summary>
	[Fact]
	public void GetTemplate_NameOfTheSecondPack_IsFoundWithoutOpeningTheFirstPack()
	{
		// Arrange
		CountingTemplateSource first = Source(Catalog(("acme_os", WIDGET_COMMAND, WIDGET_TEMPLATE_NAME)), TemplateOf(WIDGET_TEMPLATE_NAME));
		CountingTemplateSource second = Source(Catalog(("beta_os", WIDGET_COMMAND, "beta_show_widgets")), TemplateOf("beta_show_widgets"));
		TemplateSources sources = new(null, [], TemplateOptions.Default, [Pack("pack-one", first, "acme_os"), Pack("pack-two", second, "beta_os")], NoChanges);
		ITextExtractTemplateProvider composed = sources.Compose([], NewCache());

		// Act
		TemplateParseResult result = composed.GetTemplate("beta_show_widgets");

		// Assert
		Assert.True(result.Succeeded);
		Assert.Empty(first.Opened);
		Assert.Equal(["index.textextract-catalog", "beta_show_widgets.textextract"], second.Opened);
	}
}
