// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Parsing;

/// <summary>
/// Tests of the typed values that <see cref="TextExtractCliOutputParser"/> puts on its records: one entry for each column that a template declares with a type, whatever the cell holds,
/// the captured text kept in the scalar map, and no entry at all for a template without a typed column.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ParserTypedValuesTests
{
	private static readonly string[] _typedKeys = ["int_v", "uint_v", "bool_v", "ipv4_v", "ipv6_v", "mac_v", "dur_v", "bytes_v"];

	private static ParseOutcome Parse(string command, string output) => TypedTemplates.Parser().TryParse(TypedTemplates.PLATFORM, command, output);

	private static ParseOutcome ParseAllTypes() => Parse(TypedTemplates.ALL_TYPES_COMMAND, TypedTemplates.ALL_TYPES_OUTPUT);

	/// <summary>A row with a valid text in every column has one typed value for each typed column and none for the untyped one, under the lower-case keys of the scalar map.</summary>
	[Fact]
	public void TryParse_TypedTemplate_HasOneTypedValueForEachTypedColumn()
	{
		// Arrange & Act
		ParseOutcome outcome = ParseAllTypes();

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(3, outcome.Records.Count);
		ParsedRecord first = outcome.Records[0];
		Assert.Equal(_typedKeys.Order(StringComparer.Ordinal), first.TypedValues.Keys.Order(StringComparer.Ordinal));
		Assert.False(first.TypedValues.ContainsKey("name"));
		Assert.Equal("row-a", first.Values["name"]);
	}

	/// <summary>Each type reaches the record in its own form: integers as numbers, a Boolean as a flag, and the addresses and the duration as canonical text.</summary>
	[Fact]
	public void TryParse_ValidTexts_AreTypedValuesOfTheirKind()
	{
		// Arrange & Act
		ParsedRecord record = ParseAllTypes().Records[0];

		// Assert
		Assert.Equal(ParsedValue.FromInteger(7), record.TypedValues["int_v"]);
		Assert.Equal(ParsedValue.FromUnsignedInteger(ulong.MaxValue), record.TypedValues["uint_v"]);
		Assert.Equal(ParsedValue.FromBoolean(true), record.TypedValues["bool_v"]);
		Assert.Equal(ParsedValue.FromText("10.0.0.1"), record.TypedValues["ipv4_v"]);
		Assert.Equal(ParsedValue.FromText("2001:db8::1"), record.TypedValues["ipv6_v"]);
		Assert.Equal(ParsedValue.FromText("aa:bb:cc:dd:ee:ff"), record.TypedValues["mac_v"]);
		Assert.Equal(ParsedValue.FromText("9.00:00:00"), record.TypedValues["dur_v"]);
		Assert.Equal(ParsedValue.FromUnsignedInteger(10240), record.TypedValues["bytes_v"]);
	}

	/// <summary>The scalar map keeps the captured text of every column, typed or not, so a consumer of strings loses nothing.</summary>
	[Fact]
	public void TryParse_ValidTexts_AreKeptAsCapturedInTheScalarMap()
	{
		// Arrange & Act
		ParsedRecord record = ParseAllTypes().Records[0];

		// Assert
		Assert.Equal("007", record.Values["int_v"]);
		Assert.Equal("18446744073709551615", record.Values["uint_v"]);
		Assert.Equal("yes", record.Values["bool_v"]);
		Assert.Equal("10.0.0.1", record.Values["ipv4_v"]);
		Assert.Equal("2001:DB8:0:0:0:0:0:1", record.Values["ipv6_v"]);
		Assert.Equal("AABB.CCDD.EEFF", record.Values["mac_v"]);
		Assert.Equal("1w2d", record.Values["dur_v"]);
		Assert.Equal("10KB", record.Values["bytes_v"]);
		Assert.Empty(record.ListValues);
	}

	/// <summary>An empty typed cell is an absent typed value, and the scalar map keeps the empty text for it.</summary>
	[Fact]
	public void TryParse_EmptyTypedCells_AreAbsentAndKeepTheEmptyText()
	{
		// Arrange & Act
		ParsedRecord record = ParseAllTypes().Records[1];

		// Assert
		Assert.Equal("row-b", record.Values["name"]);
		Assert.Equal(_typedKeys.Order(StringComparer.Ordinal), record.TypedValues.Keys.Order(StringComparer.Ordinal));
		Assert.All(_typedKeys, key =>
		{
			Assert.Equal(ParsedValue.Absent, record.TypedValues[key]);
			Assert.Equal(string.Empty, record.Values[key]);
		});
	}

	/// <summary>A text that is not valid for its type is an absent typed value, and the scalar map keeps the text that the device sent.</summary>
	[Fact]
	public void TryParse_InvalidTypedTexts_AreAbsentAndKeepTheirText()
	{
		// Arrange & Act
		ParsedRecord record = ParseAllTypes().Records[2];

		// Assert
		Assert.All(_typedKeys, key => Assert.Equal(ParsedValue.Absent, record.TypedValues[key]));
		Assert.Equal("bad", record.Values["int_v"]);
		Assert.Equal("bad", record.Values["uint_v"]);
		Assert.Equal("maybe", record.Values["bool_v"]);
		Assert.Equal("300.1.1.1", record.Values["ipv4_v"]);
		Assert.Equal("zzz", record.Values["ipv6_v"]);
		Assert.Equal("nothex", record.Values["mac_v"]);
		Assert.Equal("5minutes", record.Values["dur_v"]);
		Assert.Equal("1.5K", record.Values["bytes_v"]);
	}

	/// <summary>Every key of the typed values is a key of the scalar map, in every record.</summary>
	[Fact]
	public void TryParse_TypedKeys_AreAlwaysKeysOfTheScalarMap()
	{
		// Arrange & Act
		ParseOutcome outcome = ParseAllTypes();

		// Assert
		Assert.All(outcome.Records, static record => Assert.Empty(record.TypedValues.Keys.Except(record.Values.Keys, StringComparer.Ordinal)));
	}

	/// <summary>A template of format version 1 gives records with no typed values: the shared empty dictionary, so a version 1 record costs nothing more than before.</summary>
	[Fact]
	public void TryParse_Version1Template_HasTheSharedEmptyTypedValues()
	{
		// Arrange
		ParsedRecord reference = new(new Dictionary<string, string>(), new Dictionary<string, IReadOnlyList<string>>());

		// Act
		ParseOutcome outcome = Parse(TypedTemplates.PLAIN_V1_COMMAND, TypedTemplates.INTERFACES_OUTPUT);

		// Assert
		Assert.Equal(2, outcome.Records.Count);
		Assert.All(outcome.Records, record => Assert.Same(reference.TypedValues, record.TypedValues));
	}

	/// <summary>A template of format version 2 that declares no type gives records with no typed values and the same records as the template of format version 1.</summary>
	[Fact]
	public void TryParse_Version2TemplateWithoutTypes_GivesTheRecordsOfVersion1()
	{
		// Arrange
		ParseOutcome version1 = Parse(TypedTemplates.PLAIN_V1_COMMAND, TypedTemplates.INTERFACES_OUTPUT);

		// Act
		ParseOutcome version2 = Parse(TypedTemplates.PLAIN_V2_COMMAND, TypedTemplates.INTERFACES_OUTPUT);

		// Assert
		Assert.Equal(OutcomeSnapshot.Of(version1), OutcomeSnapshot.Of(version2));
		Assert.All(version2.Records, static record => Assert.Empty(record.TypedValues));
	}

	/// <summary>A list column of a template with typed columns stays a list with its items, an untyped column stays a string, and neither has a typed value.</summary>
	[Fact]
	public void TryParse_ListAndUntypedColumns_HaveNoTypedValue()
	{
		// Arrange & Act
		ParseOutcome outcome = Parse(TypedTemplates.LISTS_COMMAND, TypedTemplates.LISTS_OUTPUT);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(["eth0", "eth1", "eth2"], outcome.Records.Select(static record => record.Values["name"]));
		ParsedRecord first = outcome.Records[0];
		Assert.Equal(["red", "blue"], first.ListValues["tags"]);
		Assert.Equal("primary", first.Values["note"]);
		Assert.Equal(["speed"], first.TypedValues.Keys);
		Assert.Equal(ParsedValue.FromUnsignedInteger(1000), first.TypedValues["speed"]);
		Assert.False(first.Values.ContainsKey("tags"));
		Assert.All(outcome.Records, static record => Assert.Equal(["speed"], record.TypedValues.Keys));
	}

	/// <summary>A typed column whose text is invalid or missing is absent in a record that also has a list.</summary>
	[Fact]
	public void TryParse_TypedColumnWithInvalidOrMissingText_IsAbsentBesideAList()
	{
		// Arrange & Act
		ParseOutcome outcome = Parse(TypedTemplates.LISTS_COMMAND, TypedTemplates.LISTS_OUTPUT);

		// Assert
		ParsedRecord invalid = outcome.Records[1];
		Assert.Equal(ParsedValue.Absent, invalid.TypedValues["speed"]);
		Assert.Equal("fast", invalid.Values["speed"]);
		Assert.Equal(["green"], invalid.ListValues["tags"]);
		ParsedRecord missing = outcome.Records[2];
		Assert.Equal(ParsedValue.Absent, missing.TypedValues["speed"]);
		Assert.Equal(string.Empty, missing.Values["speed"]);
		Assert.Empty(missing.ListValues["tags"]);
	}

	/// <summary>
	/// In a set the type of a joined column is the type that the first template with that name declares. When the first template declares the column without a type and a later one declares it
	/// typed, the column is untyped, and a column that only the later template has is typed.
	/// </summary>
	[Fact]
	public void TryParse_SetWhoseFirstTemplateDeclaresTheColumnUntyped_KeepsTheColumnUntyped()
	{
		// Arrange & Act
		ParseOutcome outcome = Parse(TypedTemplates.MIXED_COMMAND, TypedTemplates.MIXED_OUTPUT);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(2, outcome.Records.Count);
		ParsedRecord partnered = outcome.Records[0];
		Assert.Equal(["links"], partnered.TypedValues.Keys);
		Assert.Equal(ParsedValue.FromInteger(4), partnered.TypedValues["links"]);
		Assert.Equal("100", partnered.Values["speed"]);
		Assert.Equal("4", partnered.Values["links"]);
	}

	/// <summary>A row of a set without a partner has the empty text in the columns of the later template, and the typed column is absent for it.</summary>
	[Fact]
	public void TryParse_SetRowWithoutPartner_HasAnAbsentTypedValueAndTheEmptyText()
	{
		// Arrange & Act
		ParsedRecord alone = Parse(TypedTemplates.MIXED_COMMAND, TypedTemplates.MIXED_OUTPUT).Records[1];

		// Assert
		Assert.Equal("2", alone.Values["id"]);
		Assert.Equal("200", alone.Values["speed"]);
		Assert.Equal(string.Empty, alone.Values["links"]);
		Assert.Equal(["links"], alone.TypedValues.Keys);
		Assert.Equal(ParsedValue.Absent, alone.TypedValues["links"]);
	}

	/// <summary>
	/// When the first template of a set declares the column typed and a later one declares the same name without a type, the column is typed, and its values are those of the first template.
	/// </summary>
	[Fact]
	public void TryParse_SetWhoseFirstTemplateDeclaresTheColumnTyped_TypesTheColumn()
	{
		// Arrange & Act
		ParseOutcome outcome = Parse(TypedTemplates.MIXED_REVERSED_COMMAND, TypedTemplates.MIXED_OUTPUT);

		// Assert
		Assert.Equal(ParseStatus.Parsed, outcome.Status);
		Assert.Equal(2, outcome.Records.Count);
		ParsedRecord partnered = outcome.Records[0];
		Assert.Equal(["speed"], partnered.TypedValues.Keys);
		Assert.Equal(ParsedValue.FromUnsignedInteger(100), partnered.TypedValues["speed"]);
		Assert.Equal("100", partnered.Values["speed"]);
		Assert.Equal("4", partnered.Values["note"]);
		Assert.False(partnered.TypedValues.ContainsKey("note"));
		Assert.Equal(ParsedValue.FromUnsignedInteger(200), outcome.Records[1].TypedValues["speed"]);
	}

	/// <summary>
	/// The decimal and prefix types of format version 3 travel as canonical text, and a spelling that version 3 adds has a typed
	/// value in a template of version 3 and none in a template of version 2.
	/// </summary>
	[Fact]
	public void TryParse_TypesAndSpellingsOfVersion3_AreCanonicalTextInVersion3Only()
	{
		// Arrange
		ParseOutcome newer = ParseOne(
			"textextract 3\nfield NAME `\\S+`\nfield D `\\S+` as decimal\nfield FOUR `\\S+` as cidr4\nfield SIX `\\S+` as cidr6\nfield HARDWARE `\\S+` as mac\n"
				+ "state Start\n  match `{{NAME}}\\s+{{D}}\\s+{{FOUR}}\\s+{{SIX}}\\s+{{HARDWARE}}$` then emit\n",
			"a 007.50 10.0.0.1/8 2001:DB8::/32 aabb-ccdd-eeff\n");
		ParseOutcome older = ParseOne(
			"textextract 2\nfield NAME `\\S+`\nfield HARDWARE `\\S+` as mac\nstate Start\n  match `{{NAME}}\\s+{{HARDWARE}}$` then emit\n",
			"a aabb-ccdd-eeff\n");

		// Act
		ParsedRecord record = Assert.Single(newer.Records);

		// Assert
		Assert.Equal(ParsedValue.FromText("7.5"), record.TypedValues["d"]);
		Assert.Equal(ParsedValue.FromText("10.0.0.1/8"), record.TypedValues["four"]);
		Assert.Equal(ParsedValue.FromText("2001:db8::/32"), record.TypedValues["six"]);
		Assert.Equal(ParsedValue.FromText("aa:bb:cc:dd:ee:ff"), record.TypedValues["hardware"]);
		Assert.Equal("007.50", record.Values["d"]);
		Assert.Equal(ParsedValue.Absent, Assert.Single(older.Records).TypedValues["hardware"]);
	}

	private static ParseOutcome ParseOne(string template, string output)
	{
		Dictionary<string, string> templates = new(StringComparer.Ordinal) { ["one"] = template };
		return new TextExtractCliOutputParser(InMemoryTemplates.Provider("catalog 1\nentry `lab_os` `show one` uses one\n", templates))
			.TryParse(TypedTemplates.PLATFORM, "show one", output);
	}
}
