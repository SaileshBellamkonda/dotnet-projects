// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Shared;
using static GoldBull.TextExtract.Shared.DiagnosticFormat;
using static GoldBull.TextExtract.Shared.TemplateTexts;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Library;

/// <summary>
/// Tests of the caching of <see cref="TemplateLibrary"/> (sections 7.5 and 8.7): templates are read lazily on first use and cached by
/// name, failures included; sets are cached per entry; nothing is evicted; a name read for a lookup and a name asked for with
/// <c>GetTemplate</c> share one cache; a new library starts afresh.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LibraryCachingTests
{
	private const string PRESENT = """
		textextract 1
		field ID `\d+` key
		field NAME `\S+`
		state Start
				match `{{ID}}\s+{{NAME}}` then emit
		""";

	private const string BROKEN = """
		textextract 1
		field ID `\d+`
		""";

	private const string TWO_ENTRIES = """
		catalog 1
		entry `p` `one` uses shared, only_one
		entry `p` `two` uses shared, only_two
		entry `p` `bad` uses shared, missing
		entry `p` `broken` uses broken
		""";

	private static RecordingSource Source()
	{
		return new RecordingSource()
			.Add("shared", PRESENT)
			.Add("only_one", KEYED_ID_IP)
			.Add("only_two", KEYED_ID_IP)
			.Add("broken", BROKEN);
	}

	/// <summary>Nothing is read when the library is created or when nothing matches: templates are read lazily, on first use.</summary>
	[Fact]
	public void Create_Library_ReadsNothingUntilItIsUsed()
	{
		// Arrange & Act
		RecordingSource source = Source();
		TemplateLibrary library = source.CreateLibrary(TWO_ENTRIES);
		LibraryLookup? none = library.Find("other", "one");

		// Assert
		Assert.Null(none);
		Assert.Empty(source.Calls);
	}

	/// <summary>A second lookup of the same entry does not ask the source again, and returns the same set.</summary>
	[Fact]
	public void Find_SameEntryTwice_AsksTheSourceOnceAndReturnsTheSameSet()
	{
		// Arrange
		RecordingSource source = Source();
		TemplateLibrary library = source.CreateLibrary(TWO_ENTRIES);

		// Act
		LibraryLookup first = library.Find("p", "one")!;
		LibraryLookup second = library.Find("p", "one")!;

		// Assert
		Assert.True(first.Succeeded);
		Assert.Same(first.Set, second.Set);
		Assert.Equal(["shared", "only_one"], source.Calls.ToArray());
		Assert.Equal(Render(first.Diagnostics), Render(second.Diagnostics));
	}

	/// <summary>A template used by two entries is read once for both.</summary>
	[Fact]
	public void Find_TwoEntriesSharingATemplate_ReadItOnce()
	{
		// Arrange
		RecordingSource source = Source();
		TemplateLibrary library = source.CreateLibrary(TWO_ENTRIES);

		// Act
		LibraryLookup one = library.Find("p", "one")!;
		LibraryLookup two = library.Find("p", "two")!;

		// Assert
		Assert.Equal(1, source.CountOf("shared"));
		Assert.Equal(["shared", "only_one", "only_two"], source.Calls.ToArray());
		Assert.Same(one.Set!.Templates[0], two.Set!.Templates[0]);
		Assert.NotSame(one.Set, two.Set);
		Assert.Equal("shared:only_one", one.Set.Name);
		Assert.Equal("shared:only_two", two.Set.Name);
	}

	/// <summary>A failure is cached like a success: a name the source lacks is not asked for again, and a template that does not parse is not read again.</summary>
	[Fact]
	public void Find_Failures_AreCachedByName()
	{
		// Arrange
		RecordingSource source = Source();
		TemplateLibrary library = source.CreateLibrary(TWO_ENTRIES);

		// Act
		LibraryLookup missing1 = library.Find("p", "bad")!;
		LibraryLookup missing2 = library.Find("p", "bad")!;
		LibraryLookup broken1 = library.Find("p", "broken")!;
		LibraryLookup broken2 = library.Find("p", "broken")!;

		// Assert
		Assert.False(missing1.Succeeded);
		Assert.False(missing2.Succeeded);
		Assert.Equal(Render(missing1.Diagnostics), Render(missing2.Diagnostics));
		Assert.Equal(["TX2014 4:0 (Source missing)"], Render(missing1.Diagnostics));
		Assert.False(broken1.Succeeded);
		Assert.Equal(Render(broken1.Diagnostics), Render(broken2.Diagnostics));
		Assert.Equal(1, source.CountOf("missing"));
		Assert.Equal(1, source.CountOf("broken"));
		Assert.Equal(1, source.CountOf("shared"));
	}

	/// <summary>A name the source lacked stays missing for the life of the library, also when the source has it later; a new library finds it.</summary>
	[Fact]
	public void MissingTemplate_TheSourceHasLater_StaysMissingUntilANewLibrary()
	{
		// Arrange
		RecordingSource source = Source();
		TemplateLibrary library = source.CreateLibrary(TWO_ENTRIES);
		LibraryLookup before = library.Find("p", "bad")!;

		// Act
		source.Add("missing", PRESENT);
		TemplateParseResult template = library.GetTemplate("missing");
		LibraryLookup after = library.Find("p", "bad")!;
		TemplateParseResult fresh = source.CreateLibrary(TWO_ENTRIES).GetTemplate("missing");

		// Assert
		Assert.False(template.Succeeded);
		Assert.Same(before, after);
		Assert.True(fresh.Succeeded);
	}

	/// <summary><c>GetTemplate</c> after a lookup uses the template the lookup read; the template is the one inside the set.</summary>
	[Fact]
	public void GetTemplate_AfterAFind_ReturnsTheCachedTemplate()
	{
		// Arrange
		RecordingSource source = Source();
		TemplateLibrary library = source.CreateLibrary(TWO_ENTRIES);
		LibraryLookup lookup = library.Find("p", "one")!;

		// Act
		TemplateParseResult shared = library.GetTemplate("shared");
		TemplateParseResult onlyOne = library.GetTemplate("only_one");

		// Assert
		Assert.Same(lookup.Set!.Templates[0], shared.Template);
		Assert.Same(lookup.Set.Templates[1], onlyOne.Template);
		Assert.Equal(1, source.CountOf("shared"));
		Assert.Equal(1, source.CountOf("only_one"));
	}

	/// <summary>A lookup after <c>GetTemplate</c> uses the template that was read for it.</summary>
	[Fact]
	public void Find_AfterGetTemplate_UsesTheCachedTemplate()
	{
		// Arrange
		RecordingSource source = Source();
		TemplateLibrary library = source.CreateLibrary(TWO_ENTRIES);
		TemplateParseResult shared = library.GetTemplate("shared");

		// Act
		LibraryLookup lookup = library.Find("p", "one")!;

		// Assert
		Assert.Same(shared.Template, lookup.Set!.Templates[0]);
		Assert.Equal(1, source.CountOf("shared"));
	}

	/// <summary>A cached failure reads differently in the two places: a lookup stamps the line of its entry, <c>GetTemplate</c> answers at 0:0, whichever comes first.</summary>
	[Fact]
	public void Failures_AreStampedWithTheEntryLineByALookupAndWithZeroByGetTemplate()
	{
		// Arrange
		RecordingSource lookupFirst = Source();
		TemplateLibrary first = lookupFirst.CreateLibrary(TWO_ENTRIES);
		RecordingSource getFirst = Source();
		TemplateLibrary second = getFirst.CreateLibrary(TWO_ENTRIES);

		// Act
		LibraryLookup lookupA = first.Find("p", "bad")!;
		TemplateParseResult templateA = first.GetTemplate("missing");
		TemplateParseResult templateB = second.GetTemplate("missing");
		LibraryLookup lookupB = second.Find("p", "bad")!;

		// Assert
		Assert.Equal(["TX2014 4:0 (Source missing)"], Render(lookupA.Diagnostics));
		Assert.Equal(["TX2014 0:0 (Source missing)"], Render(templateA.Diagnostics));
		Assert.Equal(["TX2014 0:0 (Source missing)"], Render(templateB.Diagnostics));
		Assert.Equal(["TX2014 4:0 (Source missing)"], Render(lookupB.Diagnostics));
		Assert.Equal(1, lookupFirst.CountOf("missing"));
		Assert.Equal(1, getFirst.CountOf("missing"));
	}

	/// <summary>The same for a template that does not parse: its own diagnostics keep their positions, TX2015 belongs to the lookup alone.</summary>
	[Fact]
	public void BrokenTemplate_IsSeenWithTX2015ByALookupAndWithoutItByGetTemplate()
	{
		// Arrange
		RecordingSource source = Source();
		TemplateLibrary library = source.CreateLibrary(TWO_ENTRIES);

		// Act
		TemplateParseResult template = library.GetTemplate("broken");
		LibraryLookup lookup = library.Find("p", "broken")!;
		TemplateParseResult again = library.GetTemplate("broken");

		// Assert
		Assert.Equal(["TX0204 1:1 (Source broken)", "TX0112 2:7 (Source broken)"], Render(template.Diagnostics));
		Assert.Equal(["TX2015 5:0 (Source broken)", "TX0204 1:1 (Source broken)", "TX0112 2:7 (Source broken)"], Render(lookup.Diagnostics));
		Assert.Equal(Render(template.Diagnostics), Render(again.Diagnostics));
		Assert.Equal(1, source.CountOf("broken"));
	}

	/// <summary>A lookup that failed is repeatable: it fails again the same way, with the same diagnostics, and no set.</summary>
	[Fact]
	public void Find_FailedLookupRepeated_FailsTheSameWay()
	{
		// Arrange
		RecordingSource source = Source();
		TemplateLibrary library = source.CreateLibrary(TWO_ENTRIES);

		// Act
		LibraryLookup first = library.Find("p", "bad")!;
		LibraryLookup second = library.Find("p", "bad")!;

		// Assert
		Assert.Null(first.Set);
		Assert.Null(second.Set);
		Assert.Equal(first.Entry.Position, second.Entry.Position);
		Assert.Equal(Render(first.Diagnostics), Render(second.Diagnostics));
	}

	/// <summary>The warnings of a successful lookup are the same when the lookup is repeated from the cache.</summary>
	[Fact]
	public void Find_WarningsOfASuccessfulLookup_AreTheSameFromTheCache()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("a", PRESENT).Add("b", PRESENT);
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `p` `c` uses a, b");

		// Act
		LibraryLookup first = library.Find("p", "c")!;
		LibraryLookup second = library.Find("p", "c")!;

		// Assert
		string[] both = [.. Render(first.Diagnostics), .. Render(second.Diagnostics)];
		Assert.Equal(["TX2004 0:0 (Source b)", "TX2004 0:0 (Source b)"], both);
		Assert.Equal(1, source.CountOf("a"));
		Assert.Equal(1, source.CountOf("b"));
	}

	/// <summary>Nothing is evicted: many names are each asked for once however many times the library is used.</summary>
	[Fact]
	public void GetTemplate_ManyNamesAskedRepeatedly_EachReachesTheSourceOnce()
	{
		// Arrange
		RecordingSource source = new();
		for (int i = 0; i < 300; i++)
		{
			source.Add("t" + Inv(i), PRESENT);
		}

		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `p` `c` uses t0");

		// Act
		for (int round = 0; round < 3; round++)
		{
			for (int i = 0; i < 300; i++)
			{
				Assert.True(library.GetTemplate("t" + Inv(i)).Succeeded);
			}
		}

		// Assert
		Assert.Equal(300, source.Calls.Count);
		Assert.Equal(300, source.Calls.Distinct().Count());
	}

	/// <summary>A new library starts afresh: it asks the source again, and builds its own templates and sets.</summary>
	[Fact]
	public void Library_NewOneOverTheSameCatalog_RefreshesEverything()
	{
		// Arrange
		RecordingSource source = Source();
		TemplateCatalog catalog = TemplateCatalog.Parse(Fence(TWO_ENTRIES)).Catalog!;
		TemplateLibrary first = new(catalog, source.Read);
		TemplateLibrary second = new(catalog, source.Read);

		// Act
		LibraryLookup a = first.Find("p", "one")!;
		LibraryLookup b = second.Find("p", "one")!;

		// Assert
		Assert.NotSame(a.Set, b.Set);
		Assert.NotSame(a.Set!.Templates[0], b.Set!.Templates[0]);
		Assert.Equal(2, source.CountOf("shared"));
		Assert.Equal(2, source.CountOf("only_one"));
	}

	/// <summary>Two libraries do not share a cache: no static state is behind them.</summary>
	[Fact]
	public void Library_TwoInstances_AreIndependent()
	{
		// Arrange
		RecordingSource sourceA = new RecordingSource().Add("t", PRESENT);
		RecordingSource sourceB = new RecordingSource().Add("t", KEYED_ID_IP);
		TemplateLibrary libraryA = sourceA.CreateLibrary("catalog 1\nentry `p` `c` uses t");
		TemplateLibrary libraryB = sourceB.CreateLibrary("catalog 1\nentry `p` `c` uses t");

		// Act
		TemplateParseResult a = libraryA.GetTemplate("t");
		TemplateParseResult b = libraryB.GetTemplate("t");

		// Assert
		Assert.Equal(["ID", "NAME"], a.Template!.FieldNames.ToArray());
		Assert.Equal(["ID", "IP"], b.Template!.FieldNames.ToArray());
		Assert.Equal(1, sourceA.CountOf("t"));
		Assert.Equal(1, sourceB.CountOf("t"));
	}

	/// <summary>The library does not call the source again when the text it returned changes: the cached result stands until a new library is made.</summary>
	[Fact]
	public void GetTemplate_SourceChangesItsAnswer_TheCachedResultStands()
	{
		// Arrange
		string current = Fence(PRESENT);
		int calls = 0;
		TemplateCatalog catalog = TemplateCatalog.Parse("catalog 1\n").Catalog!;
		TemplateLibrary library = new(
			catalog,
			_ =>
			{
				calls++;
				return current;
			});

		// Act
		TemplateParseResult before = library.GetTemplate("t");
		current = Fence(KEYED_ID_IP);
		TemplateParseResult after = library.GetTemplate("t");
		TemplateParseResult fresh = new TemplateLibrary(catalog, _ => current).GetTemplate("t");

		// Assert
		Assert.Equal(1, calls);
		Assert.Same(before.Template, after.Template);
		Assert.Equal(["ID", "NAME"], after.Template!.FieldNames.ToArray());
		Assert.Equal(["ID", "IP"], fresh.Template!.FieldNames.ToArray());
	}
}
