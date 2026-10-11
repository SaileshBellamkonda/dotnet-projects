// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Shared.CatalogParsing;
using static GoldBull.TextExtract.Shared.DiagnosticFormat;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Catalog;

/// <summary>
/// Tests of the diagnostics of the catalog reader (sections 6.1.2, 6.4 and 8.7): TX2010 to TX2013 and TX2016 and the vectors of
/// Appendix E for them, the codes of the template reader that a catalog reuses (TX0004 to TX0007, TX0009 to TX0012), the positions,
/// the messages, the order, and what an invalid entry does to the entries around it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CatalogDiagnosticTests
{
	private const string MALFORMED_ENTRY_MESSAGE = "Expected: entry PLATFORM-PATTERN COMMAND-PATTERN uses TEMPLATE[, TEMPLATE ...].";

	/// <summary>Entry lines that break the grammar of section 8.7 of the TextExtract specification; each is reported as TX2012 at its keyword.</summary>
	public static TheoryData<string> MalformedEntries => new()
	{
		"entry",
		"entry `a`",
		"entry `a` `b`",
		"entry `a` `b` uses",
		"entry `a` `b` t",
		"entry `a` `b` using t",
		"entry `a` `b` uses ,t",
		"entry `a` `b` uses t,",
		"entry `a` `b` uses t,,u",
		"entry `a` `b` uses t u",
		"entry `a` `b` uses -x",
		"entry `a` `b` uses .hidden",
		"entry `a` `b` uses ..",
		"entry a b uses t",
		"entry `a` uses t",
	};

	private static void AssertSingle(CatalogParseResult result, string diagnostic, string? message = null)
	{
		AssertRejected(result, diagnostic);
		if (message is not null)
		{
			Assert.Equal(message, result.Diagnostics[0].Message);
		}
	}

	/// <summary>E.TX2010.a: the first directive is an entry, not the header.</summary>
	[Fact]
	public void Parse_ETX2010a_EntryBeforeTheHeader_ReportsMissingHeader()
	{
		// Act
		CatalogParseResult result = Parse("entry `p` `c` uses t");

		// Assert
		AssertSingle(result, "TX2010 1:1", "The first directive must be 'catalog 1'.");
	}

	/// <summary>E.TX2010.b: the empty text has no header.</summary>
	[Fact]
	public void Parse_ETX2010b_EmptyText_ReportsMissingHeader()
	{
		// Act
		CatalogParseResult result = TemplateCatalog.Parse(string.Empty);

		// Assert
		AssertSingle(result, "TX2010 1:1");
	}

	/// <summary>The missing header is reported at the first token of the first directive line, after comments and blank lines.</summary>
	[Fact]
	public void Parse_MissingHeader_IsReportedAtTheFirstTokenOfTheFirstDirective()
	{
		// Act
		CatalogParseResult result = Parse("# note\n\n  entry `p` `c` uses t");

		// Assert
		AssertSingle(result, "TX2010 3:3");
	}

	/// <summary>A text of comments and blank lines only has no header either, and the report is at 1:1.</summary>
	[Fact]
	public void Parse_OnlyCommentsAndBlankLines_ReportsMissingHeaderAtTheStart()
	{
		// Act
		CatalogParseResult result = Parse("# note\n\n   # another\n");

		// Assert
		AssertSingle(result, "TX2010 1:1");
	}

	/// <summary>The entry after a missing header is still read as usual: it adds no diagnostic of its own.</summary>
	[Fact]
	public void Parse_MissingHeaderAndAGoodEntry_ReportsTheHeaderOnly()
	{
		// Act
		CatalogParseResult result = Parse("entry `p` `c` uses t\nentry `q` `d` uses u");

		// Assert
		AssertSingle(result, "TX2010 1:1");
	}

	/// <summary>E.TX2011: a catalog of another version is refused, with the version token as the position.</summary>
	[Fact]
	public void Parse_ETX2011_UnsupportedVersion_ReportsAtTheVersionToken()
	{
		// Act
		CatalogParseResult result = Parse("catalog 2\nentry `p` `c` uses t");

		// Assert
		AssertSingle(result, "TX2011 1:9", "Catalog format version '2' is not supported; this engine reads version 1.");
	}

	/// <summary>A missing version is reported at the first column after the keyword, with an empty version in the message.</summary>
	[Fact]
	public void Parse_HeaderWithoutVersion_ReportsAtTheColumnAfterTheKeyword()
	{
		// Act
		CatalogParseResult result = Parse("catalog\nentry `p` `c` uses t");

		// Assert
		AssertSingle(result, "TX2011 1:8", "Catalog format version '' is not supported; this engine reads version 1.");
	}

	/// <summary>A version that is a pattern literal, or a word that is not exactly <c>1</c> (<c>.</c> is a word character in a catalog), is not version 1.</summary>
	/// <param name="header">The header line.</param>
	/// <param name="version">The version as the message shows it.</param>
	[Theory]
	[InlineData("catalog `1`", "`1`")]
	[InlineData("catalog 1.0", "1.0")]
	[InlineData("catalog 10", "10")]
	[InlineData("catalog 01", "01")]
	public void Parse_VersionThatIsNotTheWordOne_ReportsUnsupportedVersion(string header, string version)
	{
		// Act
		CatalogParseResult result = Parse(header + "\nentry `p` `c` uses t");

		// Assert
		AssertSingle(result, "TX2011 1:9", "Catalog format version '" + version + "' is not supported; this engine reads version 1.");
	}

	/// <summary>E.TX2012.a: an entry without <c>uses</c> and its names.</summary>
	[Fact]
	public void Parse_ETX2012a_EntryWithoutUses_ReportsMalformedEntry()
	{
		// Act
		CatalogParseResult result = Parse("catalog 1\nentry `a` `b`");

		// Assert
		AssertSingle(result, "TX2012 2:1", MALFORMED_ENTRY_MESSAGE);
	}

	/// <summary>E.TX2012.b: a trailing comma.</summary>
	[Fact]
	public void Parse_ETX2012b_TrailingComma_ReportsMalformedEntry()
	{
		// Act
		CatalogParseResult result = Parse("catalog 1\nentry `a` `b` uses t,");

		// Assert
		AssertSingle(result, "TX2012 2:1", MALFORMED_ENTRY_MESSAGE);
	}

	/// <summary>E.TX2012.c: seventeen names are more than 16.</summary>
	[Fact]
	public void Parse_ETX2012c_SeventeenNames_ReportsMalformedEntry()
	{
		// Act
		CatalogParseResult result = Parse("catalog 1\nentry `a` `b` uses t0, t1, t2, t3, t4, t5, t6, t7, t8, t9, t10, t11, t12, t13, t14, t15, t16");

		// Assert
		AssertSingle(result, "TX2012 2:1", MALFORMED_ENTRY_MESSAGE);
	}

	/// <summary>E.TX2012.d: a name of 129 characters is more than 128.</summary>
	[Fact]
	public void Parse_ETX2012d_NameOf129Characters_ReportsMalformedEntry()
	{
		// Act
		CatalogParseResult result = Parse("catalog 1\nentry `a` `b` uses " + new string('n', 129));

		// Assert
		AssertSingle(result, "TX2012 2:1", MALFORMED_ENTRY_MESSAGE);
	}

	/// <summary>Every shape that breaks the grammar is TX2012 at the keyword, and is the only diagnostic of the line.</summary>
	/// <param name="line">The entry line.</param>
	[Theory]
	[MemberData(nameof(MalformedEntries))]
	public void Parse_MalformedEntry_ReportsTX2012AtTheKeyword(string line)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);

		// Act
		CatalogParseResult result = Parse("catalog 1\n" + line);

		// Assert
		AssertSingle(result, "TX2012 2:1", MALFORMED_ENTRY_MESSAGE);
	}

	/// <summary>The position is that of the keyword, also when the line is indented.</summary>
	[Fact]
	public void Parse_MalformedIndentedEntry_ReportsAtTheKeyword()
	{
		// Act
		CatalogParseResult result = Parse("catalog 1\n\t  entry `a`");

		// Assert
		AssertSingle(result, "TX2012 2:4");
	}

	/// <summary>The line of a malformed entry is dropped: the entries around it are read, and report nothing.</summary>
	[Fact]
	public void Parse_MalformedEntryBetweenGoodOnes_IsTheOnlyDiagnostic()
	{
		// Act
		CatalogParseResult result = Parse("catalog 1\nentry `a` `b` uses t\nentry `a`\nentry `c` `d` uses u");

		// Assert
		AssertSingle(result, "TX2012 3:1");
	}

	/// <summary>A name of exactly 128 characters is accepted, one of 129 is not, and a name may not start with <c>-</c> or <c>.</c>.</summary>
	[Fact]
	public void Parse_NameLengthAndFirstCharacter_AreCheckedByTX2012()
	{
		// Act
		CatalogParseResult at128 = Parse("catalog 1\nentry `a` `b` uses " + new string('n', 128));
		CatalogParseResult at129 = Parse("catalog 1\nentry `a` `b` uses " + new string('n', 129));
		CatalogParseResult dash = Parse("catalog 1\nentry `a` `b` uses -");

		// Assert
		Assert.True(at128.Succeeded);
		AssertSingle(at129, "TX2012 2:1");
		AssertSingle(dash, "TX2012 2:1");
	}

	/// <summary>E.TX2013: a platform pattern that does not compile, reported at its opening backtick.</summary>
	[Fact]
	public void Parse_ETX2013_InvalidPlatformPattern_ReportsAtItsBacktick()
	{
		// Act
		CatalogParseResult result = Parse("catalog 1\nentry `(` `show` uses t");

		// Assert
		AssertSingle(result, "TX2013 2:7");
		Assert.StartsWith("The platform pattern cannot be compiled (", result.Diagnostics[0].Message, StringComparison.Ordinal);
		Assert.EndsWith(").", result.Diagnostics[0].Message, StringComparison.Ordinal);
		Assert.True(result.Diagnostics[0].Message.Length > "The platform pattern cannot be compiled ().".Length);
	}

	/// <summary>A command pattern that does not compile is reported at its own opening backtick, and called the command pattern.</summary>
	[Fact]
	public void Parse_InvalidCommandPattern_ReportsAtItsBacktick()
	{
		// Act
		CatalogParseResult result = Parse("catalog 1\nentry `a` `(` uses t");

		// Assert
		AssertSingle(result, "TX2013 2:11");
		Assert.StartsWith("The command pattern cannot be compiled (", result.Diagnostics[0].Message, StringComparison.Ordinal);
		Assert.EndsWith(").", result.Diagnostics[0].Message, StringComparison.Ordinal);
	}

	/// <summary>Each bad pattern is reported: the platform pattern first, then the command pattern.</summary>
	[Fact]
	public void Parse_BothPatternsInvalid_ReportsBoth()
	{
		// Act
		CatalogParseResult result = Parse("catalog 1\nentry `(` `)` uses t");

		// Assert
		AssertRejected(result, "TX2013 2:7", "TX2013 2:11");
		Assert.StartsWith("The platform pattern cannot be compiled (", result.Diagnostics[0].Message, StringComparison.Ordinal);
		Assert.StartsWith("The command pattern cannot be compiled (", result.Diagnostics[1].Message, StringComparison.Ordinal);
	}

	/// <summary>An unbalanced pattern cannot escape the wrapper of the match: it is refused when the catalog is read.</summary>
	[Fact]
	public void Parse_PatternThatWouldEscapeTheWrapper_ReportsInvalidPattern()
	{
		// Act
		CatalogParseResult result = Parse("catalog 1\nentry `a)|(b` `c` uses t");

		// Assert
		AssertSingle(result, "TX2013 2:7");
	}

	/// <summary>The patterns are built with <c>ExplicitCapture</c>: a back-reference to an unnamed group refers to a group that does not exist.</summary>
	[Fact]
	public void Parse_NumberedBackReference_IsRefusedBecauseGroupsDoNotCapture()
	{
		// Act
		CatalogParseResult result = Parse(@"catalog 1
entry `(a)\1` `b` uses t");

		// Assert
		AssertSingle(result, "TX2013 2:7");
	}

	/// <summary>An invalid pattern drops its entry and nothing else: the other entries add no diagnostic.</summary>
	[Fact]
	public void Parse_InvalidPatternBetweenGoodEntries_IsTheOnlyDiagnostic()
	{
		// Act
		CatalogParseResult result = Parse("catalog 1\nentry `a` `b` uses t\nentry `(` `b` uses t\nentry `c` `d` uses u");

		// Assert
		AssertSingle(result, "TX2013 3:7");
	}

	/// <summary>E.TX2016: the entry that would be accepted beyond <c>MaxEntries</c> is reported at its keyword.</summary>
	[Fact]
	public void Parse_ETX2016_MoreEntriesThanTheLimit_ReportsTooManyEntries()
	{
		// Act
		CatalogParseResult result = Parse(
			"catalog 1\nentry `a` `b` uses t\nentry `c` `d` uses u",
			CatalogOptions.Default with { MaxEntries = 1 });

		// Assert
		AssertSingle(result, "TX2016 3:1", "More than 1 entries are declared.");
	}

	/// <summary>The count is fatal: reading stops, so the entries after it are not examined and their problems are not reported.</summary>
	[Fact]
	public void Parse_TooManyEntries_StopsReading()
	{
		// Act
		CatalogParseResult result = Parse(
			"catalog 1\nentry `a` `b` uses t\nentry `c` `d` uses u\nentry `(` `d` uses u\nentry\nentry `e` `f` uses = x\ncatalog 1",
			CatalogOptions.Default with { MaxEntries = 1 });

		// Assert
		AssertSingle(result, "TX2016 3:1");
	}

	/// <summary>Entries that are dropped do not count against the limit: only an entry that would be accepted can exceed it.</summary>
	[Fact]
	public void Parse_DroppedEntries_DoNotCountAgainstTheLimit()
	{
		// Act
		CatalogParseResult result = Parse(
			"catalog 1\nentry `a`\nentry `c` `d` uses u\nentry `e` `f` uses v",
			CatalogOptions.Default with { MaxEntries = 1 });

		// Assert
		AssertRejected(result, "TX2012 2:1", "TX2016 4:1");
	}

	/// <summary>An invalid entry beyond the limit is reported for its own problem; it would not be accepted, so it does not exceed the limit.</summary>
	[Fact]
	public void Parse_InvalidEntryBeyondTheLimit_IsReportedForItsOwnProblem()
	{
		// Act
		CatalogParseResult result = Parse(
			"catalog 1\nentry `a` `b` uses t\nentry `(` `d` uses u",
			CatalogOptions.Default with { MaxEntries = 1 });

		// Assert
		AssertSingle(result, "TX2013 3:7");
	}

	/// <summary>As many entries as the limit are accepted.</summary>
	[Fact]
	public void Parse_ExactlyTheLimitOfEntries_IsAccepted()
	{
		// Act
		CatalogParseResult result = Parse("catalog 1\nentry `a` `b` uses t\nentry `c` `d` uses u", CatalogOptions.Default with { MaxEntries = 2 });

		// Assert
		Assert.True(result.Succeeded, Describe(result.Diagnostics));
		Assert.Equal(2, result.Catalog!.Entries.Count);
	}

	/// <summary>E.TX0004.cat: a character outside the alphabet of names is a lexical error, at that character.</summary>
	[Fact]
	public void Parse_ETX0004cat_SlashInATemplateName_ReportsInvalidCharacter()
	{
		// Act
		CatalogParseResult result = Parse("catalog 1\nentry `a` `b` uses bad/name");

		// Assert
		AssertSingle(result, "TX0004 2:23");
	}

	/// <summary>Other characters outside the alphabet are TX0004 too, at their column, and the line is dropped without any other diagnostic.</summary>
	/// <param name="line">The entry line.</param>
	/// <param name="diagnostic">The expected diagnostic.</param>
	[Theory]
	[InlineData("entry `a` `b` uses t = x", "TX0004 2:22")]
	[InlineData("entry `a` `b` uses a:b", "TX0004 2:21")]
	[InlineData("entry `a` `b` uses caf\u00e9", "TX0004 2:23")]
	public void Parse_CharacterOutsideTheAlphabet_ReportsAtTheCharacter(string line, string diagnostic)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);
		ArgumentNullException.ThrowIfNull(diagnostic);

		// Act
		CatalogParseResult result = Parse("catalog 1\n" + line);

		// Assert
		AssertSingle(result, diagnostic);
	}

	/// <summary>E.TX0009.cat: a second header line is reported at its keyword, and the message names the catalog header.</summary>
	[Fact]
	public void Parse_ETX0009cat_SecondHeader_ReportsDuplicateHeader()
	{
		// Act
		CatalogParseResult result = Parse("catalog 1\ncatalog 1\nentry `a` `b` uses t");

		// Assert
		AssertSingle(result, "TX0009 2:1", "The header 'catalog 1' appears more than once.");
	}

	/// <summary>A second header is reported whatever its version, and the first header stands.</summary>
	[Fact]
	public void Parse_SecondHeaderOfAnotherVersion_IsStillADuplicateHeader()
	{
		// Act
		CatalogParseResult result = Parse("catalog 1\nentry `a` `b` uses t\ncatalog 2");

		// Assert
		AssertSingle(result, "TX0009 3:1");
	}

	/// <summary>Extra tokens after the header are reported at the first of them.</summary>
	[Fact]
	public void Parse_ExtraTokensAfterTheHeader_ReportUnexpectedToken()
	{
		// Act
		CatalogParseResult result = Parse("catalog 1 extra\nentry `a` `b` uses t");

		// Assert
		AssertSingle(result, "TX0012 1:11", "Unexpected 'extra'; the line should end here.");
	}

	/// <summary>A pattern in a control-character-free line that is not closed is TX0006 at its opening backtick; the line is dropped.</summary>
	[Fact]
	public void Parse_UnterminatedPattern_ReportsAtTheOpeningBacktick()
	{
		// Act
		CatalogParseResult result = Parse("catalog 1\nentry `a` `b uses t");

		// Assert
		AssertSingle(result, "TX0006 2:11");
	}

	/// <summary>A control character inside a pattern is TX0005 at that character.</summary>
	[Fact]
	public void Parse_ControlCharacterInAPattern_ReportsAtTheCharacter()
	{
		// Act
		CatalogParseResult result = Parse("catalog 1\nentry `a\u0001` `b` uses t");

		// Assert
		AssertSingle(result, "TX0005 2:9");
	}

	/// <summary>A tab inside a pattern is allowed.</summary>
	[Fact]
	public void Parse_TabInAPattern_IsAccepted()
	{
		// Act
		TemplateCatalog catalog = ParseValid("catalog 1\nentry `a\tb` `c` uses t");

		// Assert
		Assert.Equal("a\tb", catalog.Entries[0].PlatformPattern);
	}

	/// <summary>A string literal that is not closed is TX0007 at its opening quote.</summary>
	[Fact]
	public void Parse_UnterminatedString_ReportsAtTheOpeningQuote()
	{
		// Act
		CatalogParseResult result = Parse("catalog 1\nentry `a` `b` uses t \"abc");

		// Assert
		AssertSingle(result, "TX0007 2:22");
	}

	/// <summary>A line that starts with a pattern literal is TX0010 and names the keywords of a catalog, not those of a template.</summary>
	[Fact]
	public void Parse_LineStartingWithALiteral_ReportsExpectedKeyword()
	{
		// Act
		CatalogParseResult result = Parse("catalog 1\n`x`");

		// Assert
		AssertSingle(result, "TX0010 2:1");
		Assert.Contains("catalog", result.Diagnostics[0].Message, StringComparison.Ordinal);
		Assert.Contains("entry", result.Diagnostics[0].Message, StringComparison.Ordinal);
		Assert.DoesNotContain("textextract", result.Diagnostics[0].Message, StringComparison.Ordinal);
	}

	/// <summary>An unknown first word is TX0011, also a keyword of the template language, which a catalog does not have.</summary>
	/// <param name="line">The line.</param>
	/// <param name="word">The word the message names.</param>
	[Theory]
	[InlineData("feild a", "feild")]
	[InlineData("field A `x`", "field")]
	[InlineData("state S", "state")]
	[InlineData("match `x`", "match")]
	[InlineData("uses t", "uses")]
	public void Parse_UnknownKeyword_ReportsUnknownKeyword(string line, string word)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(line);
		ArgumentNullException.ThrowIfNull(word);

		// Act
		CatalogParseResult result = Parse("catalog 1\n" + line);

		// Assert
		AssertSingle(result, "TX0011 2:1", "Unknown keyword '" + word + "'.");
	}

	/// <summary>The diagnostics of a catalog are sorted by line and column, whichever check found them.</summary>
	[Fact]
	public void Parse_SeveralProblems_AreReportedInPositionOrder()
	{
		// Act
		CatalogParseResult result = Parse("catalog 2\nentry `(` `)` uses t\nentry `a`\n\tentry `b` `c` uses bad/name\nunknown");

		// Assert
		AssertRejected(result, "TX2011 1:9", "TX2013 2:7", "TX2013 2:11", "TX2012 3:1", "TX0004 4:24", "TX0011 5:1");
		int[] lines = [.. result.Diagnostics.Select(static diagnostic => diagnostic.Line)];
		Assert.Equal(lines.Order().ToArray(), lines);
	}

	/// <summary>A text that is not a catalog at all gives diagnostics and never an exception.</summary>
	/// <param name="text">The text.</param>
	[Theory]
	[InlineData("`")]
	[InlineData("\"")]
	[InlineData("catalog 1\nentry `a` `b` uses \"x\"")]
	[InlineData("textextract 1\nfield A `x`\nstate S\n  match `{{A}}`")]
	[InlineData("catalog 1 catalog 1")]
	public void Parse_TextThatIsNotACatalog_GivesDiagnosticsWithoutThrowing(string text)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);

		// Act
		CatalogParseResult result = TemplateCatalog.Parse(text);

		// Assert
		Assert.False(result.Succeeded);
		Assert.Null(result.Catalog);
		Assert.NotEmpty(result.Diagnostics);
	}

	/// <summary>The line and the column of a diagnostic of a catalog are 1-based, and the source is null.</summary>
	[Fact]
	public void Parse_Diagnostics_HaveOneBasedPositionsAndNoSource()
	{
		// Act
		CatalogParseResult result = Parse("catalog 2\nentry `(` `)` uses t\nentry `a`");

		// Assert
		Assert.NotEmpty(result.Diagnostics);
		Assert.All(
			result.Diagnostics,
			static diagnostic =>
			{
				Assert.True(diagnostic.Line >= 1);
				Assert.True(diagnostic.Column >= 1);
				Assert.Null(diagnostic.Source);
			});
	}
}
