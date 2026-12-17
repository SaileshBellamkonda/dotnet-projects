// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Suggestion;

/// <summary>
/// Tests of the suggestion for several samples of one command: one template for all of them, types from the values of all of them, and a check that holds only when every sample gives its records.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class TemplateSuggesterSamplesTests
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
}
