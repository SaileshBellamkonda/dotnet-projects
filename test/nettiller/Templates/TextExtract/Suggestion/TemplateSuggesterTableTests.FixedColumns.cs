// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Suggestion;

public sealed partial class TemplateSuggesterTableTests
{
	/// <summary>A cell of two words is taken when the header shows where the columns start: the columns are read at those positions, and the text of the suggestion is pinned.</summary>
	[Fact]
	public void Suggest_RowWithASpaceInACell_TakesTheColumnsFromTheHeaderGaps()
	{
		// Arrange
		string sample =
			"Interface              IP-Address      OK? Method Status                Protocol\n"
			+ "GigabitEthernet0/0     10.0.0.1        YES NVRAM  up                    up\n"
			+ "GigabitEthernet0/1     unassigned      YES NVRAM  administratively down down\n"
			+ "GigabitEthernet0/2     10.0.2.1        YES NVRAM  up                    up\n";
		string[] expectedLines =
		[
			"textextract 2",
			"",
			"# Suggested from a sample: one record per row of a table with columns at fixed positions; columns: 6.",
			@"field INTERFACE  `\S(?:.{0,20}\S)?`",
			@"field IP_ADDRESS `\S(?:.{0,13}\S)?`",
			@"field OK         `\S(?:.{0,1}\S)?` as bool",
			@"field METHOD     `\S(?:.{0,4}\S)?`",
			@"field STATUS     `\S(?:.{0,19}\S)?`",
			@"field PROTOCOL   `\S(?:.*\S)?`",
			"",
			"state Start",
			@"  match `\s*Interface\s+IP-Address\s+OK\?\s+Method\s+Status\s+Protocol\s*$` then goto Table",
			"",
			"state Table",
			@"  match `\s*Interface\s+IP-Address\s+OK\?\s+Method\s+Status\s+Protocol\s*$`",
			@"  match `\s*{{INTERFACE}}? *(?<=^.{23}){{IP_ADDRESS}}?(?: *(?<=^.{39})| *$){{OK}}?(?: *(?<=^.{43})| *$){{METHOD}}?(?: *(?<=^.{50})| *$){{STATUS}}?(?: *(?<=^.{72})| *$){{PROTOCOL}}?\s*$` then emit",
			"",
		];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		Assert.Equal(string.Join('\n', expectedLines), suggestion.Source);
		Assert.True(suggestion.ExtractsSample);
		Assert.NotNull(suggestion.Template);
		Assert.Equal([DiagnosticCodes.TX0310], suggestion.Diagnostics.Select(static diagnostic => diagnostic.Code));
		Assert.All(suggestion.Diagnostics, static diagnostic => Assert.Equal(DiagnosticSeverity.Info, diagnostic.Severity));

		IReadOnlyList<ExtractRecord> records = suggestion.Template.Extract(sample, new ExtractOptions { StrictTypes = true }, TestContext.Current.CancellationToken).Records;
		Assert.Equal(3, records.Count);
		Assert.Equal("up", records[0]["STATUS"].Text);
		Assert.Equal("administratively down", records[1]["STATUS"].Text);
		Assert.Equal("down", records[1]["PROTOCOL"].Text);
		Assert.Equal("unassigned", records[1]["IP_ADDRESS"].Text);
		Assert.Equal("NVRAM", records[1]["METHOD"].Text);
		Assert.Equal("GigabitEthernet0/2", records[2]["INTERFACE"].Text);
	}

	/// <summary>An empty cell stays empty instead of taking the value of the next column, and a cell of two words stays in its column.</summary>
	[Fact]
	public void Suggest_RowWithAnEmptyCell_LeavesTheCellEmpty()
	{
		// Arrange
		string sample =
			"Port      Name         Status       Vlan\n"
			+ "Et1       uplink       connected    10\n"
			+ "Et2                    notconnect   20\n"
			+ "Et3       server room  connected    30\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		Assert.True(suggestion.ExtractsSample);
		Assert.NotNull(suggestion.Template);
		Assert.Equal(["PORT", "NAME", "STATUS", "VLAN"], suggestion.Template.FieldNames);
		Assert.Equal([FieldType.Text, FieldType.Text, FieldType.Text, FieldType.Int], SuggestionAssertions.TypesOf(suggestion.Template));

		IReadOnlyList<ExtractRecord> records = suggestion.Template.Extract(sample, cancellationToken: TestContext.Current.CancellationToken).Records;
		Assert.Equal(3, records.Count);
		Assert.Equal(string.Empty, records[1]["NAME"].Text);
		Assert.Equal("notconnect", records[1]["STATUS"].Text);
		Assert.Equal("20", records[1]["VLAN"].Text);
		Assert.Equal("server room", records[2]["NAME"].Text);
		Assert.Equal("connected", records[2]["STATUS"].Text);
	}

