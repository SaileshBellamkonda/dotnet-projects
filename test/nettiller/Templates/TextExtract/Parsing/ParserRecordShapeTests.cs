// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Parsing;

/// <summary>
/// Tests of the records that <see cref="TextExtractCliOutputParser"/> returns, over small templates: the keys are the field names in lower case, a
/// scalar field is an entry of <see cref="ParsedRecord.Values"/> and a list field an entry of <see cref="ParsedRecord.ListValues"/>, and the order of
/// the records is the order of the output.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ParserRecordShapeTests
{
	private static ParseOutcome ParseInterfaces(string output) => InMemoryTemplates.Parser().TryParse(ParsingTemplates.PLATFORM, "show interfaces", output);

	/// <summary>A record has one entry per field, under the field name in lower case.</summary>
	[Fact]
	public void TryParse_UpperCaseFieldNames_BecomeLowerCaseKeys()
	{
		// Arrange & Act
		ParseOutcome outcome = ParseInterfaces(ParsingTemplates.INTERFACES_OUTPUT);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		ParsedRecord first = outcome.Records[0];
		Assert.Equal(["name", "status"], first.Values.Keys.Order(StringComparer.Ordinal));
		Assert.Equal(["addresses"], first.ListValues.Keys);
		Assert.False(first.Values.ContainsKey("NAME"));
		Assert.False(first.ListValues.ContainsKey("ADDRESSES"));
	}

	/// <summary>A scalar field holds its text and a list field holds the text of each item, in the order they were read.</summary>
	[Fact]
	public void TryParse_ScalarAndListFields_HoldTheirTextsInTheirOwnMaps()
	{
		// Arrange & Act
		ParseOutcome outcome = ParseInterfaces(ParsingTemplates.INTERFACES_OUTPUT);

		// Assert
		ParsedRecord first = outcome.Records[0];
		Assert.Equal("eth0", first.Values["name"]);
		Assert.Equal("up", first.Values["status"]);
		Assert.Equal(["10.0.0.1", "10.0.0.2"], first.ListValues["addresses"]);
	}

	/// <summary>A list field without an item is an empty list in the list map, and not an empty text in the scalar map.</summary>
	[Fact]
	public void TryParse_ListFieldWithoutItems_IsAnEmptyListAndNotAnEmptyText()
	{
		// Arrange & Act
		ParseOutcome outcome = ParseInterfaces(ParsingTemplates.INTERFACES_OUTPUT);

		// Assert
		ParsedRecord second = outcome.Records[1];
		Assert.Equal("eth1", second.Values["name"]);
		Assert.Equal("down", second.Values["status"]);
		Assert.Empty(second.ListValues["addresses"]);
		Assert.False(second.Values.ContainsKey("addresses"));
	}

	/// <summary>The records come in the order of the output.</summary>
	[Fact]
	public void TryParse_SeveralRecords_AreInTheOrderOfTheOutput()
	{
		// Arrange & Act
		ParseOutcome outcome = ParseInterfaces(ParsingTemplates.INTERFACES_OUTPUT);

		// Assert
		Assert.Equal(["eth0", "eth1"], outcome.Records.Select(static record => record.Values["name"]));
	}

	/// <summary>A successful parse has no error text.</summary>
	[Fact]
	public void TryParse_Parsed_HasNoError()
	{
		// Arrange & Act
		ParseOutcome outcome = ParseInterfaces(ParsingTemplates.INTERFACES_OUTPUT);

		// Assert
		Assert.Null(outcome.Error);
	}

	/// <summary>A key is in one map only: no field is both a scalar and a list in the same record.</summary>
	[Fact]
	public void TryParse_EveryRecord_HoldsEachKeyInOneMapOnly()
	{
		// Arrange & Act
		ParseOutcome outcome = ParseInterfaces(ParsingTemplates.INTERFACES_OUTPUT);

		// Assert
		Assert.All(outcome.Records, static record => Assert.Empty(record.Values.Keys.Intersect(record.ListValues.Keys, StringComparer.Ordinal)));
	}

	/// <summary>The line ending of the output does not matter: carriage returns and a missing final newline give the same records.</summary>
	[Theory]
	[InlineData("\r\n", true)]
	[InlineData("\n", false)]
	[InlineData("\r\n", false)]
	public void TryParse_OtherLineEndings_GiveTheSameRecords(string lineEnding, bool finalNewline)
	{
		// Arrange
		string expected = OutcomeSnapshot.Of(ParseInterfaces(ParsingTemplates.INTERFACES_OUTPUT));
		string output = ParsingTemplates.INTERFACES_OUTPUT.Replace("\n", lineEnding, StringComparison.Ordinal);
		if (!finalNewline)
		{
			output = output.TrimEnd('\r', '\n');
		}

		// Act
		ParseOutcome outcome = ParseInterfaces(output);

		// Assert
		Assert.Equal(expected, OutcomeSnapshot.Of(outcome));
	}

	/// <summary>
	/// The type of a value is a property of the value and not of the column: in a set of templates a list field is a list in a record that has a partner
	/// and an empty text in a record that has none.
	/// </summary>
	[Fact]
	public void TryParse_ListFieldOfASet_IsAListWithAPartnerAndAnEmptyTextWithout()
	{
		// Arrange
		TextExtractCliOutputParser parser = InMemoryTemplates.Parser();

		// Act
		ParseOutcome outcome = parser.TryParse(ParsingTemplates.PLATFORM, "show joined", ParsingTemplates.JOINED_OUTPUT, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(2, outcome.Records.Count);
		ParsedRecord withTag = outcome.Records[0];
		Assert.Equal("alpha", withTag.Values["name"]);
		Assert.Equal(["red"], withTag.ListValues["tags"]);
		Assert.False(withTag.Values.ContainsKey("tags"));
		ParsedRecord withoutTag = outcome.Records[1];
		Assert.Equal("beta", withoutTag.Values["name"]);
		Assert.Equal(string.Empty, withoutTag.Values["tags"]);
		Assert.False(withoutTag.ListValues.ContainsKey("tags"));
	}

	/// <summary>The keys are lower-cased with the invariant culture: under a Turkish culture <c>INTERFACE</c> is <c>interface</c>, not a word with a dotless i.</summary>
	[Fact]
	public void TryParse_UnderTurkishCulture_LowerCasesKeysWithTheInvariantCulture()
	{
		// Arrange
		Dictionary<string, string> templates = new(StringComparer.Ordinal)
		{
			["t"] = "textextract 1\nfield INTERFACE `\\S+`\nfield DESCRIPTION `\\S+`\nstate Start\n  match `{{INTERFACE}}\\s+{{DESCRIPTION}}` then emit\n",
		};
		TextExtractCliOutputParser parser = new(InMemoryTemplates.Provider("catalog 1\nentry `p` `c` uses t\n", templates));
		CultureInfo original = CultureInfo.CurrentCulture;
		ParseOutcome outcome;
		try
		{
			CultureInfo.CurrentCulture = new CultureInfo("tr-TR");

			// Act
			outcome = parser.TryParse("p", "c", "eth0 uplink\n", cancellationToken: TestContext.Current.CancellationToken);
		}
		finally
		{
			CultureInfo.CurrentCulture = original;
		}

		// Assert
		ParsedRecord record = Assert.Single(outcome.Records);
		Assert.Equal(["description", "interface"], record.Values.Keys.Order(StringComparer.Ordinal));
		Assert.Equal("eth0", record.Values["interface"]);
	}
}
