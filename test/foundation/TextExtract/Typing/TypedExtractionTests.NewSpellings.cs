// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using GoldBull.TextExtract.Shared;

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Typing;

public sealed partial class TypedExtractionTests
{
	/// <summary>The new spellings are typed by a template of version 3 only; a template of version 2 reads them as the texts it did, with the same warnings.</summary>
	[Fact]
	public void Extract_NewSpellings_AreTypedByVersion3Only()
	{
		// Arrange
		const string TEMPLATE = "field M `\\S+` as mac\nfield D `.+` as duration\nfield B `\\S+` as bytes\nstate S\n  match `{{M}}\\|{{D}}\\|{{B}}$` then emit\n";
		const string INPUT = "aabb-ccdd-eeff|1 week, 2 days|1.5G\n";
		TextExtractTemplate older = TextExtractTemplate.ParseOrThrow("textextract 2\n" + TEMPLATE);
		TextExtractTemplate newer = TextExtractTemplate.ParseOrThrow("textextract 3\n" + TEMPLATE);

		// Act
		ExtractResult before = older.Extract(INPUT);
		ExtractResult after = newer.Extract(INPUT);
		ExtractResult beforeStrict = older.Extract(INPUT, ExtractOptions.Default with { StrictTypes = true });
		ExtractResult afterStrict = newer.Extract(INPUT, ExtractOptions.Default with { StrictTypes = true });

		// Assert
		Assert.Equal(["TX1101", "TX1101", "TX1101"], before.Diagnostics.Select(static diagnostic => diagnostic.Code));
		Assert.All(["M", "D", "B"], name => Assert.Equal(FieldType.Text, before.Records[0][name].Type));
		Assert.Empty(after.Diagnostics);
		Assert.Equal("aa:bb:cc:dd:ee:ff", after.Records[0]["M"].Canonical);
		Assert.Equal("9.00:00:00", after.Records[0]["D"].Canonical);
		Assert.Equal("1610612736", after.Records[0]["B"].Canonical);
		Assert.Equal(before.Records, after.Records);
		Assert.False(beforeStrict.Succeeded);
		Assert.True(afterStrict.Succeeded);
	}

	/// <summary>The examples of a template of version 3 compare the new types by their typed values, and read the new spellings.</summary>
	[Fact]
	public void CheckExamples_NewTypes_CompareTheTypedValues()
	{
		// Arrange
		TextExtractTemplate template = TextExtractTemplate.ParseOrThrow(
			"textextract 3\n"
			+ "field D `\\S+` as decimal\nfield A `\\S+` as cidr4\nfield B `\\S+` as cidr6\nfield M `\\S+` as mac\nfield S `\\S+` as bytes\n"
			+ "state S\n  match `{{D}} {{A}} {{B}} {{M}} {{S}}$` then emit\n"
			+ "example \"same values\"\n"
			+ "  input `1.5 10.0.0.1/8 2001:db8::/32 aabb.ccdd.eeff 1536`\n"
			+ "  expect D \"1.50\", A \"10.0.0.1/8\", B \"2001:DB8::/32\", M \"AABB-CCDD-EEFF\", S \"1.5K\"\n"
			+ "example \"bare numbers\"\n"
			+ "  input `5 10.0.0.1/8 2001:db8::/32 aabb.ccdd.eeff 1536`\n"
			+ "  expect D 5, A \"10.0.0.1/8\", B \"2001:db8::/32\", M \"aa:bb:cc:dd:ee:ff\", S 1536\n"
			+ "example \"other length\"\n"
			+ "  input `1.5 10.0.0.1/8 2001:db8::/32 aabb.ccdd.eeff 1536`\n"
			+ "  expect D \"1.5\", A \"10.0.0.1/9\", B \"2001:db8::/32\", M \"aabb.ccdd.eeff\", S 1536\n");

		// Act
		IReadOnlyList<Diagnostic> failures = template.CheckExamples();

		// Assert
		Diagnostic failure = Assert.Single(failures);
		Assert.Equal("Example 'other length': record 1, field 'A' expects 10.0.0.1/9 and the input gives 10.0.0.1/8.", failure.Message);
	}

