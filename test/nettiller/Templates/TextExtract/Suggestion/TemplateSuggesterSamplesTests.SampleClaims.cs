// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Suggestion;

public sealed partial class TemplateSuggesterSamplesTests
{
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
