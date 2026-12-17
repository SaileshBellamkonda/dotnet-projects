// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Templates.TextExtract.Providers.PackSamples;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;

namespace GoldBull.NetTiller.Templates.TextExtract.Providers;

public sealed partial class PackTemplateProviderTests
{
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