	/// <summary>A row that ends early, because its last cells are empty, is taken and leaves them empty.</summary>
	[Fact]
	public void Suggest_RowThatEndsEarly_LeavesTheRemainingCellsEmpty()
	{
		// Arrange
		string sample =
			"Port      Name         Status       Vlan\n"
			+ "Et1       uplink       connected    10\n"
			+ "Et2       lab          notconnect\n"
			+ "Et3                    connected\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		Assert.True(suggestion.ExtractsSample);
		Assert.NotNull(suggestion.Template);
		IReadOnlyList<ExtractRecord> records = suggestion.Template.Extract(sample, cancellationToken: TestContext.Current.CancellationToken).Records;
		Assert.Equal(3, records.Count);
		Assert.Equal("lab", records[1]["NAME"].Text);
		Assert.Equal("notconnect", records[1]["STATUS"].Text);
		Assert.Equal(string.Empty, records[1]["VLAN"].Text);
		Assert.Equal(string.Empty, records[2]["NAME"].Text);
		Assert.Equal("connected", records[2]["STATUS"].Text);
		Assert.Equal(string.Empty, records[2]["VLAN"].Text);
	}

	/// <summary>A cell that runs into the next column is not cut apart: its line is not a row, and the suggestion does not claim to extract the sample.</summary>
	[Fact]
	public void Suggest_CellThatRunsIntoTheNextColumn_DoesNotClaimToExtractTheSample()
	{
		// Arrange
		string sample =
			"Port      Name         Status       Vlan\n"
			+ "Et1       uplink       connected    10\n"
			+ "Et2       a very long name here   notconnect   20\n"
			+ "Et3       server room  connected    30\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		Assert.False(suggestion.ExtractsSample);
		Assert.NotNull(suggestion.Template);
		IReadOnlyList<ExtractRecord> records = suggestion.Template.Extract(sample, cancellationToken: TestContext.Current.CancellationToken).Records;
		Assert.Equal(["Et1", "Et3"], records.Select(static record => record["PORT"].Text));
	}

	/// <summary>A line of one cell between the rows is no row, but the row rule takes it as a record of its own, so the suggestion does not claim to extract the sample.</summary>
	[Fact]
	public void Suggest_LineOfOneCellBetweenTheRows_DoesNotClaimToExtractTheSample()
	{
		// Arrange
		string sample =
			"Port      Status       Vlans\n"
			+ "Et1       connected    1, 2\n"
			+ "                       3, 4\n"
			+ "Et2       connected    5, 6\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		Assert.NotNull(suggestion.Template);
		Assert.Equal(["PORT", "STATUS", "VLANS"], suggestion.Template.FieldNames);
		IReadOnlyList<ExtractRecord> records = suggestion.Template.Extract(sample, cancellationToken: TestContext.Current.CancellationToken).Records;
		Assert.Equal(["Et1", string.Empty, "Et2"], records.Select(static record => record["PORT"].Text));
		Assert.False(suggestion.ExtractsSample);
	}

	/// <summary>A header word that follows a single space and that no row starts a value under belongs to the name of the column before it.</summary>
	[Fact]
	public void Suggest_HeaderWordAfterASingleSpaceWithoutValuesUnderIt_BelongsToTheNameBeforeIt()
	{
		// Arrange
		string sample =
			"Port      Serial No.    Description\n"
			+ "Et1       AB12          to the core\n"
			+ "Et2       CD34          spare\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		Assert.True(suggestion.ExtractsSample);
		Assert.NotNull(suggestion.Template);
		Assert.Equal(["PORT", "SERIAL_NO", "DESCRIPTION"], suggestion.Template.FieldNames);
		Assert.Contains(@"  match `\s*Port\s+Serial\s+No\.\s+Description\s*$` then goto Table" + "\n", suggestion.Source, StringComparison.Ordinal);
		Assert.Equal("to the core", suggestion.Template.Extract(sample, cancellationToken: TestContext.Current.CancellationToken).Records[0]["DESCRIPTION"].Text);
	}

