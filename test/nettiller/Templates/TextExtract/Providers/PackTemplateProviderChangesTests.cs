// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Templates.TextExtract.Providers.PackSamples;
using static GoldBull.NetTiller.Templates.TextExtract.Providers.SampleTemplates;

namespace GoldBull.NetTiller.Templates.TextExtract.Providers;

/// <summary>
/// Tests of the single-template changes that a template pack carries: <see cref="PackChanges"/> as a value, and <see cref="PackTemplateProvider"/> reading the new content of an updated template, never opening a removed template, not serving
/// a row that lists one, and answering a removed name by name as a name it does not know.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PackTemplateProviderChangesTests
{
	private const string PLATFORM = "acme_os";
	private const string FIRST_COMMAND = "show one";
	private const string SECOND_COMMAND = "show two";
	private const string FIRST = "show_one";
	private const string SECOND = "show_two";

	private static PackChanges Changes(params IReadOnlyList<(string Name, string? Content)> entries) => new(entries.ToDictionary(static entry => entry.Name, static entry => entry.Content, StringComparer.Ordinal));

	private static PackTemplateProvider ProviderOver(CountingTemplateSource source, PackChanges changes, Func<string, bool>? isListed = null, params IReadOnlyList<string> platforms) =>
		new(Pack("acme-pack", source, platforms.Count == 0 ? [PLATFORM] : platforms), TemplateOptions.Default, isListed ?? (static _ => true), changes);

	// A pack whose catalog has two rows, one command each, over two templates.
	private static CountingTemplateSource TwoRows() =>
		Source(Catalog((PLATFORM, FIRST_COMMAND, FIRST), (PLATFORM, SECOND_COMMAND, SECOND)), new Dictionary<string, string> { [FIRST] = Identified("first"), [SECOND] = Identified("second") });

	private static string LabelOf(LibraryLookup? lookup)
	{
		Assert.NotNull(lookup);
		Assert.True(lookup.Succeeded);
		return Assert.Single(lookup.Set.FieldNames);
	}

	/// <summary>Verifies the value of the changes: the last content of a name, a removal as a name with no content, a name that was not changed, and the check that a removal exists at all.</summary>
	[Fact]
	public void PackChanges_AnswerByTheNameOfTheTemplate_ComparedAsItIsWritten()
	{
		// Arrange
		PackChanges changes = Changes((FIRST, "new text"), (SECOND, null));

		// Act & Assert
		Assert.True(changes.HasRemovals);
		Assert.True(changes.TryGetContent(FIRST, out string? content));
		Assert.Equal("new text", content);
		Assert.False(changes.IsRemoved(FIRST));
		Assert.True(changes.IsRemoved(SECOND));
		Assert.False(changes.TryGetContent(SECOND, out string? removed));
		Assert.Null(removed);
		Assert.False(changes.IsRemoved("SHOW_TWO"));
		Assert.False(changes.TryGetContent("SHOW_ONE", out _));
		Assert.True(changes.RemovesAny([FIRST, SECOND]));
		Assert.False(changes.RemovesAny([FIRST, "other"]));
		Assert.False(changes.RemovesAny([]));
	}

	/// <summary>Verifies that a set of changes with no removal says so, and that the empty set holds no change at all.</summary>
	[Fact]
	public void PackChanges_WithoutARemoval_HaveNoRemovals_AndNoneHoldsNothing()
	{
		// Arrange
		PackChanges updates = Changes((FIRST, "new text"));

		// Act & Assert
		Assert.False(updates.HasRemovals);
		Assert.False(updates.RemovesAny([FIRST]));
		Assert.False(PackChanges.None.HasRemovals);
		Assert.False(PackChanges.None.IsRemoved(FIRST));
		Assert.False(PackChanges.None.TryGetContent(FIRST, out _));
	}

	/// <summary>Verifies that the changes are a copy: a change of the dictionary that they were made from does not reach them.</summary>
	[Fact]
	public void PackChanges_AreACopyOfTheEntriesTheyWereMadeFrom()
	{
		// Arrange
		Dictionary<string, string?> entries = new(StringComparer.Ordinal) { [FIRST] = "new text" };
		PackChanges changes = new(entries);

		// Act
		entries[FIRST] = null;
		entries[SECOND] = "other text";

		// Assert
		Assert.False(changes.IsRemoved(FIRST));
		Assert.True(changes.TryGetContent(FIRST, out string? content));
		Assert.Equal("new text", content);
		Assert.False(changes.TryGetContent(SECOND, out _));
	}

	/// <summary>Verifies that the changes refuse missing arguments, and name the parameter.</summary>
	[Fact]
	public void PackChanges_WithAMissingArgument_Throw()
	{
		// Arrange
		PackChanges changes = Changes((FIRST, null));

		// Act & Assert
		Assert.Equal("changes", Assert.Throws<ArgumentNullException>(static () => new PackChanges(null!)).ParamName);
		Assert.Equal("name", Assert.Throws<ArgumentNullException>(() => changes.IsRemoved(null!)).ParamName);
		Assert.Equal("name", Assert.Throws<ArgumentNullException>(() => changes.TryGetContent(null!, out _)).ParamName);
		Assert.Equal("names", Assert.Throws<ArgumentNullException>(() => changes.RemovesAny(null!)).ParamName);
	}

	/// <summary>Verifies that an updated template is read from the new content and not from the file, for every row that lists it, and that the catalog and the other template are read as before.</summary>
	[Fact]
	public void Find_AfterAnUpdate_ReadsTheNewContentInsteadOfTheFile()
	{
		// Arrange
		CountingTemplateSource source = TwoRows();
		PackTemplateProvider provider = ProviderOver(source, Changes((FIRST, Identified("updated"))));

		// Act
		LibraryLookup? updated = provider.Find(PLATFORM, FIRST_COMMAND);
		LibraryLookup? untouched = provider.Find(PLATFORM, SECOND_COMMAND);

		// Assert
		Assert.Equal("updated", LabelOf(updated));
		Assert.Equal("second", LabelOf(untouched));
		Assert.Equal(["index.textextract-catalog", "show_two.textextract"], source.Opened);
	}

	/// <summary>Verifies that one update reaches every row that lists the template: two commands that share a template both answer with the new content.</summary>
	[Fact]
	public void Find_AfterAnUpdate_EveryRowThatListsTheTemplateAnswersWithTheNewContent()
	{
		// Arrange
		CountingTemplateSource source = Source(Catalog((PLATFORM, FIRST_COMMAND, FIRST), (PLATFORM, SECOND_COMMAND, FIRST)), new Dictionary<string, string> { [FIRST] = Identified("first") });
		PackTemplateProvider provider = ProviderOver(source, Changes((FIRST, Identified("updated"))));

		// Act & Assert
		Assert.Equal("updated", LabelOf(provider.Find(PLATFORM, FIRST_COMMAND)));
		Assert.Equal("updated", LabelOf(provider.Find(PLATFORM, SECOND_COMMAND)));
	}

	/// <summary>Verifies that an update never introduces a name: a row that lists a template that the source lacks stays a failed lookup, whatever content was given for the name.</summary>
	[Fact]
	public void Find_AfterAnUpdateOfANameTheSourceLacks_TheRowStaysAFailedLookup()
	{
		// Arrange
		CountingTemplateSource source = Source(Catalog((PLATFORM, FIRST_COMMAND, "ghost_t")), new Dictionary<string, string>());
		PackTemplateProvider provider = ProviderOver(source, Changes(("ghost_t", Identified("updated"))));

		// Act
		LibraryLookup? lookup = provider.Find(PLATFORM, FIRST_COMMAND);

		// Assert
		Assert.NotNull(lookup);
		Assert.False(lookup.Succeeded);
	}

	/// <summary>Verifies that a row that lists a removed template is not served, with no template opened: the answer is that the pack has no row, which lets the next source be asked.</summary>
	[Fact]
	public void Find_RowThatListsARemovedTemplate_IsNotServed_AndNothingIsOpenedForIt()
	{
		// Arrange
		CountingTemplateSource source = TwoRows();
		PackTemplateProvider provider = ProviderOver(source, Changes((FIRST, null)));

		// Act
		LibraryLookup? removed = provider.Find(PLATFORM, FIRST_COMMAND);

		// Assert
		Assert.Null(removed);
		Assert.Equal(["index.textextract-catalog"], source.Opened);
	}

	/// <summary>Verifies that the rows that do not list a removed template are served as before, and that the removed one stays unserved.</summary>
	[Fact]
	public void Find_AfterARemoval_TheOtherRowsAreStillServed()
	{
		// Arrange
		PackTemplateProvider provider = ProviderOver(TwoRows(), Changes((FIRST, null)));

		// Act
		LibraryLookup? other = provider.Find(PLATFORM, SECOND_COMMAND);

		// Assert
		Assert.Equal("second", LabelOf(other));
		Assert.Null(provider.Find(PLATFORM, FIRST_COMMAND));
	}

	/// <summary>Verifies that a row that lists a removed template together with another one is not served in part, and that neither template is opened.</summary>
	[Fact]
	public void Find_RowWithTwoTemplatesOfWhichOneIsRemoved_IsNotServedAtAll()
	{
		// Arrange
		CountingTemplateSource source = Source(
			"catalog 1\nentry `acme_os` `show one` uses show_one, show_two\n",
			new Dictionary<string, string> { [FIRST] = Identified("first"), [SECOND] = Identified("second") });
		PackTemplateProvider provider = ProviderOver(source, Changes((SECOND, null)));

		// Act
		LibraryLookup? lookup = provider.Find(PLATFORM, FIRST_COMMAND);

		// Assert
		Assert.Null(lookup);
		Assert.Equal(["index.textextract-catalog"], source.Opened);
	}

	/// <summary>Verifies that the rows after the row of a removed template are not tried for the same platform and command, because a lookup answers with the first row that matches, and that the row is hidden whole.</summary>
	[Fact]
	public void Find_RowsAfterTheRowOfARemovedTemplate_AreNotTried()
	{
		// Arrange
		CountingTemplateSource source = Source(Catalog((PLATFORM, FIRST_COMMAND, FIRST), (PLATFORM, FIRST_COMMAND, SECOND)), new Dictionary<string, string> { [FIRST] = Identified("first"), [SECOND] = Identified("second") });
		PackTemplateProvider provider = ProviderOver(source, Changes((FIRST, null)));

		// Act
		LibraryLookup? lookup = provider.Find(PLATFORM, FIRST_COMMAND);

		// Assert
		Assert.Null(lookup);
		Assert.Equal(["index.textextract-catalog"], source.Opened);
	}

	/// <summary>Verifies that a pack that is not served for a platform stays unserved whatever its changes are, and its source is not touched: the changes stand behind the reachability of the platform.</summary>
	/// <param name="remove">Whether the change is a removal; otherwise it is an update.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Find_ForAPlatformNoDriverLists_IsNotServedWhateverTheChangesAre(bool remove)
	{
		// Arrange
		CountingTemplateSource source = TwoRows();
		PackTemplateProvider provider = ProviderOver(source, Changes((FIRST, remove ? null : Identified("updated"))), static _ => false);

		// Act
		LibraryLookup? lookup = provider.Find(PLATFORM, FIRST_COMMAND);

		// Assert
		Assert.Null(lookup);
		Assert.Empty(source.Opened);
		Assert.Equal(0, source.NameReads);
	}

	/// <summary>Verifies that a template that is asked for by name and was removed is not known: the result a source gives for a name it lacks, with nothing opened, so the next source answers.</summary>
	[Fact]
	public void GetTemplate_OfARemovedName_IsNotKnown_AndNothingIsOpened()
	{
		// Arrange
		CountingTemplateSource source = TwoRows();
		PackTemplateProvider provider = ProviderOver(source, Changes((FIRST, null)));

		// Act
		TemplateParseResult removed = provider.GetTemplate(FIRST);
		TemplateParseResult kept = provider.GetTemplate(SECOND);

		// Assert
		Assert.True(TemplateResultRules.IsNotKnown(removed));
		Assert.True(kept.Succeeded);
		Assert.Equal(["index.textextract-catalog", "show_two.textextract"], source.Opened);
	}

	/// <summary>Verifies that a template that is asked for by name and was updated is read from the new content, and that the file is not opened.</summary>
	[Fact]
	public void GetTemplate_OfAnUpdatedName_ReadsTheNewContentInsteadOfTheFile()
	{
		// Arrange
		CountingTemplateSource source = TwoRows();
		PackTemplateProvider provider = ProviderOver(source, Changes((FIRST, Identified("updated"))));

		// Act
		TemplateParseResult result = provider.GetTemplate(FIRST);

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(["updated"], result.Template.FieldNames);
		Assert.DoesNotContain("show_one.textextract", source.Opened);
	}

	/// <summary>Verifies that an update of a name the source lacks is not known by name either: a change never introduces a name.</summary>
	[Fact]
	public void GetTemplate_OfAnUpdatedNameTheSourceLacks_IsNotKnown()
	{
		// Arrange
		PackTemplateProvider provider = ProviderOver(TwoRows(), Changes(("ghost_t", Identified("updated"))));

		// Act
		TemplateParseResult result = provider.GetTemplate("ghost_t");

		// Assert
		Assert.True(TemplateResultRules.IsNotKnown(result));
	}

	/// <summary>Verifies that an update does not change who answers by name: a template of a pack whose catalog is missing still fails with the exception that names the pack, because the catalog is part of the pack.</summary>
	[Fact]
	public void GetTemplate_OfAnUpdatedNameOfAPackWithoutACatalog_StillFailsWithTheCatalogException()
	{
		// Arrange
		CountingTemplateSource source = new(new Dictionary<string, string> { ["show_one.textextract"] = Identified("first") });
		PackTemplateProvider provider = ProviderOver(source, Changes((FIRST, Identified("updated"))));

		// Act
		TemplateCatalogException exception = Assert.Throws<TemplateCatalogException>(() => provider.GetTemplate(FIRST));

		// Assert
		Assert.Equal("The template catalog of the template pack acme-pack is missing.", exception.Message);
	}

	/// <summary>Verifies that a provider without changes asks the catalog for nothing more than the library does: the lookup of a pack that made no removal is the lookup of the library.</summary>
	[Fact]
	public void Find_WithoutChanges_IsTheLookupOfTheCatalogOfThePack()
	{
		// Arrange
		PackTemplateProvider withNone = ProviderOver(TwoRows(), PackChanges.None);
		PackTemplateProvider withUpdateOnly = ProviderOver(TwoRows(), Changes((SECOND, Identified("updated"))));

		// Act & Assert
		Assert.Equal("first", LabelOf(withNone.Find(PLATFORM, FIRST_COMMAND)));
		Assert.Equal("first", LabelOf(withUpdateOnly.Find(PLATFORM, FIRST_COMMAND)));
		Assert.Equal("updated", LabelOf(withUpdateOnly.Find(PLATFORM, SECOND_COMMAND)));
		Assert.Null(withNone.Find(PLATFORM, "show three"));
	}

	/// <summary>Verifies that the cache of a container keeps one provider for a pack and one set of changes, and another provider for the same pack with another set of changes.</summary>
	[Fact]
	public void PackProvider_ForTheSamePackAndTheSameChanges_IsTheOneProvider_AndForOtherChanges_Another()
	{
		// Arrange
		TemplateSourceCache cache = new(static () => ListingDrivers.Registry(PLATFORM));
		TemplatePack pack = Pack("acme-pack", TwoRows(), PLATFORM);
		PackChanges removal = Changes((FIRST, null));

		// Act
		PackTemplateProvider none = cache.PackProvider(pack, TemplateOptions.Default);
		PackTemplateProvider noneAgain = cache.PackProvider(pack, TemplateOptions.Default, PackChanges.None);
		PackTemplateProvider removing = cache.PackProvider(pack, TemplateOptions.Default, removal);
		PackTemplateProvider removingAgain = cache.PackProvider(pack, TemplateOptions.Default, removal);
		PackTemplateProvider equalChanges = cache.PackProvider(pack, TemplateOptions.Default, Changes((FIRST, null)));
		PackTemplateProvider sameByName = cache.PackProvider(pack, TemplateOptions.Default, removal, removal);
		PackTemplateProvider otherByName = cache.PackProvider(pack, TemplateOptions.Default, removal, Changes((SECOND, null)));

		// Assert
		Assert.Same(none, noneAgain);
		Assert.Same(removing, removingAgain);
		Assert.NotSame(none, removing);
		Assert.NotSame(removing, equalChanges);
		Assert.Same(removing, sameByName);
		Assert.NotSame(removing, otherByName);
		Assert.Null(removing.Find(PLATFORM, FIRST_COMMAND));
		Assert.Equal("first", LabelOf(none.Find(PLATFORM, FIRST_COMMAND)));
	}

	/// <summary>
	/// Verifies that a provider with changes of its own and other changes for a lookup by name answers each with its own set, and that the content read by name, which is asked for first, does not stay behind for the lookup by platform and
	/// command.
	/// </summary>
	[Fact]
	public void GetTemplate_WithOtherChangesByName_ServesThemByNameOnly()
	{
		// Arrange
		PackTemplateProvider provider = new(
			Pack("acme-pack", TwoRows(), PLATFORM),
			TemplateOptions.Default,
			static _ => true,
			Changes((SECOND, Identified("own"))),
			Changes((FIRST, Identified("named")), (SECOND, null)));

		// Act
		TemplateParseResult byName = provider.GetTemplate(FIRST);
		TemplateParseResult removedByName = provider.GetTemplate(SECOND);
		LibraryLookup? first = provider.Find(PLATFORM, FIRST_COMMAND);
		LibraryLookup? second = provider.Find(PLATFORM, SECOND_COMMAND);

		// Assert
		Assert.True(byName.Succeeded);
		Assert.Equal("named", Assert.Single(byName.Template.FieldNames));
		Assert.True(TemplateResultRules.IsNotKnown(removedByName));
		Assert.Equal("first", LabelOf(first));
		Assert.Equal("own", LabelOf(second));
	}

	/// <summary>Verifies that a replaced template is not served by name by a pack whose catalog cannot be used, as any other template of that pack is not.</summary>
	[Fact]
	public void GetTemplate_OfAReplacedTemplate_InAPackWithAnUnusableCatalog_Fails()
	{
		// Arrange
		CountingTemplateSource source = Source("not a catalog", new Dictionary<string, string> { [FIRST] = Identified("first") });
		PackTemplateProvider provider = ProviderOver(source, Changes((FIRST, Identified("updated"))));

		// Act & Assert
		_ = Assert.Throws<TemplateCatalogException>(() => provider.GetTemplate(FIRST));
	}

	/// <summary>Verifies that the sources hand the changes of a pack to its provider by the id of the pack, and to no other pack: the pack of the changes answers with the new content, and the pack beside it, which has the same template name, does not.</summary>
	[Fact]
	public void Compose_HandsTheChangesToThePackOfTheirId_AndToNoOtherPack()
	{
		// Arrange
		TemplatePack changed = Pack("changed-pack", Source(Catalog((PLATFORM, FIRST_COMMAND, FIRST)), new Dictionary<string, string> { [FIRST] = Identified("first") }), PLATFORM);
		TemplatePack unchanged = Pack("unchanged-pack", Source(Catalog((PLATFORM, SECOND_COMMAND, FIRST)), new Dictionary<string, string> { [FIRST] = Identified("first") }), PLATFORM);
		TemplateSources sources = new(null, [], TemplateOptions.Default, [changed, unchanged], new Dictionary<string, PackChanges> { ["changed-pack"] = Changes((FIRST, Identified("updated"))) });
		ITextExtractTemplateProvider composed = sources.Compose([], new TemplateSourceCache(static () => ListingDrivers.Registry(PLATFORM)));

		// Act
		LibraryLookup? byChanged = composed.Find(PLATFORM, FIRST_COMMAND);
		LibraryLookup? byUnchanged = composed.Find(PLATFORM, SECOND_COMMAND);

		// Assert
		Assert.Equal("updated", LabelOf(byChanged));
		Assert.Equal("first", LabelOf(byUnchanged));
	}

	/// <summary>Verifies that two names that differ only in case are two names for the changes: one is updated and the other removed, and each is read as written.</summary>
	[Fact]
	public void PackChanges_WithNamesThatDifferOnlyInCase_KeepThemApart()
	{
		// Arrange
		PackChanges changes = Changes((FIRST, "new text"), ("SHOW_ONE", null));

		// Act & Assert
		Assert.True(changes.TryGetContent(FIRST, out string? content));
		Assert.Equal("new text", content);
		Assert.False(changes.IsRemoved(FIRST));
		Assert.True(changes.IsRemoved("SHOW_ONE"));
		Assert.False(changes.TryGetContent("SHOW_ONE", out _));
	}

	/// <summary>Verifies that the sources hand the changes to the pack whose id is the id of the changes as it is written: a pack whose id differs only in case gets none.</summary>
	[Fact]
	public void Compose_HandsTheChangesToThePackWhoseIdIsTheSame_NotToOneThatDiffersInCase()
	{
		// Arrange
		TemplatePack upper = Pack("Pack-A", Source(Catalog((PLATFORM, FIRST_COMMAND, FIRST)), new Dictionary<string, string> { [FIRST] = Identified("first") }), PLATFORM);
		TemplatePack lower = Pack("pack-a", Source(Catalog((PLATFORM, SECOND_COMMAND, FIRST)), new Dictionary<string, string> { [FIRST] = Identified("first") }), PLATFORM);
		TemplateSources sources = new(null, [], TemplateOptions.Default, [upper, lower], new Dictionary<string, PackChanges> { ["Pack-A"] = Changes((FIRST, Identified("updated"))) });
		ITextExtractTemplateProvider composed = sources.Compose([], new TemplateSourceCache(static () => ListingDrivers.Registry(PLATFORM)));

		// Act
		LibraryLookup? byUpper = composed.Find(PLATFORM, FIRST_COMMAND);
		LibraryLookup? byLower = composed.Find(PLATFORM, SECOND_COMMAND);

		// Assert
		Assert.Equal("updated", LabelOf(byUpper));
		Assert.Equal("first", LabelOf(byLower));
	}
}
