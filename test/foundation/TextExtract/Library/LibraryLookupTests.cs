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
/// Tests of <see cref="TemplateLibrary.Find(string, string)"/> (sections 6.4 and 8.7): the lookup of an entry, the loading of its
/// templates, the set it builds and the diagnostics of the lookup in the order the specification gives; the vectors E.TX2014,
/// E.TX2015, E.LIBRARY-1 and E.LIBRARY-2.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class LibraryLookupTests
{
	private const string PRESENT = """
		textextract 1
		field ID `\d+`
		state Start
				match `{{ID}}` then emit
		""";

	private const string WITH_UNUSED_FIELD = """
		textextract 1
		field ID `\d+`
		field SPARE `\S+`
		state Start
				match `{{ID}}` then emit
		""";

	private const string BROKEN = """
		textextract 1
		field ID `\d+`
		""";

	private const string GOOD_A_WITH_UNUSED = """
		textextract 1
		field ID `\d+` key
		field NAME `\S+`
		field UNUSED `\S+`
		state Start
				match `{{ID}}\s+{{NAME}}` then emit
		""";

	private static LibraryLookup Find(TemplateLibrary library, string platform = "p", string command = "c")
	{
		LibraryLookup? lookup = library.Find(platform, command);
		Assert.NotNull(lookup);
		return lookup;
	}

	/// <summary>E.TX2014: a name the source lacks is reported at the line of the entry, with the name as the source, and no set is built.</summary>
	[Fact]
	public void Find_ETX2014_MissingTemplate_ReportsUnknownTemplateAtTheLineOfTheEntry()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("present", PRESENT);
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `p` `c` uses present, missing");

		// Act
		LibraryLookup lookup = Find(library);

		// Assert
		Assert.False(lookup.Succeeded);
		Assert.Null(lookup.Set);
		Assert.Equal(["TX2014 2:0 (Source missing)"], Render(lookup.Diagnostics));
		Diagnostic diagnostic = lookup.Diagnostics[0];
		Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
		Assert.Equal("Template 'missing' was not found by the template source.", diagnostic.Message);
		Assert.Equal(["present", "missing"], source.Calls.ToArray());
	}

	/// <summary>E.TX2015: a template with errors is TX2015 at the line of the entry, followed by the diagnostics of the template with their own positions.</summary>
	[Fact]
	public void Find_ETX2015_TemplateWithErrors_ReportsTemplateFailedFollowedByItsOwnDiagnostics()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("broken", BROKEN);
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `p` `c` uses broken");

		// Act
		LibraryLookup lookup = Find(library);

		// Assert
		Assert.False(lookup.Succeeded);
		Assert.Null(lookup.Set);
		Assert.Equal(["TX2015 2:0 (Source broken)", "TX0204 1:1 (Source broken)", "TX0112 2:7 (Source broken)"], Render(lookup.Diagnostics));
		Assert.Equal(DiagnosticSeverity.Error, lookup.Diagnostics[0].Severity);
		Assert.Equal("Template 'broken' has errors; see the diagnostics with that source.", lookup.Diagnostics[0].Message);
		Assert.Equal(DiagnosticSeverity.Error, lookup.Diagnostics[1].Severity);
		Assert.Equal(DiagnosticSeverity.Warning, lookup.Diagnostics[2].Severity);
	}

	/// <summary>E.LIBRARY-1: a successful lookup builds the set named by the template names joined with a colon, and carries no diagnostic.</summary>
	[Fact]
	public void Find_ELibrary1_TwoGoodTemplates_BuildsTheSetNamedAfterThem()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("good_a", KEYED_ID_NAME).Add("good_b", KEYED_ID_IP);
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `p` `c` uses good_a, good_b");

		// Act
		LibraryLookup lookup = Find(library);

		// Assert
		Assert.True(lookup.Succeeded, Describe(lookup.Diagnostics));
		Assert.Empty(lookup.Diagnostics);
		Assert.NotNull(lookup.Set);
		Assert.Equal("good_a:good_b", lookup.Set.Name);
		Assert.Equal(2, lookup.Set.Templates.Count);
		Assert.Equal(["ID", "NAME", "IP"], lookup.Set.FieldNames.ToArray());
	}

	/// <summary>E.LIBRARY-2: a successful lookup keeps the warnings of its templates, then the warnings of the set; the set is still returned.</summary>
	[Fact]
	public void Find_ELibrary2_Warnings_AreKeptTemplatesFirstThenTheSet()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("good_a", GOOD_A_WITH_UNUSED).Add("good_b", KEYED_ID_NAME);
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `p` `c` uses good_a, good_b");

		// Act
		LibraryLookup lookup = Find(library);

		// Assert
		Assert.True(lookup.Succeeded, Describe(lookup.Diagnostics));
		Assert.Equal(["TX0112 4:7 (Source good_a)", "TX2004 0:0 (Source good_b)"], Render(lookup.Diagnostics));
		Assert.NotNull(lookup.Set);
		Assert.Equal("good_a:good_b", lookup.Set.Name);
	}

	/// <summary>The set of an entry with one template is named after that template.</summary>
	[Fact]
	public void Find_OneTemplate_SetIsNamedAfterIt()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("only", PRESENT);
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `p` `c` uses only");

		// Act
		LibraryLookup lookup = Find(library);

		// Assert
		Assert.True(lookup.Succeeded);
		Assert.Equal("only", lookup.Set!.Name);
		Assert.Single(lookup.Set.Templates);
		Assert.Empty(lookup.Diagnostics);
	}

	/// <summary>Three templates give a set named with the three names joined by colons, in the order written.</summary>
	[Fact]
	public void Find_ThreeTemplates_SetNameJoinsAllNamesInOrder()
	{
		// Arrange
		RecordingSource source = new RecordingSource()
			.Add("c_template", KEYED_ID_IP)
			.Add("a_template", KEYED_ID_NAME)
			.Add("b_template", OneRuleKeyed("x", "X"));
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `p` `c` uses c_template, a_template, b_template");

		// Act
		LibraryLookup lookup = Find(library);

		// Assert
		Assert.True(lookup.Succeeded, Describe(lookup.Diagnostics));
		Assert.Equal("c_template:a_template:b_template", lookup.Set!.Name);
		Assert.Equal(["ID", "IP", "NAME", "X"], lookup.Set.FieldNames.ToArray());
	}

	/// <summary>The entry that matched is reported with the lookup, also for a lookup that failed.</summary>
	[Fact]
	public void Find_Lookup_ReportsTheEntryThatMatched()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("a", PRESENT);
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `x` `y` uses a\n\nentry `p` `c` uses a, missing");

		// Act
		LibraryLookup lookup = Find(library);

		// Assert
		Assert.False(lookup.Succeeded);
		Assert.NotNull(lookup.Entry);
		Assert.Equal(1, lookup.Entry.Position);
		Assert.Equal(4, lookup.Entry.Line);
		Assert.Equal(["a", "missing"], lookup.Entry.TemplateNames.ToArray());
	}

	/// <summary>The line of the diagnostics of a lookup is the line of the entry, not the first line of the catalog.</summary>
	[Fact]
	public void Find_EntryOnALaterLine_StampsThatLine()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("broken", BROKEN);
		TemplateLibrary library = source.CreateLibrary("# one\n# two\ncatalog 1\n\n# five\nentry `p` `c` uses missing, broken");

		// Act
		LibraryLookup lookup = Find(library);

		// Assert
		Assert.Equal(
			["TX2014 6:0 (Source missing)", "TX2015 6:0 (Source broken)", "TX0204 1:1 (Source broken)", "TX0112 2:7 (Source broken)"],
			Render(lookup.Diagnostics));
	}

	/// <summary>The diagnostics of a lookup follow the names in the order written: each name contributes its own, and the set contributes none when a template did not parse.</summary>
	[Fact]
	public void Find_MixedTemplates_DiagnosticsFollowTheNamesInOrder()
	{
		// Arrange
		RecordingSource source = new RecordingSource()
			.Add("ok", WITH_UNUSED_FIELD)
			.Add("broken", BROKEN)
			.Add("fine", PRESENT);
		TemplateLibrary library = source.CreateLibrary("# note\ncatalog 1\n\n# note\nentry `p` `c` uses ok, missing, broken, fine");

		// Act
		LibraryLookup lookup = Find(library);

		// Assert
		Assert.False(lookup.Succeeded);
		Assert.Null(lookup.Set);
		Assert.Equal(
			[
				"TX0112 3:7 (Source ok)",
				"TX2014 5:0 (Source missing)",
				"TX2015 5:0 (Source broken)",
				"TX0204 1:1 (Source broken)",
				"TX0112 2:7 (Source broken)",
			],
			Render(lookup.Diagnostics));
		Assert.Equal(["ok", "missing", "broken"], source.Calls.Take(3).ToArray());
	}

	/// <summary>When every template parsed but the set is refused (TX2002), the lookup fails with the template warnings first and the set error last.</summary>
	[Fact]
	public void Find_SetWithoutKey_FailsWithTheSetDiagnostic()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("keyed", KEYED_ID_NAME).Add("unkeyed", UNKEYED_CODE_IP);
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `p` `c` uses keyed, unkeyed");

		// Act
		LibraryLookup lookup = Find(library);

		// Assert
		Assert.False(lookup.Succeeded);
		Assert.Null(lookup.Set);
		Assert.Equal(["TX2002 0:0 (Source unkeyed)"], Render(lookup.Diagnostics));
	}

	/// <summary>Different keys are TX2003, with the names of the templates in the message.</summary>
	[Fact]
	public void Find_SetWithDifferentKeys_FailsWithKeyMismatch()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("first", KEYED_ID_NAME).Add("second", KEYED_ID_SLOT);
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `p` `c` uses first, second");

		// Act
		LibraryLookup lookup = Find(library);

		// Assert
		Assert.False(lookup.Succeeded);
		Assert.Equal(["TX2003 0:0 (Source second)"], Render(lookup.Diagnostics));
		Assert.Equal("Template 'second' has key fields (ID, SLOT) that differ from those of 'first' (ID).", lookup.Diagnostics[0].Message);
	}

	/// <summary>The diagnostics of the set come after the warnings of every template, which the lookup keeps, also when the set is refused.</summary>
	[Fact]
	public void Find_WarningsAndARefusedSet_KeepsTheWarningsBeforeTheSetError()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("first", GOOD_A_WITH_UNUSED).Add("second", UNKEYED_CODE_IP);
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `p` `c` uses first, second");

		// Act
		LibraryLookup lookup = Find(library);

		// Assert
		Assert.False(lookup.Succeeded);
		Assert.Equal(["TX0112 4:7 (Source first)", "TX2002 0:0 (Source second)"], Render(lookup.Diagnostics));
	}

	/// <summary>Information from a template (a rule that uses the backtracking engine) is kept in a successful lookup with the name as the source.</summary>
	[Fact]
	public void Find_TemplateWithInformation_KeepsItInASuccessfulLookup()
	{
		// Arrange
		string lookahead = TemplateBuilder.OneRule(@"{{ID}}(?=\s)", @"ID `\d+`");
		RecordingSource source = new RecordingSource().Add("look", lookahead);
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `p` `c` uses look");

		// Act
		LibraryLookup lookup = Find(library);

		// Assert
		Assert.True(lookup.Succeeded, Describe(lookup.Diagnostics));
		Diagnostic info = Assert.Single(lookup.Diagnostics);
		Assert.Equal("TX0310", info.Code);
		Assert.Equal(DiagnosticSeverity.Info, info.Severity);
		Assert.Equal("look", info.Source);
		Assert.NotNull(lookup.Set);
	}

	/// <summary>Without a matching entry <c>Find</c> returns <see langword="null"/> and the source is never asked.</summary>
	[Fact]
	public void Find_NoEntryMatches_ReturnsNullWithoutCallingTheSource()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("a", PRESENT);
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `p` `c` uses a");

		// Act
		LibraryLookup? lookup = library.Find("other", "c");

		// Assert
		Assert.Null(lookup);
		Assert.Empty(source.Calls);
	}

	/// <summary>The first entry that matches is the one used, the later ones are not loaded.</summary>
	[Fact]
	public void Find_SeveralEntriesMatch_OnlyTheFirstIsLoaded()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("first", PRESENT).Add("second", PRESENT);
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `.*` `.*` uses first\nentry `p` `c` uses second");

		// Act
		LibraryLookup lookup = Find(library);

		// Assert
		Assert.Equal("first", lookup.Set!.Name);
		Assert.Equal(["first"], source.Calls.ToArray());
	}

	/// <summary>A null platform or command is an <see cref="ArgumentNullException"/> naming it; the empty text is not an error.</summary>
	[Fact]
	public void Find_Arguments_NullThrowsAndEmptyIsAllowed()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("a", PRESENT);
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `p` `c` uses a");

		// Act
		ArgumentNullException platform = Assert.Throws<ArgumentNullException>(() => library.Find(null!, "c"));
		ArgumentNullException command = Assert.Throws<ArgumentNullException>(() => library.Find("p", null!));

		// Assert
		Assert.Equal("platform", platform.ParamName);
		Assert.Equal("command", command.ParamName);
		Assert.Null(library.Find(string.Empty, string.Empty));
	}

	/// <summary>The set of a lookup extracts: the library, the catalog and the source work together on a text (D.19).</summary>
	[Fact]
	public void Find_SetOfALookup_ExtractsLikeTheSetOfD19()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("hosts", HOSTS).Add("addresses", ADDRESSES);
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `cisco` `show ip` uses hosts, addresses");
		LibraryLookup lookup = Find(library, "cisco", "show ip route");

		// Act
		ExtractResult result = lookup.Set!.Extract(Fence(HOSTS_AND_ADDRESSES_TEXT));

		// Assert
		Assert.True(result.Succeeded, Describe(result.Diagnostics));
		Assert.Equal(
			[
				"""{"ID": "1", "NAME": "a", "IP": ["10.0.0.1"]}""",
				"""{"ID": "2", "NAME": "b", "IP": ""}""",
				"""{"ID": "1", "NAME": "c", "IP": ["10.0.0.1"]}""",
			],
			Render(result));
	}

	/// <summary>The diagnostics of a successful lookup name their template as the source when the set itself fails nothing: here the runtime warning has the template name too.</summary>
	[Fact]
	public void Find_SetOfALookup_RunTimeWarningsCarryTheTemplateNames()
	{
		// Arrange
		RecordingSource source = new RecordingSource().Add("hosts", HOSTS).Add("addresses", ADDRESSES);
		TemplateLibrary library = source.CreateLibrary("catalog 1\nentry `cisco` `show ip` uses hosts, addresses");
		LibraryLookup lookup = Find(library, "cisco", "show ip route");

		// Act
		ExtractResult result = lookup.Set!.Extract("unrelated\n");

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(["TX1010 0:0 (Source hosts)", "TX1010 0:0 (Source addresses)"], Render(result.Diagnostics));
	}

	private static string OneRuleKeyed(string prefix, string field)
	{
		return TemplateBuilder.OneRule(prefix + @"\s+{{ID}}\s+{{" + field + "}}", @"ID `\d+` key", field + @" `\S+`");
	}
}
