// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Templates.TextExtract.Providers.PackSamples;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;

namespace GoldBull.NetTiller.Templates.TextExtract.Providers;

/// <summary>
/// Tests of <see cref="PackTemplateProvider"/>: a template pack read through its source like a template directory, for the platforms that the pack declares only, with a catalog that is read and parsed once, when the first lookup
/// that the pack serves needs it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PackTemplateProviderTests
{
	private const string PACK_ID = "acme-pack";

	private static readonly Dictionary<string, string> _widgets = new() { [WIDGET_TEMPLATE_NAME] = WIDGET_TEMPLATE };

	private static PackTemplateProvider ProviderOver(CountingTemplateSource source, params IReadOnlyList<string> platforms) => new(Pack(PACK_ID, source, platforms), TemplateOptions.Default, static _ => true);

	/// <summary>A null pack is rejected, and the exception names the parameter.</summary>
	[Fact]
	public void Constructor_NullPack_ThrowsArgumentNullException()
	{
		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(static () => new PackTemplateProvider(null!, TemplateOptions.Default, static _ => true));

		// Assert
		Assert.Equal("pack", exception.ParamName);
	}

	/// <summary>Null options are rejected, and the exception names the parameter, before the pack is looked at: a pack that cannot be read does not hide the missing options.</summary>
	[Fact]
	public void Constructor_NullOptions_ThrowsArgumentNullException()
	{
		// Arrange
		TemplatePack unreadable = In("other-format", PACK_ID, Source(WIDGET_CATALOG, _widgets), [WIDGET_PLATFORM]);

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => new PackTemplateProvider(unreadable, null!, static _ => true));

		// Assert
		Assert.Equal("options", exception.ParamName);
	}

	/// <summary>A pack with no variant in the format of TextExtract cannot be read by this provider, and the exception names the parameter.</summary>
	[Fact]
	public void Constructor_PackWithoutAReadableVariant_ThrowsArgumentException()
	{
		// Arrange
		TemplatePack pack = In("other-format", PACK_ID, Source(WIDGET_CATALOG, _widgets), [WIDGET_PLATFORM]);

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => new PackTemplateProvider(pack, TemplateOptions.Default, static _ => true));

		// Assert
		Assert.Equal("pack", exception.ParamName);
	}

	/// <summary>The readable variant is the first one in the format of TextExtract, whatever the case of the format, and a pack without such a variant, or without its lists, is not readable.</summary>
	[Fact]
	public void CanRead_Packs_IsTrueOnlyForAVariantInTheFormatOfTextExtract()
	{
		// Arrange
		CountingTemplateSource source = Source(WIDGET_CATALOG, _widgets);

		// Act & Assert
		Assert.True(PackTemplateProvider.CanRead(Pack(PACK_ID, source, WIDGET_PLATFORM)));
		Assert.True(PackTemplateProvider.CanRead(In("TextExtract", PACK_ID, source, [WIDGET_PLATFORM])));
		Assert.True(PackTemplateProvider.CanRead(new TemplatePack(PACK_ID, [WIDGET_PLATFORM], [new TemplateVariant("other-format", 1, source), new TemplateVariant("textextract", 2, source)])));
		Assert.False(PackTemplateProvider.CanRead(In("other-format", PACK_ID, source, [WIDGET_PLATFORM])));
		Assert.False(PackTemplateProvider.CanRead(new TemplatePack(PACK_ID, [WIDGET_PLATFORM], [])));
		Assert.False(PackTemplateProvider.CanRead(new TemplatePack(PACK_ID, null!, [new TemplateVariant("textextract", 1, source)])));
		Assert.False(PackTemplateProvider.CanRead(new TemplatePack(PACK_ID, [WIDGET_PLATFORM], null!)));
		Assert.True(PackTemplateProvider.CanRead(new TemplatePack(PACK_ID, [WIDGET_PLATFORM], [null!, new TemplateVariant("textextract", 1, source)])));
		Assert.False(PackTemplateProvider.CanRead(new TemplatePack(PACK_ID, [WIDGET_PLATFORM], [null!])));
		Assert.False(PackTemplateProvider.CanRead(null));
	}

	/// <summary>When a pack has several variants in the format of TextExtract, the first one in the order of the pack is read and the others are never opened.</summary>
	[Fact]
	public void Find_PackWithTwoVariantsOfTextExtract_ReadsTheFirstVariantOnly()
	{
		// Arrange
		CountingTemplateSource first = Source(Catalog((WIDGET_PLATFORM, WIDGET_COMMAND, "first_one")), new Dictionary<string, string> { ["first_one"] = Identified("A") });
		CountingTemplateSource second = Source(Catalog((WIDGET_PLATFORM, WIDGET_COMMAND, "second_one")), new Dictionary<string, string> { ["second_one"] = Identified("B") });
		TemplatePack pack = new(PACK_ID, [WIDGET_PLATFORM], [new TemplateVariant("textextract", 1, first), new TemplateVariant("textextract", 2, second)]);
		PackTemplateProvider provider = new(pack, TemplateOptions.Default, static _ => true);

		// Act
		LibraryLookup? lookup = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND);

		// Assert
		Assert.NotNull(lookup);
		Assert.Equal(["first_one"], lookup.Entry.TemplateNames);
		Assert.Empty(second.Opened);
	}

	/// <summary>A variant in another format that comes first is passed over: the first variant in the format of TextExtract is read.</summary>
	[Fact]
	public void Find_PackWhoseFirstVariantIsOfAnotherFormat_ReadsTheFirstVariantOfTextExtract()
	{
		// Arrange
		CountingTemplateSource foreign = Source(Catalog((WIDGET_PLATFORM, WIDGET_COMMAND, "foreign_one")), new Dictionary<string, string> { ["foreign_one"] = Identified("A") });
		CountingTemplateSource readable = Source(Catalog((WIDGET_PLATFORM, WIDGET_COMMAND, "readable_one")), new Dictionary<string, string> { ["readable_one"] = Identified("B") });
		TemplatePack pack = new(PACK_ID, [WIDGET_PLATFORM], [new TemplateVariant("other-format", 1, foreign), new TemplateVariant("textextract", 1, readable)]);
		PackTemplateProvider provider = new(pack, TemplateOptions.Default, static _ => true);

		// Act
		LibraryLookup? lookup = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND);

		// Assert
		Assert.NotNull(lookup);
		Assert.Equal(["readable_one"], lookup.Entry.TemplateNames);
		Assert.Empty(foreign.Opened);
	}

	/// <summary>The names of the resources are bare names at the root of the source: a source whose resources sit under a prefix has no catalog for the pack, which is a failure that names the pack.</summary>
	[Fact]
	public void Find_SourceWithPrefixedResourceNames_HasNoCatalogForThePack()
	{
		// Arrange
		CountingTemplateSource source = new(new Dictionary<string, string>
		{
			["textextract/index.textextract-catalog"] = WIDGET_CATALOG,
			["textextract/acme_show_widgets.textextract"] = WIDGET_TEMPLATE,
		});
		PackTemplateProvider provider = ProviderOver(source, WIDGET_PLATFORM);

		// Act
		TemplateCatalogException exception = Assert.Throws<TemplateCatalogException>(() => provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND));

		// Assert
		Assert.Equal("The template catalog of the template pack acme-pack is missing.", exception.Message);
		Assert.Empty(source.Opened);
	}

	/// <summary>A null platform is rejected, and the exception names the parameter.</summary>
	[Fact]
	public void Find_NullPlatform_ThrowsArgumentNullException()
	{
		// Arrange
		PackTemplateProvider provider = ProviderOver(Source(WIDGET_CATALOG, _widgets), WIDGET_PLATFORM);

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => provider.Find(null!, WIDGET_COMMAND));

		// Assert
		Assert.Equal("platform", exception.ParamName);
	}

	/// <summary>A null command is rejected, and the exception names the parameter, also for a platform that the pack does not declare.</summary>
	[Fact]
	public void Find_NullCommand_ThrowsArgumentNullException()
	{
		// Arrange
		PackTemplateProvider provider = ProviderOver(Source(WIDGET_CATALOG, _widgets), WIDGET_PLATFORM);

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => provider.Find("undeclared_os", null!));

		// Assert
		Assert.Equal("command", exception.ParamName);
	}

	/// <summary>A null template name is rejected, and the exception names the parameter.</summary>
	[Fact]
	public void GetTemplate_NullName_ThrowsArgumentNullException()
	{
		// Arrange
		PackTemplateProvider provider = ProviderOver(Source(WIDGET_CATALOG, _widgets), WIDGET_PLATFORM);

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => provider.GetTemplate(null!));

		// Assert
		Assert.Equal("name", exception.ParamName);
	}

	/// <summary>A pair of a platform that the pack declares and a command that its catalog covers gives a succeeded lookup whose set reads device output into records, as the single catalog of a directory does.</summary>
	[Fact]
	public void Find_PairOfAnEntryOfADeclaredPlatform_ReturnsASetThatExtractsTheRecords()
	{
		// Arrange
		PackTemplateProvider provider = ProviderOver(Source(WIDGET_CATALOG, _widgets), WIDGET_PLATFORM);

		// Act
		LibraryLookup? lookup = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND);

		// Assert
		Assert.NotNull(lookup);
		Assert.True(lookup.Succeeded);
		Assert.Equal(["acme_show_widgets"], lookup.Entry.TemplateNames);
		ExtractResult result = lookup.Set!.Extract(Lf(WIDGET_OUTPUT), cancellationToken: TestContext.Current.CancellationToken);
		Assert.Equal(2, result.Records.Count);
		Assert.Equal("beta", result.Records[1]["NAME"].Text);
	}

	/// <summary>A platform that the pack does not declare gets no answer and does not touch the source, even when an entry of the catalog would match it, so a pack that nobody asked about costs nothing; the declared platform is still answered.</summary>
	[Fact]
	public void Find_PlatformTheCatalogMatchesButThePackDoesNotDeclare_ReturnsNullAndOpensNothing()
	{
		// Arrange
		CountingTemplateSource source = Source(Catalog(("acme_.*", WIDGET_COMMAND, WIDGET_TEMPLATE_NAME)), _widgets);
		PackTemplateProvider provider = ProviderOver(source, "acme_one");

		// Act
		LibraryLookup? undeclared = provider.Find("acme_two", WIDGET_COMMAND);

		// Assert
		Assert.Null(undeclared);
		Assert.Empty(source.Opened);
		Assert.Equal(0, source.NameReads);
		Assert.NotNull(provider.Find("acme_one", WIDGET_COMMAND));
	}

	/// <summary>A null predicate is rejected, and the exception names the parameter.</summary>
	[Fact]
	public void Constructor_NullPredicate_ThrowsArgumentNullException()
	{
		// Arrange
		TemplatePack pack = Pack(PACK_ID, Source(WIDGET_CATALOG, _widgets), WIDGET_PLATFORM);

		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(() => new PackTemplateProvider(pack, TemplateOptions.Default, null!));

		// Assert
		Assert.Equal("isListed", exception.ParamName);
	}

	/// <summary>A platform that the pack declares but that no registered device type lists gets no answer and does not touch the source; the predicate is asked with the platform as it was asked for.</summary>
	[Fact]
	public void Find_DeclaredPlatformThePredicateRefuses_ReturnsNullAndOpensNothing()
	{
		// Arrange
		CountingTemplateSource source = Source(WIDGET_CATALOG, _widgets);
		List<string> asked = [];
		PackTemplateProvider provider = new(Pack(PACK_ID, source, WIDGET_PLATFORM), TemplateOptions.Default, platform =>
		{
			asked.Add(platform);
			return false;
		});

		// Act
		LibraryLookup? lookup = provider.Find("ACME_OS", WIDGET_COMMAND);

		// Assert
		Assert.Null(lookup);
		Assert.Equal(["ACME_OS"], asked);
		Assert.Empty(source.Opened);
		Assert.Equal(0, source.NameReads);
	}

	/// <summary>A platform that the pack does not declare is answered without asking whether a device type lists it, so a pack that nobody asks about never reaches for the drivers.</summary>
	[Fact]
	public void Find_PlatformThePackDoesNotDeclare_DoesNotAskThePredicate()
	{
		// Arrange
		int asked = 0;
		PackTemplateProvider provider = new(Pack(PACK_ID, Source(WIDGET_CATALOG, _widgets), WIDGET_PLATFORM), TemplateOptions.Default, _ =>
		{
			asked++;
			return true;
		});

		// Act
		LibraryLookup? lookup = provider.Find("beta_os", WIDGET_COMMAND);

		// Assert
		Assert.Null(lookup);
		Assert.Equal(0, asked);
	}

	/// <summary>The predicate is asked at every lookup and its answer is not remembered: a platform that stops being listed stops being served, although the catalog of the pack is parsed and kept.</summary>
	[Fact]
	public void Find_PredicateThatChangesItsAnswer_IsFollowedByTheNextLookup()
	{
		// Arrange
		bool listed = true;
		PackTemplateProvider provider = new(Pack(PACK_ID, Source(WIDGET_CATALOG, _widgets), WIDGET_PLATFORM), TemplateOptions.Default, _ => listed);

		// Act
		LibraryLookup? first = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND);
		listed = false;
		LibraryLookup? second = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND);
		listed = true;
		LibraryLookup? third = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND);

		// Assert
		Assert.NotNull(first);
		Assert.Null(second);
		Assert.NotNull(third);
	}

	/// <summary>A template that is asked for by name is answered whatever the predicate says, and the predicate is not asked: the filter applies to the lookups by platform and command only.</summary>
	[Fact]
	public void GetTemplate_NameTheSourceHolds_IsAnsweredAndTheRefusingPredicateIsNotAsked()
	{
		// Arrange
		int asked = 0;
		PackTemplateProvider provider = new(Pack(PACK_ID, Source(WIDGET_CATALOG, _widgets), WIDGET_PLATFORM), TemplateOptions.Default, _ =>
		{
			asked++;
			return false;
		});

		// Act
		TemplateParseResult result = provider.GetTemplate(WIDGET_TEMPLATE_NAME);

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(0, asked);
	}

	/// <summary>A pack that declares several platforms serves each of them, whichever position it has in the list, and still no other.</summary>
	[Fact]
	public void Find_PackDeclaringThreePlatforms_ServesTheSecondAndTheThirdAndNoOther()
	{
		// Arrange
		CountingTemplateSource source = Source(Catalog((".*", WIDGET_COMMAND, WIDGET_TEMPLATE_NAME)), _widgets);
		PackTemplateProvider provider = ProviderOver(source, "acme_one", "acme_two", "acme_three");

		// Act
		LibraryLookup? second = provider.Find("acme_two", WIDGET_COMMAND);
		LibraryLookup? third = provider.Find("acme_three", WIDGET_COMMAND);
		LibraryLookup? undeclared = provider.Find("acme_four", WIDGET_COMMAND);

		// Assert
		Assert.NotNull(second);
		Assert.NotNull(third);
		Assert.Null(undeclared);
	}

	/// <summary>The platforms of a pack are copied when the provider is made: a platform that the host adds to its list afterwards is not served.</summary>
	[Fact]
	public void Find_PlatformAddedToTheListOfThePackAfterwards_IsNotServed()
	{
		// Arrange
		List<string> platforms = ["acme_one"];
		TemplatePack pack = new(PACK_ID, platforms, [new TemplateVariant("textextract", 1, Source(Catalog((".*", WIDGET_COMMAND, WIDGET_TEMPLATE_NAME)), _widgets))]);
		PackTemplateProvider provider = new(pack, TemplateOptions.Default, static _ => true);
		platforms.Add("acme_two");

		// Act
		LibraryLookup? declared = provider.Find("acme_one", WIDGET_COMMAND);
		LibraryLookup? added = provider.Find("acme_two", WIDGET_COMMAND);

		// Assert
		Assert.NotNull(declared);
		Assert.Null(added);
	}

	/// <summary>The platform is compared with the declared platforms ignoring case, as the registration and the router compare them.</summary>
	[Fact]
	public void Find_DeclaredPlatformInAnotherCase_IsServed()
	{
		// Arrange
		PackTemplateProvider provider = ProviderOver(Source(WIDGET_CATALOG, _widgets), "ACME_OS");

		// Act
		LibraryLookup? lookup = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND);

		// Assert
		Assert.NotNull(lookup);
		Assert.True(lookup.Succeeded);
	}

	/// <summary>A command that no entry of the catalog covers gives null, so the next source is asked.</summary>
	[Fact]
	public void Find_CommandNoEntryCovers_ReturnsNull()
	{
		// Arrange
		PackTemplateProvider provider = ProviderOver(Source(WIDGET_CATALOG, _widgets), WIDGET_PLATFORM);

		// Act
		LibraryLookup? lookup = provider.Find(WIDGET_PLATFORM, "show nothing");

		// Assert
		Assert.Null(lookup);
	}

	/// <summary>When several entries of the catalog cover one pair, the first entry in the catalog decides.</summary>
	[Fact]
	public void Find_TwoEntriesForOnePair_ReturnsTheFirstEntryOfTheCatalog()
	{
		// Arrange
		Dictionary<string, string> templates = new() { ["first_one"] = Identified("A"), ["second_one"] = Identified("B") };
		CountingTemplateSource source = Source(Catalog((WIDGET_PLATFORM, WIDGET_COMMAND, "first_one"), (WIDGET_PLATFORM, WIDGET_COMMAND, "second_one")), templates);
		PackTemplateProvider provider = ProviderOver(source, WIDGET_PLATFORM);

		// Act
		LibraryLookup? lookup = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND);

		// Assert
		Assert.NotNull(lookup);
		Assert.Equal(["first_one"], lookup.Entry.TemplateNames);
	}

	/// <summary>The catalog and each template of an entry are read once, on the first lookup that the pack serves, and every later lookup answers from what was built.</summary>
	[Fact]
	public void Find_CalledTwice_ReadsTheCatalogAndTheTemplatesOnce()
	{
		// Arrange
		CountingTemplateSource source = Source(WIDGET_CATALOG, _widgets);
		PackTemplateProvider provider = ProviderOver(source, WIDGET_PLATFORM);

		// Act
		LibraryLookup? first = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND);
		LibraryLookup? second = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND);

		// Assert
		Assert.Same(first, second);
		Assert.Equal(["index.textextract-catalog", "acme_show_widgets.textextract"], source.Opened);
		Assert.Equal(1, source.NameReads);
	}

	/// <summary>Many threads that ask a fresh provider at once all get the one lookup, and the catalog is read once (a template may be read by several threads, because the engine reads templates without a lock and keeps the first result).</summary>
	[Fact]
	public void Find_ManyThreadsOnAFreshProvider_AllGetTheSameLookupAndTheCatalogIsReadOnce()
	{
		// Arrange
		CountingTemplateSource source = Source(WIDGET_CATALOG, _widgets);
		PackTemplateProvider provider = ProviderOver(source, WIDGET_PLATFORM);

		// Act
		LibraryLookup?[] lookups = ConcurrentRunner.Run(16, _ => provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND));

		// Assert
		Assert.NotNull(lookups[0]);
		Assert.All(lookups, lookup => Assert.Same(lookups[0], lookup));
		Assert.Equal(1, source.Opened.Count(static name => name == "index.textextract-catalog"));
	}

	/// <summary>A failure to read the names of the source is not kept: the lookup after it works, as it does for a catalog that could not be read.</summary>
	[Fact]
	public void Find_SourceWhoseNamesFailOnce_AnswersOnTheNextLookup()
	{
		// Arrange
		CountingTemplateSource source = Source(WIDGET_CATALOG, _widgets);
		PackTemplateProvider provider = ProviderOver(source, WIDGET_PLATFORM);
		source.FailNextNameRead();

		// Act
		IOException failure = Assert.Throws<IOException>(() => provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND));
		LibraryLookup? lookup = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND);

		// Assert
		Assert.Equal("The names of the source cannot be read.", failure.Message);
		Assert.NotNull(lookup);
		Assert.True(lookup.Succeeded);
	}

	/// <summary>A catalog with errors is a failure that names the pack and lists the diagnostic codes, and it is not kept: the next lookup reads the catalog again.</summary>
	[Fact]
	public void Find_CatalogWithErrors_ThrowsAndNamesThePackAndReadsAgainOnTheNextLookup()
	{
		// Arrange
		CountingTemplateSource source = Source(BROKEN_CATALOG, _widgets);
		PackTemplateProvider provider = ProviderOver(source, WIDGET_PLATFORM);

		// Act
		TemplateCatalogException first = Assert.Throws<TemplateCatalogException>(() => provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND));
		_ = Assert.Throws<TemplateCatalogException>(() => provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND));

		// Assert
		Assert.Equal("The template catalog of the template pack acme-pack has errors: TX2010 CatalogMissingHeader at 1:1.", first.Message);
		Assert.DoesNotContain("show widgets", first.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("acme_os", first.Message, StringComparison.Ordinal);
		Assert.Equal(["index.textextract-catalog", "index.textextract-catalog"], source.Opened);
	}

	/// <summary>A pack whose source holds no catalog is a failure that names the pack, when it is asked about a platform that it declares.</summary>
	[Fact]
	public void Find_SourceWithoutACatalog_ThrowsAndNamesThePack()
	{
		// Arrange
		CountingTemplateSource source = new(new Dictionary<string, string> { [WIDGET_TEMPLATE_NAME + ".textextract"] = WIDGET_TEMPLATE });
		PackTemplateProvider provider = ProviderOver(source, WIDGET_PLATFORM);

		// Act
		TemplateCatalogException exception = Assert.Throws<TemplateCatalogException>(() => provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND));

		// Assert
		Assert.Equal("The template catalog of the template pack acme-pack is missing.", exception.Message);
		Assert.Empty(source.Opened);
	}

	/// <summary>An entry of the catalog that names a template which the source lacks gives a failed lookup, as it does for a directory, and not an exception: the source is asked only for the resources that it holds.</summary>
	[Fact]
	public void Find_EntryNamingATemplateTheSourceLacks_ReturnsAFailedLookup()
	{
		// Arrange
		CountingTemplateSource source = Source(Catalog((WIDGET_PLATFORM, WIDGET_COMMAND, "absent_one")), new Dictionary<string, string>());
		PackTemplateProvider provider = ProviderOver(source, WIDGET_PLATFORM);

		// Act
		LibraryLookup? lookup = provider.Find(WIDGET_PLATFORM, WIDGET_COMMAND);

		// Assert
		Assert.NotNull(lookup);
		Assert.False(lookup.Succeeded);
		Assert.Equal(["index.textextract-catalog"], source.Opened);
	}

	/// <summary>A template that the source holds is read by name and parsed, whatever platform the pack declares, because a name has no platform.</summary>
	[Fact]
	public void GetTemplate_NameTheSourceHolds_ReturnsTheParsedTemplate()
	{
		// Arrange
		PackTemplateProvider provider = ProviderOver(Source(WIDGET_CATALOG, _widgets), "some_other_os");

		// Act
		TemplateParseResult result = provider.GetTemplate(WIDGET_TEMPLATE_NAME);

		// Assert
		Assert.True(result.Succeeded);
	}

	/// <summary>A template that the source does not hold is not known to the pack, with the result that lets the next source be asked, and the pack does not open its source for it: asking for a name never reads the catalog of a pack that lacks it, the names of the source are read once, and a name that differs only by case is a different name.</summary>
	[Theory]
	[InlineData("no_such_template")]
	[InlineData("../outside")]
	[InlineData("ACME_SHOW_WIDGETS")]
	public void GetTemplate_NameTheSourceDoesNotHold_IsNotKnownAndOpensNothing(string name)
	{
		// Arrange
		CountingTemplateSource source = Source(WIDGET_CATALOG, _widgets);
		PackTemplateProvider provider = ProviderOver(source, WIDGET_PLATFORM);

		// Act
		TemplateParseResult result = provider.GetTemplate(name);
		TemplateParseResult again = provider.GetTemplate(name);

		// Assert
		Assert.True(TemplateResultRules.IsNotKnown(result));
		Assert.True(TemplateResultRules.IsNotKnown(again));
		Assert.Empty(source.Opened);
		Assert.Equal(1, source.NameReads);
	}

	/// <summary>A template of the source that has errors is a failed result that is not the not-known result, so that the pack decides and a later source is not asked.</summary>
	[Fact]
	public void GetTemplate_BrokenTemplateOfTheSource_IsAFailureThatIsKnown()
	{
		// Arrange
		Dictionary<string, string> templates = new() { ["broken_one"] = BROKEN_TEMPLATE };
		PackTemplateProvider provider = ProviderOver(Source(Catalog((WIDGET_PLATFORM, WIDGET_COMMAND, "broken_one")), templates), WIDGET_PLATFORM);

		// Act
		TemplateParseResult result = provider.GetTemplate("broken_one");

		// Assert
		Assert.False(result.Succeeded);
		Assert.False(TemplateResultRules.IsNotKnown(result));
		Assert.All(result.Diagnostics, diagnostic => Assert.DoesNotContain("\\S+", diagnostic.Message, StringComparison.Ordinal));
	}

	/// <summary>
	/// A template that the source holds is read through the library of the pack, which is built from the catalog, so a pack whose catalog is missing fails the lookup of a template it holds although the template needs no catalog: this is the
	/// behaviour of the directory provider, which builds its library the same way, and the failure names the pack.
	/// </summary>
	[Fact]
	public void GetTemplate_NameTheSourceHoldsButNoCatalog_ThrowsLikeADirectoryAndNamesThePack()
	{
		// Arrange
		CountingTemplateSource source = new(new Dictionary<string, string> { [WIDGET_TEMPLATE_NAME + ".textextract"] = WIDGET_TEMPLATE });
		PackTemplateProvider provider = ProviderOver(source, WIDGET_PLATFORM);

		// Act
		TemplateCatalogException exception = Assert.Throws<TemplateCatalogException>(() => provider.GetTemplate(WIDGET_TEMPLATE_NAME));

		// Assert
		Assert.Equal("The template catalog of the template pack acme-pack is missing.", exception.Message);
		Assert.Empty(source.Opened);
	}
}
