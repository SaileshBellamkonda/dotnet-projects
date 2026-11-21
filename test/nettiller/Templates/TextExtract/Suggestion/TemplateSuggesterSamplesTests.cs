// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Suggestion;

/// <summary>
/// Tests of the suggestion for several samples of one command: one template for all of them, types from the values of all of them, and a check that holds only when every sample gives its records.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateSuggesterSamplesTests
{
	private const string PORTS_OF_NUMBERS = "Port Status Vlan\nEt1 up 10\nEt2 down 20\n";

	private const string PORTS_WITH_A_WORD = "Seen at noon\nPort Status Vlan\nEt3 up trunk\n";

	private const string PORTS_WITHOUT_HEADER = "Et3 up 30\nEt4 down 40\n";

	private const string FIXED_PLAIN =
		"Port      Status                 Vlan\n"
		+ "Et1       up                     1\n";

	private const string FIXED_SPACED =
		"Port      Status                 Vlan\n"
		+ "Et2       administratively down  2\n";

	/// <summary>Gets the labels of the samples that one-element lists are compared with.</summary>
	public static TheoryData<string> SingleSamples =>
	new()
	{
		"ospf",
		"words-of-a-cell",
		"repeated-key",
		"free-text",
		"empty",
	};

	/// <summary>A list of one sample gives the suggestion of that sample: the same text, diagnostics and answer.</summary>
	/// <param name="label">Which sample.</param>
	[Theory]
	[MemberData(nameof(SingleSamples))]
	public void Suggest_ListOfOneSample_IsTheSuggestionOfTheSample(string label)
	{
		// Arrange
		string sample = label switch
		{
			"ospf" => SuggestionSamples.Read(SuggestionSamples.OSPF_NEIGHBOR),
			"words-of-a-cell" => FIXED_PLAIN + "Et2       administratively down  2\n",
			"repeated-key" => SuggestionSamples.REPEATED_KEY,
			"free-text" => "System image file is x\n\nBackplane serial FOC1\n",
			"empty" => string.Empty,
			_ => throw new ArgumentOutOfRangeException(nameof(label), label, "Unknown case."),
		};

		// Act
		TemplateSuggestion single = TemplateSuggester.Suggest(sample);
		TemplateSuggestion listed = TemplateSuggester.Suggest([sample]);

		// Assert
		Assert.Equal(single.Source, listed.Source);
		Assert.Equal(single.Diagnostics, listed.Diagnostics);
		Assert.Equal(single.ExtractsSample, listed.ExtractsSample);
	}

	/// <summary>The type of a column comes from the values of every sample, and each sample is extracted with the one template.</summary>
	[Fact]
	public void Suggest_TableInSeveralSamples_TypesFromEveryValueAndExtractsEach()
	{
		// Arrange
		string[] samples = [PORTS_OF_NUMBERS, PORTS_WITH_A_WORD];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(samples);

		// Assert
		Assert.True(suggestion.ExtractsSample);
		Assert.NotNull(suggestion.Template);
		Assert.Empty(suggestion.Diagnostics);
		Assert.Equal(["PORT", "STATUS", "VLAN"], suggestion.Template.FieldNames);
		Assert.Equal([FieldType.Text, FieldType.Text, FieldType.Text], SuggestionAssertions.TypesOf(suggestion.Template));
		Assert.Equal(2, suggestion.Template.Extract(PORTS_OF_NUMBERS, cancellationToken: TestContext.Current.CancellationToken).Records.Count);
		Assert.Equal("trunk", Assert.Single(suggestion.Template.Extract(PORTS_WITH_A_WORD, cancellationToken: TestContext.Current.CancellationToken).Records)["VLAN"].Text);
		Assert.NotNull(TemplateSuggester.Suggest(PORTS_OF_NUMBERS).Template);
		Assert.Contains(@"field VLAN   `\S+` as int" + "\n", TemplateSuggester.Suggest(PORTS_OF_NUMBERS).Source, StringComparison.Ordinal);
	}

	/// <summary>A sample without the header of the table gives no record, so the suggestion does not claim the samples, whichever of them comes first.</summary>
	/// <param name="headerFirst">Whether the sample with the header is the first one.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Suggest_SampleWithoutTheHeader_DoesNotClaimToExtractTheSamples(bool headerFirst)
	{
		// Arrange
		string[] samples = headerFirst ? [PORTS_OF_NUMBERS, PORTS_WITHOUT_HEADER] : [PORTS_WITHOUT_HEADER, PORTS_OF_NUMBERS];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(samples);

		// Assert
		Assert.False(suggestion.ExtractsSample);
		Assert.NotNull(suggestion.Template);
		Assert.Equal(["PORT", "STATUS", "VLAN"], suggestion.Template.FieldNames);
	}

	/// <summary>The header is taken from any sample that has one over rows of the width of the table, not only from the sample with the most rows, so that it is never a record; the sample without it gives no row and no value.</summary>
	/// <param name="mostRows">The sample with the longest run of rows, which has no header.</param>
	/// <param name="withHeader">The sample that has the header.</param>
	[Theory]
	[InlineData("Et1 up 10\nEt2 down 20\nEt3 up 30\nEt4 up 40\n", "Port Status Vlan\nEt5 up 50\n")]
	[InlineData("Et1 up trunk\nEt2 down trunk\nEt3 up trunk\n", "Port Status Vlan\n----------------\nEt5 up 50\n")]
	public void Suggest_HeaderOnlyInASampleWithFewerRows_IsStillTheHeader(string mostRows, string withHeader)
	{
		// Arrange
		string[] samples = [mostRows, withHeader];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(samples);

		// Assert
		Assert.NotNull(suggestion.Template);
		Assert.Equal(["PORT", "STATUS", "VLAN"], suggestion.Template.FieldNames);
		Assert.Equal([FieldType.Text, FieldType.Text, FieldType.Int], SuggestionAssertions.TypesOf(suggestion.Template));
		Assert.Equal("Et5", Assert.Single(suggestion.Template.Extract(withHeader, cancellationToken: TestContext.Current.CancellationToken).Records)["PORT"].Text);
		Assert.Empty(suggestion.Template.Extract(mostRows, cancellationToken: TestContext.Current.CancellationToken).Records);
		Assert.False(suggestion.ExtractsSample);
	}

	/// <summary>A cell of two words in one of the samples makes the columns of all of them be read at the positions of the header.</summary>
	[Fact]
	public void Suggest_CellOfTwoWordsInAnotherSample_ReadsTheColumnsAtPositions()
	{
		// Arrange
		string[] samples = [FIXED_PLAIN, FIXED_SPACED];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(samples);

		// Assert
		Assert.True(suggestion.ExtractsSample);
		Assert.NotNull(suggestion.Template);
		Assert.Equal(["PORT", "STATUS", "VLAN"], suggestion.Template.FieldNames);
		Assert.Equal("up", Assert.Single(suggestion.Template.Extract(FIXED_PLAIN, cancellationToken: TestContext.Current.CancellationToken).Records)["STATUS"].Text);
		Assert.Equal("administratively down", Assert.Single(suggestion.Template.Extract(FIXED_SPACED, cancellationToken: TestContext.Current.CancellationToken).Records)["STATUS"].Text);
	}

	/// <summary>A sample without the header of a table with fixed columns gives no record, so the suggestion does not claim the samples.</summary>
	[Fact]
	public void Suggest_SampleWithoutTheHeaderOfFixedColumns_DoesNotClaimToExtractTheSamples()
	{
		// Arrange
		string[] samples = [FIXED_SPACED, "no table here\n"];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(samples);

		// Assert
		Assert.False(suggestion.ExtractsSample);
		Assert.NotNull(suggestion.Template);
		Assert.Equal(["PORT", "STATUS", "VLAN"], suggestion.Template.FieldNames);
	}

	/// <summary>Key and value lines of several samples give one record for each sample.</summary>
	[Fact]
	public void Suggest_KeyAndValueSamples_GivesOneRecordForEachSample()
	{
		// Arrange
		string first = "Name: sw1\nSite: lab\n";
		string second = "Name: sw2\nSite: dc\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest([first, second]);

		// Assert
		Assert.True(suggestion.ExtractsSample);
		Assert.NotNull(suggestion.Template);
		Assert.Equal(["NAME", "SITE"], suggestion.Template.FieldNames);
		Assert.Contains(@"  match `\s*Name\s*:` then emit, fall-through" + "\n", suggestion.Source, StringComparison.Ordinal);
		ExtractRecord record = Assert.Single(suggestion.Template.Extract(second, cancellationToken: TestContext.Current.CancellationToken).Records);
		Assert.Equal("sw2", record["NAME"].Text);
		Assert.Equal("dc", record["SITE"].Text);
	}

	/// <summary>A sample with two blocks gives two records beside a sample with one.</summary>
	[Fact]
	public void Suggest_SamplesWithDifferentNumbersOfBlocks_ExpectsTheBlocksOfEach()
	{
		// Arrange
		string[] samples = ["Name: a\nSite: x\nName: b\nSite: y\n", "Name: c\nSite: z\n"];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(samples);

		// Assert
		Assert.True(suggestion.ExtractsSample);
		Assert.NotNull(suggestion.Template);
		Assert.Equal(2, suggestion.Template.Extract(samples[0], cancellationToken: TestContext.Current.CancellationToken).Records.Count);
	}

	/// <summary>A record never spans two samples: samples that start with different keys and repeat none are one record each, with no list and no block, in either order.</summary>
	/// <param name="reversed">Whether the samples are given the other way round.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Suggest_KeySamplesThatStartDifferently_GivesOneRecordEachInEitherOrder(bool reversed)
	{
		// Arrange
		string longer = "Uptime: 1d\nName: sw1\nSite: a\n";
		string shorter = "Name: sw2\nSite: b\n";
		string[] samples = reversed ? [shorter, longer] : [longer, shorter];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(samples);

		// Assert
		Assert.True(suggestion.ExtractsSample);
		Assert.NotNull(suggestion.Template);
		Assert.DoesNotContain(" collect", suggestion.Source, StringComparison.Ordinal);
		Assert.DoesNotContain("emit", suggestion.Source, StringComparison.Ordinal);
		Assert.Equal(["NAME", "SITE", "UPTIME"], suggestion.Template.FieldNames.Order(StringComparer.Ordinal));
		Assert.Equal("sw1", Assert.Single(suggestion.Template.Extract(longer, cancellationToken: TestContext.Current.CancellationToken).Records)["NAME"].Text);
		Assert.Equal("sw2", Assert.Single(suggestion.Template.Extract(shorter, cancellationToken: TestContext.Current.CancellationToken).Records)["NAME"].Text);
	}

	/// <summary>The sample that repeats its first key decides where a block starts, whichever sample comes first; the other sample, which has a line in front of that key, is then not claimed.</summary>
	/// <param name="reversed">Whether the samples are given the other way round.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Suggest_OneSampleThatRepeatsItsFirstKey_StartsBlocksAtItInEitherOrder(bool reversed)
	{
		// Arrange
		string preamble = "Uptime: 1d\nName: sw1\nSite: a\n";
		string blocks = "Name: sw2\nSite: b\nName: sw3\nSite: c\n";
		string[] samples = reversed ? [blocks, preamble] : [preamble, blocks];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(samples);

		// Assert
		Assert.NotNull(suggestion.Template);
		Assert.DoesNotContain(" collect", suggestion.Source, StringComparison.Ordinal);
		Assert.Contains(@"  match `\s*Name\s*:` then emit, fall-through" + "\n", suggestion.Source, StringComparison.Ordinal);
		Assert.Equal(2, suggestion.Template.Extract(blocks, cancellationToken: TestContext.Current.CancellationToken).Records.Count);
		Assert.False(suggestion.ExtractsSample);
	}

	/// <summary>The comment of the template says whether it was suggested from one sample or from how many.</summary>
	/// <param name="count">The number of samples.</param>
	/// <param name="expected">The start of the comment line.</param>
	[Theory]
	[InlineData(1, "\n# Suggested from a sample: ")]
	[InlineData(2, "\n# Suggested from 2 samples: ")]
	public void Suggest_CommentOfTheTemplate_NamesTheNumberOfSamples(int count, string expected)
	{
		// Arrange
		string[] samples = [.. Enumerable.Repeat("Name: a\nSite: x\n", count)];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(samples);

		// Assert
		Assert.Contains(expected, suggestion.Source, StringComparison.Ordinal);
	}

	/// <summary>Samples of one key and value line each are a block shape together, although one of them alone is not.</summary>
	[Fact]
	public void Suggest_OneValuedLineInEachSample_MakesTheKeyShape()
	{
		// Arrange
		string[] samples = ["Name: sw1\n", "Name: sw2\n"];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(samples);

		// Assert
		Assert.True(suggestion.ExtractsSample);
		Assert.NotNull(suggestion.Template);
		Assert.Equal(["NAME"], suggestion.Template.FieldNames);
	}

	/// <summary>Text without a shape gives one record for each non-blank line of each sample.</summary>
	[Fact]
	public void Suggest_FreeTextSamples_CountsTheLinesOfEachSample()
	{
		// Arrange
		string[] samples = ["System is up\n\nDone\n", "Backplane serial FOC1\nUp\nEnd of report here\n"];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(samples);

		// Assert
		Assert.True(suggestion.ExtractsSample);
		Assert.Contains("field LINE ", suggestion.Source, StringComparison.Ordinal);
	}

	/// <summary>Every sample has to give its records: one that gives none makes the answer false wherever it stands, and its diagnostics are returned.</summary>
	/// <param name="goodFirst">Whether the sample that gives a record is the first one.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Suggest_OneSampleThatGivesNoRecord_DoesNotClaimToExtractTheSamples(bool goodFirst)
	{
		// Arrange
		string good = "Name: sw1\nSite: lab\n";
		string empty = "nothing here\n";
		string[] samples = goodFirst ? [good, empty] : [empty, good];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(samples);

		// Assert
		Assert.False(suggestion.ExtractsSample);
		Assert.Contains(suggestion.Diagnostics, static diagnostic => diagnostic.Code == DiagnosticCodes.TX1010);
	}

	/// <summary>The same samples always give the same suggestion.</summary>
	[Fact]
	public void Suggest_SameSamplesTwice_GivesTheSameSuggestion()
	{
		// Arrange
		string[] samples = [FIXED_PLAIN, FIXED_SPACED];

		// Act
		TemplateSuggestion first = TemplateSuggester.Suggest(samples);
		TemplateSuggestion second = TemplateSuggester.Suggest(samples);

		// Assert
		Assert.Equal(first.Source, second.Source);
		Assert.Equal(first.Diagnostics, second.Diagnostics);
	}

	/// <summary>A null list is refused.</summary>
	[Fact]
	public void Suggest_NullList_Throws()
	{
		// Arrange
		// Act
		ArgumentNullException exception = Assert.Throws<ArgumentNullException>(static () => TemplateSuggester.Suggest((IReadOnlyList<string>)null!));

		// Assert
		Assert.Equal("samples", exception.ParamName);
	}

	/// <summary>An empty list, a list of more than sixteen samples and a list with a null sample are refused.</summary>
	/// <param name="count">The number of samples.</param>
	/// <param name="withNull">Whether the last of them is null.</param>
	[Theory]
	[InlineData(0, false)]
	[InlineData(17, false)]
	[InlineData(2, true)]
	public void Suggest_ListThatCannotBeUsed_Throws(int count, bool withNull)
	{
		// Arrange
		string[] samples = [.. Enumerable.Repeat("a: 1\n", count)];
		if (withNull)
		{
			samples[^1] = null!;
		}

		// Act
		ArgumentException exception = Assert.Throws<ArgumentException>(() => TemplateSuggester.Suggest(samples));

		// Assert
		Assert.Equal("samples", exception.ParamName);
	}

	/// <summary>Sixteen samples are accepted.</summary>
	[Fact]
	public void Suggest_SixteenSamples_AreAccepted()
	{
		// Arrange
		string[] samples = [.. Enumerable.Repeat("Name: a\nSite: x\n", 16)];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(samples);

		// Assert
		Assert.True(suggestion.ExtractsSample);
	}

	/// <summary>Every sample is held to the bound of the options, and the bound has to be positive.</summary>
	[Fact]
	public void Suggest_SampleOverTheBoundOrBoundNotPositive_Throws()
	{
		// Arrange
		TemplateSuggestionOptions bounded = new() { MaxSampleChars = 8 };
		TemplateSuggestionOptions unusable = new() { MaxSampleChars = 0 };

		// Act
		ArgumentException tooLong = Assert.Throws<ArgumentException>(() => TemplateSuggester.Suggest(["a: 1\n", "bbbbbb: 12\n"], bounded));
		ArgumentOutOfRangeException notPositive = Assert.Throws<ArgumentOutOfRangeException>(() => TemplateSuggester.Suggest(["a: 1\n"], unusable));

		// Assert
		Assert.Equal("samples", tooLong.ParamName);
		Assert.Equal("options", notPositive.ParamName);
	}

	/// <summary>A data line of words that another sample opens with is taken as the header, and the sample with the most rows holds that line below some of its rows. Those rows are lost, so the suggestion does not claim to extract the samples.</summary>
	[Fact]
	public void Suggest_BorrowedHeaderThatIsADataLineBelowRows_DoesNotClaimToExtractTheSamples()
	{
		// Arrange
		string mostRows = "Gi1 up server\nGi2 up server\naa up server\nGi3 up phone\n";
		string[] samples = [mostRows, "aa up server\nGi5 up phone\n"];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(samples);

		// Assert
		Assert.NotNull(suggestion.Template);
		Assert.Equal("Gi3", Assert.Single(suggestion.Template.Extract(mostRows, cancellationToken: TestContext.Current.CancellationToken).Records)[0].Text);
		Assert.False(suggestion.ExtractsSample);
	}

	/// <summary>
	/// A line above the header of the sample's own table that has the shape of a row and looks like data, at least half of its cells
	/// repeating a value of their column or having a digit where every value of the column has one, would be lost, so the suggestion
	/// does not claim the sample. Prose with as many words does not count, even with numbers in it.
	/// </summary>
	/// <param name="sample">The sample.</param>
	/// <param name="claimed">Whether the suggestion claims to extract the sample.</param>
	[Theory]
	[InlineData("Et9 up 90\n\nPort Status Vlan\nEt1 up 10\nEt2 down 20\n", false)]
	[InlineData("Uplink up\n\nPort Status\nEt1 up\nEt2 down\n", false)]
	[InlineData("Total ports 24\n\nPort Status Vlan\nEt1 up 10\nEt2 down 20\n", true)]
	[InlineData("Mark 5 6\n\nPort Status Vlan\nEt1 up 10\nEt2 down 20\n", true)]
	[InlineData("Mark 6\n\nPort Vlan\nEt1 10\nEt2 trunk\n", true)]
	[InlineData("Et9       notconnect             9\n\nPort      Status                 Vlan\nEt1       administratively down  1\nEt2       up                     2\n", false)]
	[InlineData("Uplinkers up\n\nPort      Status                 Vlan\nEt1       administratively down  1\nEt2       up                     2\n", false)]
	[InlineData("Seen at noon\n\nPort Status Vlan\nEt1 up 10\nEt2 down 20\n", true)]
	[InlineData("Reporting by noc\n\nPort      Status                 Vlan\nEt1       administratively down  1\nEt2       up                     2\n", true)]
	public void Suggest_RowsAboveItsOwnHeader_ClaimsOnlyWhenTheyAreProse(string sample, bool claimed)
	{
		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		Assert.NotNull(suggestion.Template);
		Assert.Equal(2, suggestion.Template.Extract(sample, cancellationToken: TestContext.Current.CancellationToken).Records.Count);
		Assert.Equal(claimed, suggestion.ExtractsSample);
	}

	/// <summary>Above a header borrowed from another sample every line with the shape of a row counts, also one unlike the rows.</summary>
	[Fact]
	public void Suggest_BorrowedHeaderBelowLinesUnlikeTheRows_DoesNotClaimToExtractTheSamples()
	{
		// Arrange
		string mostRows = "Gi1 down x\nGi2 down y\naa up server\nGi3 up phone\n";
		string[] samples = [mostRows, "aa up server\nGi5 up phone\n"];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(samples);

		// Assert
		Assert.NotNull(suggestion.Template);
		Assert.Equal("Gi3", Assert.Single(suggestion.Template.Extract(mostRows, cancellationToken: TestContext.Current.CancellationToken).Records)[0].Text);
		Assert.False(suggestion.ExtractsSample);
	}

	/// <summary>
	/// A borrowed header may be a data line of the sample that borrows it. The template drops that line, so a sample that holds the
	/// header over none of its runs of rows does not count as extracted, although no row stands above the line and every line below it
	/// gives its record. A header of other words over another of its runs does not make it hold this one.
	/// </summary>
	/// <param name="borrower">The sample that borrows the header and opens with a line of the same words.</param>
	/// <param name="borrowerFirst">Whether that sample comes before the one that gives the header.</param>
	[Theory]
	[InlineData("aa up server\nbb down phone\ncc up printer\n", true)]
	[InlineData("aa up server\nbb down phone\n", true)]
	[InlineData("aa up server\nbb down phone\n", false)]
	[InlineData("aa up server\nbb down phone\ncc up printer\n\nAA BB CC\nx1 y z\n", true)]
	public void Suggest_BorrowedHeaderThatOpensTheBorrowingSample_DoesNotClaimToExtractTheSamples(string borrower, bool borrowerFirst)
	{
		// Arrange
		string giver = "aa up server\nGi5 up phone\n";
		string[] samples = borrowerFirst ? [borrower, giver] : [giver, borrower];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(samples);

		// Assert
		Assert.NotNull(suggestion.Template);
		Assert.Equal(["AA", "UP", "SERVER"], suggestion.Template.FieldNames);
		Assert.Equal("bb", suggestion.Template.Extract(borrower, cancellationToken: TestContext.Current.CancellationToken).Records[0][0].Text);
		Assert.False(suggestion.ExtractsSample);
	}

	/// <summary>
	/// A sample holds the header only over a run as wide as the table. The same words over a run of another width, split into
	/// phrases at a wide gap, are not the header of the table there, so the sample still borrows it and the lines above them count.
	/// </summary>
	/// <param name="borrowerFirst">Whether that sample comes before the one that gives the header.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Suggest_HeaderWordsOverARunOfAnotherWidth_DoNotClaimToExtractTheSamples(bool borrowerFirst)
	{
		// Arrange
		string borrower = "Seen at noon\nRun by ops\nLast was today\n\nNAME  STATE MTU\nGi1 up\nGi2 down\nEt1 up 10\n";
		string giver = "NAME STATE MTU\neth1 up 9000\neth2 up 9000\n";
		string[] samples = borrowerFirst ? [borrower, giver] : [giver, borrower];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(samples);

		// Assert
		Assert.NotNull(suggestion.Template);
		Assert.Equal(["NAME", "STATE", "MTU"], suggestion.Template.FieldNames);
		Assert.Single(suggestion.Template.Extract(borrower, cancellationToken: TestContext.Current.CancellationToken).Records);
		Assert.False(suggestion.ExtractsSample);
	}

	/// <summary>
	/// A sample that holds the header itself does not borrow it, whichever sample the header is taken from: prose above its header
	/// is ignored in either order of the samples that give the header to the sample with the most rows.
	/// </summary>
	/// <param name="proseFirst">Whether the sample with prose above its header comes before the other sample with a header.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Suggest_SampleThatHoldsTheHeaderItself_IgnoresItsProseInEitherOrder(bool proseFirst)
	{
		// Arrange
		string mostRows = "NAME STATE MTU\neth0 up 1500\n\nGi1 up 1500\nGi2 up 1500\nGi3 up 1500\n";
		string plain = "NAME STATE MTU\neth1 up 9000\n";
		string prose = "show interface summary\n\nNAME STATE MTU\neth2 up 9000\n";
		string[] samples = proseFirst ? [mostRows, prose, plain] : [mostRows, plain, prose];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(samples);

		// Assert
		Assert.NotNull(suggestion.Template);
		Assert.Equal(["NAME", "STATE", "MTU"], suggestion.Template.FieldNames);
		Assert.Equal(4, suggestion.Template.Extract(mostRows, cancellationToken: TestContext.Current.CancellationToken).Records.Count);
		Assert.Single(suggestion.Template.Extract(prose, cancellationToken: TestContext.Current.CancellationToken).Records);
		Assert.True(suggestion.ExtractsSample);
	}

	/// <summary>
	/// Of two samples with runs of rows of the same length and width, one with a header over its run and one without, the second
	/// borrows the header whichever comes first, so the line above that is passed over is not claimed in either order.
	/// </summary>
	/// <param name="headedFirst">Whether the sample with a header over its run comes first.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void Suggest_RunsOfTheSameSizeWithAndWithoutAHeader_DoesNotClaimInEitherOrder(bool headedFirst)
	{
		// Arrange
		string headed = "NAME STATE MTU\neth0 up 1500\neth1 up 1500\n";
		string headless = "x down 7\nNAME STATE MTU\nGi1 up 1500\n";
		string[] samples = headedFirst ? [headed, headless] : [headless, headed];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(samples);

		// Assert
		Assert.NotNull(suggestion.Template);
		Assert.Single(suggestion.Template.Extract(headless, cancellationToken: TestContext.Current.CancellationToken).Records);
		Assert.False(suggestion.ExtractsSample);
	}

	/// <summary>
	/// Every sample has to show its own line of the header's words to be a header. A line that another sample shows to be one may be data
	/// here, which the template drops, also when this sample's rows are fewer than those of the other one.
	/// </summary>
	/// <param name="other">The sample whose line of the header's words has no row with a digit and no separator below it.</param>
	/// <param name="otherFirst">Whether that sample comes before the one that shows the header.</param>
	[Theory]
	[InlineData("aa up server\nbb down phone\n", false)]
	[InlineData("aa up server\nbb down phone\n", true)]
	[InlineData("zz down printer\n\naa up server\nbb down phone\n", false)]
	public void Suggest_HeaderLineThatItsSampleDoesNotShow_DoesNotClaimToExtractTheSamples(string other, bool otherFirst)
	{
		// Arrange
		string shows = "aa up server\nGi5 up phone\nGi6 up phone\n";
		string[] samples = otherFirst ? [other, shows] : [shows, other];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(samples);

		// Assert
		Assert.NotNull(suggestion.Template);
		Assert.Equal(["AA", "UP", "SERVER"], suggestion.Template.FieldNames);
		Assert.Equal("bb", Assert.Single(suggestion.Template.Extract(other, cancellationToken: TestContext.Current.CancellationToken).Records)[0].Text);
		Assert.False(suggestion.ExtractsSample);
	}

	/// <summary>
	/// Every line of the header's words is asked for itself: one that is shown to be a header does not speak for another, which may be
	/// data, whether it comes before the shown one, after it or last, with or without a separator below it.
	/// </summary>
	/// <param name="other">A sample with one line of the header's words that is shown to be a header and one that is not.</param>
	/// <param name="claimedAlone">Whether the sample alone is claimed: it is where it is read without a header, so that every line gives a record.</param>
	[Theory]
	[InlineData("aa up server\nbb down phone\n\naa up server\nGi7 up phone\n", true)]
	[InlineData("aa up server\nGi7 up phone\nbb down phone\naa up server\ncc up printer\n", false)]
	[InlineData("aa up server\nGi7 up phone\naa up server\n", false)]
	[InlineData("aa up server\nGi7 up phone\naa up server\n------------\n", false)]
	public void Suggest_OneHeaderLineOfSeveralNotShown_DoesNotClaimToExtractTheSample(string other, bool claimedAlone)
	{
		// Arrange
		string shows = "aa up server\nGi5 up phone\nGi6 up phone\nGi8 up phone\n";

		// Act
		TemplateSuggestion alone = TemplateSuggester.Suggest(other);
		TemplateSuggestion together = TemplateSuggester.Suggest([shows, other]);

		// Assert
		Assert.NotNull(together.Template);
		Assert.Equal(["AA", "UP", "SERVER"], together.Template.FieldNames);
		Assert.Equal(claimedAlone, alone.ExtractsSample);
		Assert.False(together.ExtractsSample);
	}

	/// <summary>A separator below the line of the header's words shows it to be a header, although no row below has a digit.</summary>
	[Fact]
	public void Suggest_HeaderUnderlinedOverRowsWithoutDigits_ClaimsToExtractTheSamples()
	{
		// Arrange
		string[] samples = ["Port Status Vlan\nEt1 up 10\nEt2 down 20\n", "Port Status Vlan\n----------------\nfoo up trunk\n"];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(samples);

		// Assert
		Assert.True(suggestion.ExtractsSample);
	}

	/// <summary>
	/// The same holds for a table with columns at fixed positions: where one sample shows the header to be one and another does not, the
	/// line of the other may be data that the template drops.
	/// </summary>
	/// <param name="otherFirst">Whether the sample that does not show the header comes first.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Suggest_HeaderOfFixedColumnsThatItsSampleDoesNotShow_DoesNotClaimToExtractTheSamples(bool otherFirst)
	{
		// Arrange
		string shows =
			"aa        up                     server\n"
			+ "Gi5       administratively down  phone\n"
			+ "Gi6       administratively down  phone\n"
			+ "Gi7       up                     phone\n";
		string other =
			"aa        up                     server\n"
			+ "bb        down                   phone\n";
		string[] samples = otherFirst ? [other, shows] : [shows, other];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(samples);

		// Assert
		Assert.NotNull(suggestion.Template);
		Assert.Contains("at fixed positions", suggestion.Source, StringComparison.Ordinal);
		Assert.Equal("bb", Assert.Single(suggestion.Template.Extract(other, cancellationToken: TestContext.Current.CancellationToken).Records)[0].Text);
		Assert.False(suggestion.ExtractsSample);
	}

	/// <summary>A line between the header of a sample and its first row that is no row is dropped by the template, so the samples are not claimed, also below a header of phrases, which has another number of words than a row.</summary>
	/// <param name="whole">The sample that the template takes whole.</param>
	/// <param name="cut">The sample with a line that is no row below its header.</param>
	[Theory]
	[InlineData("NAME STATE MTU\neth1 up 1500\n", "NAME STATE MTU\neth0 up\neth2 up 1500\n")]
	[InlineData("IP Address   Status\n10.0.0.1 up\n10.0.0.2 up\n", "IP Address   Status\n10.0.0.3\n10.0.0.4 up\n")]
	public void Suggest_LineBetweenTheHeaderAndTheFirstRow_DoesNotClaimToExtractTheSamples(string whole, string cut)
	{
		// Arrange
		string[] samples = [whole, cut];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(samples);

		// Assert
		Assert.NotNull(suggestion.Template);
		Assert.Single(suggestion.Template.Extract(samples[1], cancellationToken: TestContext.Current.CancellationToken).Records);
		Assert.False(suggestion.ExtractsSample);
	}

	/// <summary>
	/// The records are compared with the rows cell by cell, not only counted: here the separator rule takes one row and the row rule takes
	/// a line of text after the last row, so the number of records is right and one row is lost.
	/// </summary>
	[Fact]
	public void Suggest_AsManyRecordsAsRowsButNotTheRows_DoesNotClaimToExtractTheSample()
	{
		// Arrange
		string sample = "Port Status\n---- ------\nEt1 up\n- -\nEt2 down\nUsed: 5\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		Assert.NotNull(suggestion.Template);
		Assert.Equal(3, suggestion.Template.Extract(sample, cancellationToken: TestContext.Current.CancellationToken).Records.Count);
		Assert.False(suggestion.ExtractsSample);
	}

	/// <summary>A key and value line whose sign differs from the one of the key's first line is taken by no rule: its value is lost although the number of records is right.</summary>
	[Fact]
	public void Suggest_KeyWithAnotherSignInAnotherSample_DoesNotClaimToExtractTheSamples()
	{
		// Arrange
		string[] samples = ["Name: sw1\nSite: lab\n", "Name: sw2\nSite = dc\n"];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(samples);

		// Assert
		Assert.NotNull(suggestion.Template);
		Assert.Equal(string.Empty, Assert.Single(suggestion.Template.Extract(samples[1], cancellationToken: TestContext.Current.CancellationToken).Records)["SITE"].Text);
		Assert.False(suggestion.ExtractsSample);
	}

	/// <summary>A shorter sample without a header over its rows does not make the header of the longest runs a borrowed one.</summary>
	[Fact]
	public void Suggest_ShorterSampleWithoutAHeaderOverItsRows_DoesNotMakeTheHeaderBorrowed()
	{
		// Arrange
		string[] samples = [PORTS_OF_NUMBERS, PORTS_WITH_A_WORD, "Port Status Vlan\n\nEt5 up 50\nEt6 up 60\n"];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(samples);

		// Assert
		Assert.NotNull(suggestion.Template);
		Assert.True(suggestion.ExtractsSample);
	}
}