	/// <summary>An expected value that the type does not read is refused: in a template of version 3 each new type has its own message.</summary>
	/// <param name="type">The type word.</param>
	/// <param name="value">The expected value.</param>
	[Theory]
	[InlineData("decimal", "\"1e3\"")]
	[InlineData("cidr4", "\"10.0.0.0\"")]
	[InlineData("cidr6", "\"::/129\"")]
	public void Parse_ExpectedValueNotOfTheNewType_IsRefused(string type, string value)
	{
		// Arrange
		string source = "textextract 3\nfield A `x` as " + type + "\nstate S\n  match `{{A}}`\nexample \"e\"\n  expect A " + value + "\n";

		// Act
		Diagnostic diagnostic = Assert.Single(TextExtractTemplate.Parse(source).Diagnostics);

		// Assert
		Assert.Equal("TX0509", diagnostic.Code);
		Assert.Equal("The text for field 'A' is not a valid " + type + ".", diagnostic.Message);
	}

	/// <summary>A number with a point is a string in an expect line: a bare one is not a token.</summary>
	[Fact]
	public void Parse_BareDecimalWithAPoint_IsNotAToken()
	{
		// Arrange
		const string SOURCE = "textextract 3\nfield A `x` as decimal\nstate S\n  match `{{A}}`\nexample \"e\"\n  expect A 1.5\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(SOURCE);

		// Assert
		Assert.Contains(result.Diagnostics, static diagnostic => diagnostic.Code == "TX0004" && diagnostic.Line == 6);
	}

	/// <summary>The expected values of the examples are read by the version of the template: an older one refuses the new spellings.</summary>
	/// <param name="type">The type word.</param>
	/// <param name="value">The expected value in a spelling of version 3.</param>
	[Theory]
	[InlineData("mac", "aabb-ccdd-eeff")]
	[InlineData("duration", "1 week, 2 days")]
	[InlineData("bytes", "1.5G")]
	public void Parse_ExpectedValueInANewSpelling_IsReadByVersion3Only(string type, string value)
	{
		// Arrange
		string body = "field A `x` as " + type + "\nstate S\n  match `{{A}}`\nexample \"e\"\n  expect A \"" + value + "\"\n";

		// Act
		TemplateParseResult older = TextExtractTemplate.Parse("textextract 2\n" + body);
		TemplateParseResult newer = TextExtractTemplate.Parse("textextract 3\n" + body);

		// Assert
		Assert.Equal(["TX0509"], older.Diagnostics.Select(static diagnostic => diagnostic.Code));
		Assert.Empty(newer.Diagnostics);
	}

	/// <summary>An example that failed for a spelling that version 3 adds passes in version 3, also when types are strict.</summary>
	/// <param name="strict">Whether types are strict.</param>
	/// <param name="code">The code of the failure in version 2.</param>
	[Theory]
	[InlineData(false, "TX1111")]
	[InlineData(true, "TX1112")]
	public void CheckExamples_ValueInANewSpelling_PassesInVersion3Only(bool strict, string code)
	{
		// Arrange
		const string BODY = "field B `\\S+` as bytes\nstate S\n  match `{{B}}$` then emit\nexample \"e\"\n  input `1.5G`\n  expect B 1610612736\n";
		ExtractOptions options = ExtractOptions.Default with { StrictTypes = strict };

		// Act
		IReadOnlyList<Diagnostic> older = TextExtractTemplate.ParseOrThrow("textextract 2\n" + BODY).CheckExamples(options);
		IReadOnlyList<Diagnostic> newer = TextExtractTemplate.ParseOrThrow("textextract 3\n" + BODY).CheckExamples(options);

		// Assert
		Assert.Equal([code], older.Select(static diagnostic => diagnostic.Code));
		Assert.Empty(newer);
	}

