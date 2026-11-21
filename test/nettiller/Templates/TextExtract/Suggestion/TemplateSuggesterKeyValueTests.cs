// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Suggestion;

/// <summary>
/// Tests of the key and value shape: which lines are key and value lines, where a record starts, which keys collect their values, and which shape wins when a sample holds both.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplateSuggesterKeyValueTests
{
	/// <summary>Lines with the separator equals are key and value lines, and a numeric value types its field; the text of the suggestion is pinned.</summary>
	[Fact]
	public void Suggest_LinesWithAnEqualsSign_SuggestsAFieldForEachKey()
	{
		// Arrange
		string sample = SuggestionSamples.EQUALS_KEYS;
		string[] expectedLines =
		[
			"textextract 2",
			"",
			"# Suggested from a sample: one record per block of key and value lines; keys: 2.",
			@"field MODE  `.*\S`",
			@"field LIMIT `.*\S` as int",
			"",
			"state Start",
			@"  match `\s*Mode\s*=(?:\s+{{MODE}})?\s*$`",
			@"  match `\s*Limit\s*=(?:\s+{{LIMIT}})?\s*$`",
			"",
		];

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		Assert.Equal(string.Join('\n', expectedLines), suggestion.Source);
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 1);
		Assert.True(template.Extract(sample, cancellationToken: TestContext.Current.CancellationToken).Records[0]["LIMIT"].TryGetInt64(out long limit));
		Assert.Equal(5, limit);
	}

	/// <summary>A key that opens each block starts a record: the previous record is emitted before the line is read, and the last one at the end of the input.</summary>
	[Fact]
	public void Suggest_BlocksThatStartWithTheSameKey_YieldsOneRecordForEachBlock()
	{
		// Arrange
		string sample = SuggestionSamples.INTERFACE_BLOCKS;

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 2);
		Assert.Equal(["INTERFACE", "STATUS", "MTU"], template.FieldNames);
		Assert.Equal([FieldType.Text, FieldType.Text, FieldType.Int], SuggestionAssertions.TypesOf(template));
		Assert.Contains(@"  match `\s*Interface\s*:` then emit, fall-through" + "\n", suggestion.Source, StringComparison.Ordinal);

		IReadOnlyList<ExtractRecord> records = template.Extract(sample, cancellationToken: TestContext.Current.CancellationToken).Records;
		Assert.Equal("Gi0/1", records[0]["INTERFACE"].Text);
		Assert.Equal("up", records[0]["STATUS"].Text);
		Assert.Equal("Gi0/2", records[1]["INTERFACE"].Text);
		Assert.True(records[1]["MTU"].TryGetInt64(out long mtu));
		Assert.Equal(9000, mtu);
	}

	/// <summary>A key that occurs twice in one block collects its values in a list and is not typed.</summary>
	[Fact]
	public void Suggest_KeyRepeatedInOneBlock_CollectsItsValues()
	{
		// Arrange
		string sample = SuggestionSamples.REPEATED_KEY;

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 1);
		Assert.Equal(["NAME", "ADDRESS"], template.FieldNames);
		Assert.True(template.Fields[1].IsCollect);
		Assert.False(template.Fields[0].IsCollect);
		Assert.All(SuggestionAssertions.TypesOf(template), static type => Assert.Equal(FieldType.Text, type));
		Assert.Equal(["10.0.0.1", "10.0.0.2"], template.Extract(sample, cancellationToken: TestContext.Current.CancellationToken).Records[0]["ADDRESS"].Items);
	}

	/// <summary>A key that repeats in every block of a sample with a block key does not collect, because it occurs once in each block.</summary>
	[Fact]
	public void Suggest_KeyRepeatedAcrossBlocksOnly_DoesNotCollect()
	{
		// Arrange
		string sample = SuggestionSamples.INTERFACE_BLOCKS;

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		Assert.DoesNotContain(" collect", suggestion.Source, StringComparison.Ordinal);
	}

	/// <summary>A table with more rows than the sample has key and value lines is the shape of the sample, and the key and value lines are skipped.</summary>
	[Fact]
	public void Suggest_TableLargerThanTheKeyLines_SuggestsTheTable()
	{
		// Arrange
		string sample = SuggestionSamples.TABLE_WITH_PREFACE;

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 3);
		Assert.Equal(["PORT", "STATUS", "VLAN"], template.FieldNames);
	}

	/// <summary>More key and value lines than table rows make the key and value lines the shape of the sample.</summary>
	[Fact]
	public void Suggest_KeyLinesMoreThanTheTableRows_SuggestsTheKeys()
	{
		// Arrange
		string sample = SuggestionSamples.KEYS_WITH_SMALL_TABLE;

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 1);
		Assert.Equal(["HOST", "SITE", "OWNER"], template.FieldNames);
	}

	/// <summary>A single key and value line is not a block: there are too few lines to tell the shape from text.</summary>
	[Fact]
	public void Suggest_SingleKeyAndValueLine_FallsBackToLines()
	{
		// Arrange
		string sample = "Hostname: sw1\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 1);
		Assert.Contains("field LINE ", suggestion.Source, StringComparison.Ordinal);
	}

	/// <summary>Lines that look like key and value lines but break a rule of the shape (a digit first, a wide or long key, an odd character, no key, no space after the sign) are plain lines.</summary>
	/// <param name="first">The first line.</param>
	/// <param name="second">The second line, with another number of words so that the two lines are not rows of a table.</param>
	[Theory]
	[InlineData("1st: value", "2nd: value two")]
	[InlineData("a=b", "c=d e")]
	[InlineData("one two three four five six seven: v", "eight nine ten eleven twelve thirteen fourteen: v w")]
	[InlineData("Bad@key: v", "Bad@key2: v w")]
	[InlineData(": value", ": value two")]
	[InlineData("17:20:06 echo: system", "{master:0}")]
	[InlineData("Time 11:01:51 UTC", "Link is up: no")]
	public void Suggest_LinesThatBreakTheKeyRules_AreNotKeyAndValueLines(string first, string second)
	{
		// Arrange
		string sample = first + "\n" + second + "\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 2);
		Assert.Contains("field LINE ", suggestion.Source, StringComparison.Ordinal);
	}

	/// <summary>A key of the longest accepted length gives a field name cut to forty characters, and a key that is too long is not a key.</summary>
	[Fact]
	public void Suggest_LongKeys_CutsTheNameAndRefusesTheTooLongKey()
	{
		// Arrange
		string accepted = new('k', 45);
		string refused = new('r', 49);
		string sample = $"{accepted}: 1\nother: 2\n{refused}: 3\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 1);
		Assert.Equal([new string('K', 40), "OTHER"], template.FieldNames);
	}

	/// <summary>Keys that differ only in case or punctuation get distinct names.</summary>
	[Fact]
	public void Suggest_KeysWithTheSameName_GetNumberedNames()
	{
		// Arrange
		string sample = "Link-Up: yes\nLink Up: no\nlink.up: maybe\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 1);
		Assert.Equal(["LINK_UP", "LINK_UP_2", "LINK_UP_3"], template.FieldNames);
	}

	/// <summary>A sample of more keys than the limit gets a field for the first keys only, and the record still comes out.</summary>
	[Fact]
	public void Suggest_MoreKeysThanTheLimit_KeepsTheFirstKeys()
	{
		// Arrange
		string sample = string.Join('\n', Enumerable.Range(0, 300).Select(static index => "key" + index.ToString(CultureInfo.InvariantCulture) + ": v")) + "\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 1);
		Assert.Equal(256, template.FieldNames.Count);
		Assert.Equal("KEY0", template.FieldNames[0]);
		Assert.Equal("KEY255", template.FieldNames[255]);
	}

	/// <summary>A column of numbers with leading zeros is an identifier whose zeros matter, so it stays text where a number would lose them in the typed document, and a plain zero is still a number.</summary>
	[Fact]
	public void Suggest_ValuesWithLeadingZeros_StayText()
	{
		// Arrange
		string sample = "Serial: 00123\nCount: 0\nSlot: 7\nDelta: +5\nLevel: -3\nOffset: -007\nRatio: 0.5\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 1);
		Assert.Equal(["SERIAL", "COUNT", "SLOT", "DELTA", "LEVEL", "OFFSET", "RATIO"], template.FieldNames);
		Assert.Equal([FieldType.Text, FieldType.Int, FieldType.Int, FieldType.Text, FieldType.Int, FieldType.Text, FieldType.Text], SuggestionAssertions.TypesOf(template));
	}

	/// <summary>One padded value among plain numbers keeps the whole column text: the typed document would drop the zeros of that one.</summary>
	[Fact]
	public void Suggest_OnePaddedValueInAColumn_KeepsTheColumnText()
	{
		// Arrange
		string sample = "Interface: Gi0/1\n  Tag: 12\nInterface: Gi0/2\n  Tag: 007\n";

		// Act
		TemplateSuggestion suggestion = TemplateSuggester.Suggest(sample);

		// Assert
		TextExtractTemplate template = SuggestionAssertions.AssertExtractsCleanly(suggestion, sample, 2);
		Assert.Equal([FieldType.Text, FieldType.Text], SuggestionAssertions.TypesOf(template));
	}
}
