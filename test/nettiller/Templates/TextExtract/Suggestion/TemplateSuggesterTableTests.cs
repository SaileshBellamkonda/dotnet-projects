// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Suggestion;

/// <summary>
/// Tests of the table shapes: where the header is, what the columns are called, what the rules skip, and which cells get which type.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class TemplateSuggesterTableTests
{
	/// <summary>A header line above a separator line is the header of the rows below the separator, and the separator is skipped by a rule of its own.</summary>
	[Fact]
	public void Suggest_HeaderAboveSeparator_UsesTheHeaderWordsAndSkipsTheSeparator()
	{
		// Arrange
		string sample = SuggestionSamples.SEPARATED_TABLE;

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 2);
		Assert.Equal(["PORT", "STATUS", "VLAN"], template.FieldNames);
		Assert.Equal([FieldType.Text, FieldType.Text, FieldType.Int], SuggestionAssertions.TypesOf(template));
		Assert.Contains(@"  match `\s*Port\s+Status\s+Vlan\s*$`" + "\n", suggestion.Source, StringComparison.Ordinal);
		Assert.Contains(@"  match `\s*[\-][\-\s]*$`" + "\n", suggestion.Source, StringComparison.Ordinal);
		Assert.Equal("down", template.Extract(sample, cancellationToken: TestContext.Current.CancellationToken).Records[1]["STATUS"].Text);
	}

	/// <summary>Two separator characters make a character class of both in the separator rule.</summary>
	[Fact]
	public void Suggest_SeparatorsOfTwoKinds_SkipsBoth()
	{
		// Arrange
		string sample = "Port Status Vlan\n==== ====== ====\nEt1 up 10\nEt2 down 20\n---- ------ ----\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 2);
		Assert.Contains(@"  match `\s*[\-=][\-=\s]*$`" + "\n", suggestion.Source, StringComparison.Ordinal);
	}

	/// <summary>Rows without a header line are suggested with generated column names and no header rule.</summary>
	[Fact]
	public void Suggest_TableWithoutHeader_NamesTheColumnsByPosition()
	{
		// Arrange
		string sample = SuggestionSamples.HEADERLESS_TABLE;

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 2);
		Assert.Equal(["COLUMN_1", "COLUMN_2", "COLUMN_3"], template.FieldNames);
		Assert.Equal([FieldType.Text, FieldType.Text, FieldType.Int], SuggestionAssertions.TypesOf(template));
		Assert.Equal(1, Count(suggestion.Source, "  match `"));
	}

	/// <summary>A header whose words are all letters but whose rows hold no digit is not told from a row, so no header is taken and the first line is a record.</summary>
	[Fact]
	public void Suggest_HeaderLikeRowsWithoutDigits_TreatsEveryLineAsARow()
	{
		// Arrange
		string sample = "Name Status\nalpha up\nbeta down\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 3);
		Assert.Equal(["COLUMN_1", "COLUMN_2"], template.FieldNames);
	}

	/// <summary>A single line of cells is not a table: there is no second row and no header to tell it from text.</summary>
	[Fact]
	public void Suggest_SingleRowWithoutHeader_IsNotATable()
	{
		// Arrange
		string sample = "Et1 up 10\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 1);
		Assert.Contains("field LINE ", suggestion.Source, StringComparison.Ordinal);
	}

	/// <summary>A header followed by one row is a table, because the header tells the shape.</summary>
	[Fact]
	public void Suggest_HeaderAndSingleRow_IsATable()
	{
		// Arrange
		string sample = "Port Status Vlan\nEt1 up 10\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 1);
		Assert.Equal(["PORT", "STATUS", "VLAN"], template.FieldNames);
	}

	/// <summary>Repeated names get a numeric suffix, a header word without a letter gets a positional name, and long names are cut.</summary>
	[Fact]
	public void Suggest_AwkwardHeaderWords_GivesUniqueValidNames()
	{
		// Arrange
		string longWord = new('a', 60);
		string sample = $"# Status Status {longWord} Größe\n1 a b c d\n2 e f g h\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 2);
		Assert.Equal(["COLUMN_1", "STATUS", "STATUS_2", new string('A', 40), "GR_E"], template.FieldNames);
	}

	/// <summary>Header words with regular-expression characters, a backtick and a control character are written so that the header rule matches the header.</summary>
	[Fact]
	public void Suggest_HeaderWordsWithSpecialCharacters_EscapesThem()
	{
		// Arrange
		string sample = "Rate(Mb/s) Don`t \u001b[mName\n10 abc r1\n20 def r2\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 2);
		Assert.Equal(["RATE_MB_S", "DON_T", "MNAME"], template.FieldNames);
		Assert.Contains(@"  match `\s*Rate\(Mb/s\)\s+Don``t\s+\u001B\[mName\s*$`" + "\n", suggestion.Source, StringComparison.Ordinal);
	}

	/// <summary>Phrases that are separated by two or more spaces form the header words when the header has another number of words than a row has cells, whatever the indentation of the header.</summary>
	[Fact]
	public void Suggest_HeaderWithPhrasesSplitByWideGaps_UsesThePhrasesAsNames()
	{
		// Arrange
		string sample = "  Serial No.   Mac address   Port\nA1   dc8c.5322.19c6   3\nA2   dc8c.aaa0.1b77   4\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 2);
		Assert.Equal(["SERIAL_NO", "MAC_ADDRESS", "PORT"], template.FieldNames);
		Assert.Equal([FieldType.Text, FieldType.Mac, FieldType.Int], SuggestionAssertions.TypesOf(template));
	}

	/// <summary>A header whose phrases do not number the cells of a row is no header: the generated names are used and the line is not a row.</summary>
	[Fact]
	public void Suggest_HeaderThatCannotBeMappedToTheCells_IsIgnored()
	{
		// Arrange
		string sample = "Serial No.   Mac address\nA1 dc8c.5322.19c6 3\nA2 dc8c.aaa0.1b77 4\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 2);
		Assert.Equal(["COLUMN_1", "COLUMN_2", "COLUMN_3"], template.FieldNames);
	}

	/// <summary>A header line that is itself a row of the run, and the same header repeated further down, are consumed by the header rule and are not records.</summary>
	[Fact]
	public void Suggest_HeaderRepeatedBetweenRows_IsNotARecord()
	{
		// Arrange
		string sample = "Port Status Vlan\nEt1 up 10\nEt2 down 20\n\nPort Status Vlan\nEt3 up 30\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 3);
		Assert.Equal("Et3", template.Extract(sample, cancellationToken: TestContext.Current.CancellationToken).Records[2]["PORT"].Text);
	}

	/// <summary>Where two runs of rows tie, the one with more columns is chosen, and the rows of the other run are not records.</summary>
	[Fact]
	public void Suggest_TwoRunsOfTheSameLength_ChoosesTheWiderTable()
	{
		// Arrange
		string sample = "a b\nc d\n\ne f g\nh i j\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 2);
		Assert.Equal(3, template.FieldNames.Count);
	}

	/// <summary>Where two runs of the same length have the same width, the earlier one decides the header; the header of the later run is then a row like any other line of that width.</summary>
	[Fact]
	public void Suggest_TwoRunsOfTheSameLengthAndWidth_TakesTheHeaderOfTheEarlierOne()
	{
		// Arrange
		string sample = "Alpha Beta\nx1 y\nx2 z\n\nGamma Delta\nu1 v\nu2 w\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 5);
		Assert.Equal(["ALPHA", "BETA"], template.FieldNames);
	}

	/// <summary>A header that is repeated below its own separator is no table: nothing but the header is left for rows.</summary>
	[Fact]
	public void Suggest_RunOfRepeatedHeaders_FallsBackToLines()
	{
		// Arrange
		string sample = "Port Status\n---- ------\nPort Status\nPort Status\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 4);
		Assert.Contains("field LINE ", suggestion.Source, StringComparison.Ordinal);
	}

	/// <summary>A table with more columns than a row rule can hold is not suggested as a table.</summary>
	[Fact]
	public void Suggest_TableWiderThanTheLimit_FallsBackToLines()
	{
		// Arrange
		string row = string.Join(' ', Enumerable.Range(0, 65).Select(static index => "c" + index.ToString(CultureInfo.InvariantCulture)));
		string sample = row + "\n" + row + "\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 2);
		Assert.Contains("field LINE ", suggestion.Source, StringComparison.Ordinal);
	}

	/// <summary>One column of each type that can be inferred gets that type, and a column that fits none stays text.</summary>
	[Fact]
	public void Suggest_ColumnsOfEveryType_InfersTheNarrowestTypeOfEach()
	{
		// Arrange
		string sample = SuggestionSamples.TYPED_TABLE;

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 2);
		FieldType[] expected =
		[
			FieldType.Bool,
			FieldType.Int,
			FieldType.UInt,
			FieldType.Bytes,
			FieldType.IPv6,
			FieldType.Mac,
			FieldType.Duration,
			FieldType.IPv4,
			FieldType.Text,
		];
		Assert.Equal(expected, SuggestionAssertions.TypesOf(template));

		ExtractRecord record = template.Extract(sample, cancellationToken: TestContext.Current.CancellationToken).Records[0];
		Assert.True(record["FLAG"].TryGetBoolean(out bool flag));
		Assert.True(flag);
		Assert.True(record["BIG"].TryGetUInt64(out ulong big));
		Assert.Equal(ulong.MaxValue, big);
		Assert.True(record["SIZE"].TryGetUInt64(out ulong size));
		Assert.Equal(10_240UL, size);
		Assert.Equal("2001:db8::1", record["IPSIX"].Canonical);
		Assert.True(record["TIME"].TryGetTimeSpan(out TimeSpan time));
		Assert.Equal(TimeSpan.FromMinutes(90), time);
	}

	/// <summary>A column of two or three characters gets a field pattern of at most one or two characters.</summary>
	/// <param name="sample">The sample.</param>
	/// <param name="expectedField">The line of the first field.</param>
	[Theory]
	[InlineData("A Bb    Notes\nx yz    two words\nq       text here\n", @"field A     `\S`")]
	[InlineData("Aa B    Notes\nxx y    two words\nqq      text here\n", @"field AA    `\S\S?`")]
	public void Suggest_NarrowColumns_BoundsTheFieldPattern(string sample, string expectedField)
	{
		// Arrange
		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		Assert.True(suggestion.ExtractsSample);
		Assert.Contains(expectedField + "\n", suggestion.Source, StringComparison.Ordinal);
	}

	/// <summary>A row that ends before a column that follows a single space leaves it empty, and the column is still found from the other rows.</summary>
	[Fact]
	public void Suggest_RowShorterThanANarrowColumn_LeavesItEmpty()
	{
		// Arrange
		string sample = "Name      Up To\nalpha     1  2\nbeta      3\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		Assert.True(suggestion.ExtractsSample);
		Assert.NotNull(suggestion.Template);
		Assert.Equal(["NAME", "UP", "TO"], suggestion.Template.FieldNames);
		IReadOnlyList<ExtractRecord> records = suggestion.Template.Extract(sample, cancellationToken: TestContext.Current.CancellationToken).Records;
		Assert.Equal(2, records.Count);
		Assert.Equal("3", records[1]["UP"].Text);
		Assert.Equal(string.Empty, records[1]["TO"].Text);
	}

	/// <summary>A table read by words that holds more rows than the one read at positions is the table of the sample.</summary>
	[Fact]
	public void Suggest_LargerTableOfWords_WinsOverASmallerOneAtPositions()
	{
		// Arrange
		string sample = "Port      Description\nEt1       to the core\n\nVlan Name State\n10 users up\n20 voice up\n30 guest down\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 3);
		Assert.Equal(["VLAN", "NAME", "STATE"], template.FieldNames);
	}

	/// <summary>A header of forty columns is read at positions, one of forty-one is not, and a line of more than a hundred and twenty-eight words is no header.</summary>
	/// <param name="columns">The number of columns of the header.</param>
	/// <param name="readAtPositions">Whether the columns are read at positions.</param>
	[Theory]
	[InlineData(40, true)]
	[InlineData(41, false)]
	[InlineData(129, false)]
	public void Suggest_HeaderOfManyColumns_IsReadAtPositionsOnlyWithinTheLimits(int columns, bool readAtPositions)
	{
		// Arrange
		string[] names = [.. Enumerable.Range(0, columns).Select(static index => new string([(char)('a' + (index / 26)), (char)('a' + (index % 26))]))];
		string header = string.Concat(names.Select(static name => name.PadRight(4))).TrimEnd();
		string row = string.Concat(names.Select(static (_, index) => (index == 1 ? "x y" : "x").PadRight(4))).TrimEnd();
		string sample = header + "\n" + row + "\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		Assert.Equal(readAtPositions, suggestion.Source.Contains("at fixed positions", StringComparison.Ordinal));
		Assert.Equal(readAtPositions ? columns : 1, suggestion.Template?.Fields.Count);
	}

	/// <summary>Only the first eight lines that read like a header with gaps are tried.</summary>
	/// <param name="earlier">The number of such lines in front of the table.</param>
	/// <param name="readAtPositions">Whether the table is read at positions.</param>
	[Theory]
	[InlineData(7, true)]
	[InlineData(8, false)]
	public void Suggest_ManyLinesThatReadLikeHeaders_TriesTheFirstEight(int earlier, bool readAtPositions)
	{
		// Arrange
		string preface = string.Concat(Enumerable.Range(0, earlier).Select(static index => "H" + (char)('a' + index) + "  x\nabcdefgh\n"));
		string sample = preface + "Port      Status                 Vlan\nEt1       administratively down  1\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		Assert.Equal(readAtPositions, suggestion.Source.Contains("at fixed positions", StringComparison.Ordinal));
	}

	private static int Count(string text, string part)
	{
		int count = 0;
		for (int index = text.IndexOf(part, StringComparison.Ordinal); index >= 0; index = text.IndexOf(part, index + part.Length, StringComparison.Ordinal))
		{
			count++;
		}

		return count;
	}

	/// <summary>A line that reads as key and value between the rows of a table read by words is no row, but the row rule takes it as a record of its own, so the suggestion does not claim to extract the sample.</summary>
	[Fact]
	public void Suggest_KeyAndValueLineBetweenTheRowsOfAWordTable_DoesNotClaimToExtractTheSample()
	{
		// Arrange
		string sample =
			"NAME STATE MTU\n"
			+ "eth0 up 1500\n"
			+ "Total: 3 ports\n"
			+ "eth1 up 9000\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		Assert.NotNull(suggestion.Template);
		Assert.Equal(["NAME", "STATE", "MTU"], suggestion.Template.FieldNames);
		IReadOnlyList<ExtractRecord> records = suggestion.Template.Extract(sample, cancellationToken: TestContext.Current.CancellationToken).Records;
		Assert.Equal(["eth0", "Total:", "eth1"], records.Select(static record => record["NAME"].Text));
		Assert.False(suggestion.ExtractsSample);
	}
}