	/// <summary>A newly accepted text before an invalid one moves the first record that a warning or a strict failure names.</summary>
	[Fact]
	public void Extract_NewSpellingBeforeAnInvalidText_MovesTheFirstFailingRecord()
	{
		// Arrange
		const string BODY = "field B `\\S+` as bytes\nstate S\n  match `{{B}}$` then emit\n";
		const string INPUT = "1.5G\nnone\n";
		TextExtractTemplate older = TextExtractTemplate.ParseOrThrow("textextract 2\n" + BODY);
		TextExtractTemplate newer = TextExtractTemplate.ParseOrThrow("textextract 3\n" + BODY);
		ExtractOptions strict = ExtractOptions.Default with { StrictTypes = true };

		// Act
		Diagnostic warningBefore = Assert.Single(older.Extract(INPUT).Diagnostics);
		Diagnostic warningAfter = Assert.Single(newer.Extract(INPUT).Diagnostics);
		Diagnostic failureBefore = Assert.Single(older.Extract(INPUT, strict).Diagnostics);
		Diagnostic failureAfter = Assert.Single(newer.Extract(INPUT, strict).Diagnostics);

		// Assert
		Assert.Equal("Field 'B' has 2 values that are not a valid bytes; they stay texts, the first in record 1.", warningBefore.Message);
		Assert.Equal("Field 'B' has 1 values that are not a valid bytes; they stay texts, the first in record 2.", warningAfter.Message);
		Assert.Equal("Record 1 holds a value that is not a valid bytes for field 'B'.", failureBefore.Message);
		Assert.Equal("Record 2 holds a value that is not a valid bytes for field 'B'.", failureAfter.Message);
	}

	/// <summary>In a set each template converts its cells by its own format version.</summary>
	[Fact]
	public void Extract_SetOfTemplatesOfTwoVersions_ConvertsEachByItsOwnVersion()
	{
		// Arrange
		TextExtractTemplate older = TextExtractTemplate.ParseOrThrow("textextract 2\nfield ID `\\d+` key\nfield OLD `\\S+` as mac\nstate S\n  match `{{ID}} {{OLD}}$` then emit\n");
		TextExtractTemplate newer = TextExtractTemplate.ParseOrThrow("textextract 3\nfield ID `\\d+` key\nfield NEW `\\S+` as mac\nstate S\n  match `{{ID}} {{NEW}}$` then emit\n");
		TemplateSetResult created = TemplateSet.Create("set", [older, newer], ["older", "newer"]);
		Assert.True(created.Succeeded);

		// Act
		ExtractResult result = created.Set!.Extract("1 aabb-ccdd-eeff\n");

		// Assert
		ExtractRecord record = Assert.Single(result.Records);
		Assert.Equal(FieldType.Text, record["OLD"].Type);
		Assert.Equal(FieldType.Mac, record["NEW"].Type);
		Assert.Equal("aa:bb:cc:dd:ee:ff", record["NEW"].Canonical);
	}

	/// <summary>A negative number without a point is a bare value of an expect line.</summary>
	[Fact]
	public void CheckExamples_BareNegativeDecimal_Passes()
	{
		// Arrange
		TextExtractTemplate template = TextExtractTemplate.ParseOrThrow(
			"textextract 3\nfield D `\\S+` as decimal\nstate S\n  match `{{D}}$` then emit\nexample \"e\"\n  input `-5.0`\n  expect D -5\n");

		// Act
		IReadOnlyList<Diagnostic> failures = template.CheckExamples();

		// Assert
		Assert.Empty(failures);
	}

	/// <summary>A prefix is a string in an expect line: the slash ends a bare value.</summary>
	[Fact]
	public void Parse_BarePrefix_IsNotAToken()
	{
		// Arrange
		const string SOURCE = "textextract 3\nfield A `x` as cidr4\nstate S\n  match `{{A}}`\nexample \"e\"\n  expect A 10/8\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(SOURCE);

		// Assert
		Assert.Contains(result.Diagnostics, static diagnostic => diagnostic.Code == "TX0004" && diagnostic.Line == 6 && diagnostic.Column == 14);
	}
}
