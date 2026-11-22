// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.Apps.Cli.TextExtract.Import.Index.IndexImportSupport;

namespace GoldBull.Apps.Cli.TextExtract.Import.Index;

/// <summary>
/// Tests of the layout of the catalog output (sections 3.5, 3.7 and 3.1 of docs/dev/textextract/converter-spec.md): comments with their blanks removed, blank lines,
/// the line terminators of the legacy text, the byte-order mark, the final line feed and the lines that end the file.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class IndexImportLayoutTests
{
	private const string ENTRY = "x.textfsm, .*, p, c";

	private const string ENTRY_OUT = "entry `p` `c` uses x";

	/// <summary>Comment lines of a legacy index and the comment each becomes: leading and trailing blanks removed, the text inside kept.</summary>
	public static TheoryData<string, string> Comments => new()
	{
		{ "# plain", "# plain" },
		{ "   # indented", "# indented" },
		{ "\t# tab indented", "# tab indented" },
		{ "# trailing blanks \t ", "# trailing blanks" },
		{ "  #   both   ", "#   both" },
		{ "#", "#" },
		{ " \t#\t ", "#" },
		{ "# inner\ttab", "# inner\ttab" },
		{ "#no space", "#no space" },
		{ "# a # b", "# a # b" },
		{ "# caf\u00E9 \u4E2D\u6587", "# caf\u00E9 \u4E2D\u6587" },
		{ "# x, y, z", "# x, y, z" },
		{ "# `backtick`", "# `backtick`" },
		{ "  # pq[[rst]] in a comment", "# pq[[rst]] in a comment" },
	};

	/// <summary>Line terminators of a legacy text.</summary>
	public static TheoryData<string> Terminators => new() { "\n", "\r\n", "\r" };

	/// <summary>A comment after the header keeps its text and loses the blanks around it.</summary>
	/// <param name="comment">The legacy comment line.</param>
	/// <param name="expected">The comment in the output.</param>
	[Theory]
	[MemberData(nameof(Comments))]
	public void Convert_CommentAfterTheHeader_LosesTheBlanksAroundIt(string comment, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(comment);
		ArgumentNullException.ThrowIfNull(expected);
		string legacy = HEADER_LINE + "\n" + comment + "\n" + ENTRY + "\n";

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, "catalog 1\n\n" + expected + "\n" + ENTRY_OUT + "\n");
	}

	/// <summary>A comment before the header is treated the same way.</summary>
	/// <param name="comment">The legacy comment line.</param>
	/// <param name="expected">The comment in the output.</param>
	[Theory]
	[MemberData(nameof(Comments))]
	public void Convert_CommentBeforeTheHeader_LosesTheBlanksAroundIt(string comment, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(comment);
		ArgumentNullException.ThrowIfNull(expected);
		string legacy = comment + "\n" + HEADER_LINE + "\n" + ENTRY + "\n";

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, "catalog 1\n\n" + expected + "\n" + ENTRY_OUT + "\n");
	}

	/// <summary>A comment between two entries stays between them.</summary>
	[Fact]
	public void Convert_CommentBetweenEntries_StaysBetweenThem()
	{
		// Arrange
		string legacy = HEADER_LINE + "\n" + ENTRY + "\n  # between\ny.textfsm, .*, q, d\n";

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, "catalog 1\n\n" + ENTRY_OUT + "\n# between\nentry `q` `d` uses y\n");
	}

	/// <summary>A line of blanks becomes an empty line; the number of blank lines is kept.</summary>
	/// <param name="blank">The blank line.</param>
	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("\t")]
	[InlineData("  \t  ")]
	public void Convert_BlankLine_BecomesAnEmptyLine(string blank)
	{
		// Arrange
		string legacy = HEADER_LINE + "\n" + blank + "\n" + blank + "\n" + ENTRY + "\n" + blank + "\n";

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, "catalog 1\n\n\n\n" + ENTRY_OUT + "\n\n");
	}

	/// <summary>An index that ends in blank lines ends the output with the same number of empty lines (no extra one).</summary>
	[Fact]
	public void Convert_TrailingBlankLines_AreKeptAndNoneIsAdded()
	{
		// Arrange
		string legacy = HEADER_LINE + "\n" + ENTRY + "\n\n\n";

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, "catalog 1\n\n" + ENTRY_OUT + "\n\n\n");
	}

	/// <summary>A last line without a terminator is written with the final line feed.</summary>
	/// <param name="last">The last legacy line, without a terminator.</param>
	/// <param name="expected">The last output line.</param>
	[Theory]
	[InlineData(ENTRY, ENTRY_OUT)]
	[InlineData("  # last", "# last")]
	[InlineData("   ", "")]
	public void Convert_LastLineWithoutATerminator_GetsTheFinalLineFeed(string last, string expected)
	{
		// Arrange
		string legacy = HEADER_LINE + "\n" + last;

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, "catalog 1\n\n" + expected + "\n");
	}

	/// <summary>The legacy text may end its lines with LF, CR LF or a lone CR, with or without a final terminator; the output does not depend on it.</summary>
	/// <param name="terminator">The line terminator.</param>
	[Theory]
	[MemberData(nameof(Terminators))]
	public void Convert_LineTerminators_DoNotChangeTheOutput(string terminator)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(terminator);
		string[] lines = ["# top", HEADER_LINE, string.Empty, ENTRY, " # inner ", "y.textfsm:z.textfsm, .*^, q, d[[e]]", "   ", "# end"];
		string withFinal = string.Join(terminator, lines) + terminator;
		string withoutFinal = string.Join(terminator, lines);
		const string EXPECTED = "catalog 1\n\n# top\n\nentry `p` `c` uses x\n# inner\nentry `q` `d(e)?` uses y, z\n\n# end\n";

		// Act
		ImportResult first = ConvertIndex(withFinal);
		ImportResult second = ConvertIndex(withoutFinal);

		// Assert
		AssertConverted(first, EXPECTED);
		AssertConverted(second, EXPECTED);
	}

	/// <summary>A text that mixes the three terminators is split at each of them.</summary>
	[Fact]
	public void Convert_MixedLineTerminators_AreEachALineEnd()
	{
		// Arrange
		string legacy = "# a\r\n" + HEADER_LINE + "\r" + ENTRY + "\n# b\r\r\n";

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, "catalog 1\n\n# a\n" + ENTRY_OUT + "\n# b\n\n");
	}

	/// <summary>A final CR LF is one terminator, not a terminator and an empty line.</summary>
	[Fact]
	public void Convert_FinalCarriageReturnLineFeed_DoesNotStartAnotherLine()
	{
		// Arrange
		string legacy = HEADER_LINE + "\r\n" + ENTRY + "\r\n";

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, "catalog 1\n\n" + ENTRY_OUT + "\n");
	}

	/// <summary>A leading byte-order mark is dropped, whatever the first line is, and is not written.</summary>
	/// <param name="first">The first legacy line.</param>
	/// <param name="expected">The first output line after the blank line of the header.</param>
	[Theory]
	[InlineData("# first", "# first")]
	[InlineData("", "")]
	public void Convert_ByteOrderMark_IsDroppedAndNotWritten(string first, string expected)
	{
		// Arrange
		string legacy = "\uFEFF" + first + "\n" + HEADER_LINE + "\n" + ENTRY + "\n";

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, "catalog 1\n\n" + expected + "\n" + ENTRY_OUT + "\n");
		Assert.DoesNotContain('\uFEFF', result.Text!);
	}

	/// <summary>An entry line is read with blanks in front of it.</summary>
	[Fact]
	public void Convert_IndentedEntryLine_IsAnEntry()
	{
		// Arrange
		string legacy = HEADER_LINE + "\n   \t" + ENTRY + "  \n";

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, "catalog 1\n\n" + ENTRY_OUT + "\n");
	}

	/// <summary>Non-ASCII text in a comment and in a pattern is kept as it is.</summary>
	[Fact]
	public void Convert_NonAsciiText_IsKept()
	{
		// Arrange
		string legacy = HEADER_LINE + "\n# na\u00EFve \U0001F600\nx.textfsm, .*, p\u00E9, c\u00FC\n";

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		AssertConverted(result, "catalog 1\n\n# na\u00EFve \U0001F600\nentry `p\u00E9` `c\u00FC` uses x\n");
	}

	/// <summary>The output has no carriage return, no trailing blank on a line and no tab outside comment text.</summary>
	[Fact]
	public void Convert_Output_HasNoCarriageReturnTrailingBlankOrTabOutsideComments()
	{
		// Arrange
		string legacy = "  # c \t\r\n" + HEADER_LINE + "  \r\n \t\r\n\t" + ENTRY + " \t\r\n";

		// Act
		ImportResult result = ConvertIndex(legacy);

		// Assert
		string text = Assert.IsType<string>(result.Text);
		Assert.DoesNotContain('\r', text);
		foreach (string line in SplitLines(text))
		{
			Assert.Equal(line.TrimEnd(' ', '\t'), line);
			if (!line.StartsWith('#'))
			{
				Assert.DoesNotContain('\t', line);
			}
		}
	}
}