	/// <summary>A table that the words of its lines take whole is read by words, also when a column of numbers aligned to the right makes the positions read two columns as one.</summary>
	[Fact]
	public void Suggest_TableThatTheWordsTakeWhole_KeepsTheWordColumns()
	{
		// Arrange
		string sample = "Port      In Out\nEt1       1000 20\nEt2       2000 30\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 2);
		Assert.Equal(["PORT", "IN", "OUT"], template.FieldNames);
	}

	/// <summary>A repeated header and a separator line between the rows of a table with fixed columns are skipped, as in a table of words.</summary>
	[Fact]
	public void Suggest_FixedColumnsWithSeparatorAndRepeatedHeader_SkipsBoth()
	{
		// Arrange
		string sample =
			"Port      Status                 Vlan\n"
			+ "--------  ---------------------  ----\n"
			+ "Et1       administratively down  1\n"
			+ "Port      Status                 Vlan\n"
			+ "Et2       up                     2\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		Assert.True(suggestion.ExtractsSample);
		Assert.NotNull(suggestion.Template);
		Assert.Contains(@"  match `\s*[\-][\-\s]*$`" + "\n", suggestion.Source, StringComparison.Ordinal);
		IReadOnlyList<ExtractRecord> records = suggestion.Template.Extract(sample, cancellationToken: TestContext.Current.CancellationToken).Records;
		Assert.Equal(["Et1", "Et2"], records.Select(static record => record["PORT"].Text));
		Assert.Equal("administratively down", records[0]["STATUS"].Text);
	}

	/// <summary>A line of one cell after the rows, such as a prompt, is not a row of a table with fixed columns.</summary>
	[Fact]
	public void Suggest_PromptAfterTheRowsOfFixedColumns_IsNotARow()
	{
		// Arrange
		string sample =
			"Port      Status                 Vlan\n"
			+ "Et1       administratively down  1\n"
			+ "switch#\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		Assert.True(suggestion.ExtractsSample);
		Assert.NotNull(suggestion.Template);
		Assert.Single(suggestion.Template.Extract(sample, cancellationToken: TestContext.Current.CancellationToken).Records);
	}

	/// <summary>Where a sample has two headers with gaps, the one whose block holds more rows is the table.</summary>
	[Fact]
	public void Suggest_TwoTablesWithGaps_TakesTheHeaderWithTheLargerBlock()
	{
		// Arrange
		string sample =
			"Slot      Card name\n"
			+ "one       supervisor card\n"
			+ "\n"
			+ "Port      Description          Vlan\n"
			+ "Et1       to the core          1\n"
			+ "Et2       to the edge          2\n"
			+ "Et3                            3\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		Assert.True(suggestion.ExtractsSample);
		Assert.NotNull(suggestion.Template);
		Assert.Equal(["PORT", "DESCRIPTION", "VLAN"], suggestion.Template.FieldNames);
		Assert.Equal(3, suggestion.Template.Extract(sample, cancellationToken: TestContext.Current.CancellationToken).Records.Count);
	}

	/// <summary>A header whose next line is not a row of its columns is no table with fixed columns.</summary>
	[Fact]
	public void Suggest_HeaderWhoseNextLineIsNoRow_IsNotATableWithFixedColumns()
	{
		// Arrange
		string sample = "Note   below\nSome prose that does not fit\nabc    def ghi\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 3);
		Assert.Contains("field LINE ", suggestion.Source, StringComparison.Ordinal);
	}

