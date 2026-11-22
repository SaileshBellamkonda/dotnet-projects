// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Index.IndexImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Index;

/// <summary>
/// Tests of the column header line of a legacy index (section 6.5 and sections 2 and 3.5 of docs/dev/textextract/converter-spec.md): which line is the header, how it is compared,
/// what is reported when it is missing, and that the line is consumed and dropped.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class IndexImportHeaderTests
{
	private const string EMPTY_CATALOG = "catalog 1\n\n";

	private const string ONE_ENTRY_CATALOG = "catalog 1\n\nentry `p` `c` uses x\n";

	/// <summary>Header lines that are accepted: the comparison ignores blanks and case.</summary>
	public static TheoryData<string> AcceptedHeaders => new()
	{
		"Template, Hostname, Platform, Command",
		"template, hostname, platform, command",
		"TEMPLATE, HOSTNAME, PLATFORM, COMMAND",
		"Template,Hostname,Platform,Command",
		"  Template ,  Hostname  ,\tPlatform\t,  Command  ",
		"TeMpLaTe,hOsTnAmE , pLaTfOrM,cOmMaNd",
	};

	/// <summary>First lines that are not the header.</summary>
	public static TheoryData<string> RejectedHeaders => new()
	{
		"Template, Hostname, Platform",
		"Template, Hostname, Platform, Command, Extra",
		"Hostname, Template, Platform, Command",
		"Template Hostname Platform Command",
		"Template, Hostname, Platform, Commands",
		"Template, Hostname, Platform, Comman",
		"x.textfsm, .*, p, c",
	};

	/// <summary>A header with another case or other blanks is accepted, dropped, and the entry after it converted.</summary>
	/// <param name="header">The header line.</param>
	[Theory]
	[MemberData(nameof(AcceptedHeaders))]
	public void Convert_HeaderWithAnotherCaseOrBlanks_IsAcceptedAndDropped(string header)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(header);
		string legacy = header + "\nx.textfsm, .*, p, c\n";

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, ONE_ENTRY_CATALOG);
	}

	/// <summary>
	/// The header is compared ignoring every blank, spaces and tabs, wherever it stands (section 3.5 of docs/dev/textextract/converter-spec.md): a blank inside a word of the
	/// header is ignored too, and the line is accepted without a diagnostic.
	/// </summary>
	/// <param name="header">The header line.</param>
	[Theory]
	[InlineData("Tem plate , Host name, Platform, Command")]
	[InlineData("Te\tmplate,Hostname,Plat form,Comm and")]
	public void Convert_HeaderWithABlankInsideAWord_IsAcceptedAndDropped(string header)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(header);
		string legacy = header + "\nx.textfsm, .*, p, c\n";

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, ONE_ENTRY_CATALOG);
	}

	/// <summary>A first line that is not the header is TX3101 at its line, whatever the entry lines after it hold.</summary>
	/// <param name="first">The first line.</param>
	[Theory]
	[MemberData(nameof(RejectedHeaders))]
	public void Convert_FirstLineThatIsNotTheHeader_FailsWithTX3101AtThatLine(string first)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(first);
		string legacy = first + "\nx.textfsm, .*, p, c\n";

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3101 1:1");
	}

	/// <summary>An empty index is TX3101 at 1:1, not an exception (section 2 of docs/dev/textextract/converter-spec.md).</summary>
	[Fact]
	public void Convert_EmptyText_FailsWithTX3101AtOneOne()
	{
		// Act
		ImportResult result = ConvertIndex(string.Empty);

		// Assert
		AssertRejected(result, "TX3101 1:1");
	}

	/// <summary>A text of blank lines only has no header; TX3101 at 1:1.</summary>
	/// <param name="blank">The text.</param>
	[Theory]
	[InlineData("\n")]
	[InlineData("\n\n  \n")]
	[InlineData(" \t \r\n\t\r\n")]
	[InlineData("   ")]
	public void Convert_OnlyBlankLines_FailsWithTX3101AtOneOne(string blank)
	{
		// Act
		ImportResult result = ConvertIndex(blank);

		// Assert
		AssertRejected(result, "TX3101 1:1");
	}

	/// <summary>Several comments and blank lines and nothing else: TX3101 at 1:1 (there is no line to point at).</summary>
	[Fact]
	public void Convert_OnlyCommentsAndBlankLines_FailsWithTX3101AtOneOne()
	{
		// Arrange
		string legacy = "# one\n\n   # two\n\n";

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3101 1:1");
	}

	/// <summary>Blank and comment lines may precede the header; the error points at the first line that is neither.</summary>
	[Fact]
	public void Convert_CommentsAndBlankLinesBeforeAWrongHeader_PointAtTheFirstSignificantLine()
	{
		// Arrange
		string legacy = Legacy(
			"# one\r\n" +
			"\r\n" +
			"  # two\r\n" +
			"Template, Platform, Command\r\n" +
			"x.textfsm, .*, p, c");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3101 4:1");
	}

	/// <summary>Comments and blank lines before the header are kept, in order, and only the header line is dropped.</summary>
	[Fact]
	public void Convert_CommentsAndBlankLinesBeforeTheHeader_AreKeptAndTheHeaderIsDropped()
	{
		// Arrange
		string legacy = Legacy(
			"# one\r\n" +
			"\r\n" +
			"  # two\r\n" +
			"Template, Hostname, Platform, Command\r\n" +
			"x.textfsm, .*, p, c");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, Legacy("""
			catalog 1

			# one

			# two
			entry `p` `c` uses x
			"""));
	}

	/// <summary>An index that holds only its header converts to a catalog with no entry.</summary>
	[Fact]
	public void Convert_HeaderOnly_ProducesACatalogWithoutEntries()
	{
		// Act
		ImportResult result = ConvertIndex(HEADER_LINE + "\n");

		// Assert
		AssertConverted(result, EMPTY_CATALOG);
		Assert.Empty(TemplateCatalog.Parse(result.Text!).Catalog!.Entries);
	}

	/// <summary>The line taken for the header is consumed, so the lines after it are entries and are still examined.</summary>
	[Fact]
	public void Convert_AfterAMissingHeader_TheFollowingLinesAreStillExaminedAsEntries()
	{
		// Arrange
		string legacy = Legacy("""
			Template, Hostname, Platform
			x.textfsm, core-.*, p, c
			y.textfsm, .*, p
			""");

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3101 1:1", "TX3103 2:1", "TX3102 3:1");
	}

	/// <summary>A second line that looks like the header is an ordinary entry line: its hostname column is not a match-all pattern.</summary>
	[Fact]
	public void Convert_SecondHeaderLine_IsAnEntryAndItsHostnameIsRefused()
	{
		// Arrange
		string legacy = HEADER_LINE + "\n" + HEADER_LINE + "\n";

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertRejected(result, "TX3103 2:1");
	}

	/// <summary>A header with a leading byte-order mark is still the header; the mark is not written.</summary>
	[Fact]
	public void Convert_ByteOrderMarkBeforeTheHeader_IsDropped()
	{
		// Arrange
		string legacy = "\uFEFF" + HEADER_LINE + "\nx.textfsm, .*, p, c\n";

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, ONE_ENTRY_CATALOG);
		Assert.DoesNotContain('\uFEFF', result.Text!);
	}
}