	/// <summary>Columns are read at positions only where the text has no tab, because the position of a character after a tab is not the position of its column.</summary>
	/// <param name="sample">The sample: a header or a row that holds tabs.</param>
	[Theory]
	[InlineData("Name\t\tNote\nabcd  a b\n")]
	[InlineData("Name  Note\nabcd\t\ta b\n")]
	public void Suggest_TabsInTheHeaderOrTheRow_AreNotReadAtPositions(string sample)
	{
		// Arrange
		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 2);
		Assert.Contains("field LINE ", suggestion.Source, StringComparison.Ordinal);
	}

	/// <summary>Lines that hold a key, a sign and a value stay key and value lines also under a line that reads like a header with gaps.</summary>
	[Fact]
	public void Suggest_KeyAndValueLinesUnderALabelLine_AreNotRowsOfFixedColumns()
	{
		// Arrange
		string sample = "Port      Information\nName:     ether one\nStatus:   link up\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 1);
		Assert.Equal(["NAME", "STATUS"], template.FieldNames);
	}

	/// <summary>A line between the rows that has the cells of no row, such as a row with an empty cell in text separated by tabs, makes the suggestion say that it does not extract the sample, and the header above it is not taken for a row's partner.</summary>
	[Fact]
	public void Suggest_RowWithAnEmptyCellAmongTabs_DoesNotClaimToExtractTheSample()
	{
		// Arrange
		string sample = "Name\tSize\tUsed\nfoo\t100\t\nbar\t200\t50\nbaz\t300\t70\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		Assert.False(suggestion.ExtractsSample);
		Assert.NotNull(suggestion.Template);
	}

	/// <summary>Text after the last row, such as a prompt or a total, is not a line of the table, so it does not stop the suggestion from claiming the sample.</summary>
	[Fact]
	public void Suggest_TextAfterTheLastRow_StillExtractsTheSample()
	{
		// Arrange
		string sample = "Port Status Vlan\nEt1 up 10\nEt2 down 20\nTotal of 2 ports shown\nswitch#\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 2);
	}

	/// <summary>A header whose words have digits is still the header when the rows below it hold plain numbers where the header holds words, and a word that starts with a digit gets a name that the engine accepts.</summary>
	[Fact]
	public void Suggest_HeaderWordsWithDigits_NamesTheColumnsFromTheHeader()
	{
		// Arrange
		string sample = "Port 5min 1min Status\nEt1 0.50 0.25 up\nEt2 1.00 0.75 down\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 2);
		Assert.Equal(["PORT", "_5MIN", "_1MIN", "STATUS"], template.FieldNames);
		Assert.Contains(@"  match `\s*Port\s+5min\s+1min\s+Status\s*$` then goto Table" + "\n", suggestion.Source, StringComparison.Ordinal);
	}

	/// <summary>A first line with a plain number in a cell is a row, not a header, so the columns are named by position.</summary>
	[Fact]
	public void Suggest_FirstLineWithANumericCell_IsARowAndNotAHeader()
	{
		// Arrange
		string sample = "eth0 1500 up\neth1 9000 down\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 2);
		Assert.Contains("field COLUMN_1 ", suggestion.Source, StringComparison.Ordinal);
	}

	/// <summary>A first line whose words have letters and digits, over rows of words, is a row: no number stands under a word with a digit, so it is not taken for a header.</summary>
	[Fact]
	public void Suggest_FirstLineWithAlphanumericWordsOverWords_IsARowAndNotAHeader()
	{
		// Arrange
		string sample = "Et1 up\nEt2 down\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 2);
		Assert.Contains("field COLUMN_1 ", suggestion.Source, StringComparison.Ordinal);
		Assert.Contains("field COLUMN_2 ", suggestion.Source, StringComparison.Ordinal);
	}

	/// <summary>A first line of punctuation is not names, and a row with letters and digits below a word with a digit is not a plain number: both keep every line a row.</summary>
	/// <param name="sample">The sample.</param>
	[Theory]
	[InlineData("!! ??\nEt1 up\nEt2 down\n")]
	[InlineData("Port 5min Status\nEt1 10G up\nEt2 40G down\n")]
	public void Suggest_FirstLineThatIsNotAHeader_IsARow(string sample)
	{
		// Arrange
		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 3);
		Assert.Contains("field COLUMN_1 ", suggestion.Source, StringComparison.Ordinal);
	}
}
