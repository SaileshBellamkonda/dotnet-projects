// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using GoldBull.TextExtract.Shared;

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Typing;

/// <summary>
/// Tests of how an extraction makes typed cells when it builds its result (section 5.2 of the TextExtract specification), beyond the vectors of Appendix D: the order of the
/// warnings, a failure of another kind that comes first, the same result for every input form, a long input, concurrent runs, and a template
/// set whose first template fails.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class TypedExtractionTests
{
	private const string TWO_TYPED =
		"""
		textextract 2

		field A `\S+`  as int
		field B `\S+`  as ipv4
		field C `\S+`  as mac

		state Start
			match `{{A}} {{B}} {{C}}` then emit
		""";

	private static readonly ExtractOptions STRICT = ExtractOptions.Default with { StrictTypes = true };

	/// <summary>A typed field is converted only from the options of the call: the default is lenient and the setting is a property of one call.</summary>
	[Fact]
	public void StrictTypes_Default_IsFalseAndPartOfTheOptionsValue()
	{
		// Arrange & Act
		ExtractOptions copy = STRICT with { Limits = ExtractLimits.Default with { MaxRecords = 5 } };

		// Assert
		Assert.False(ExtractOptions.Default.StrictTypes);
		Assert.True(STRICT.StrictTypes);
		Assert.True(copy.StrictTypes);
		Assert.NotEqual(ExtractOptions.Default, STRICT);
		Assert.Equal(ExtractOptions.Default with { StrictTypes = true }, STRICT);
	}

	/// <summary>Two typed fields with texts that are not valid give two warnings in field order, the count and the first record of each in its own message, and the other cells of the record keep their typed values.</summary>
	[Fact]
	public void Extract_SeveralTypedFields_ReportsEachFieldOnceInFieldOrder()
	{
		// Arrange
		TextExtractTemplate template = Compile(TWO_TYPED);
		const string input = "1 1.2.3.4 aa:bb:cc:dd:ee:ff\nx 300.1.1.1 aa:bb:cc:dd:ee:ff\n3 1.2.3.4 zz\n4 not.an.address also-not\n5 5.6.7.8 00:00:00:00:00:01\n";

		// Act
		ExtractResult result = template.Extract(input);

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(5, result.Records.Count);
		Assert.Equal(
			[
				"TX1101: Field 'A' has 1 values that are not a valid int; they stay texts, the first in record 2.",
				"TX1101: Field 'B' has 2 values that are not a valid ipv4; they stay texts, the first in record 2.",
				"TX1101: Field 'C' has 2 values that are not a valid mac; they stay texts, the first in record 3.",
			],
			result.Diagnostics.Select(static diagnostic => diagnostic.Code + ": " + diagnostic.Message));
		Assert.All(result.Diagnostics, static diagnostic => Assert.Equal((DiagnosticSeverity.Warning, 0, 0, (string?)null), (diagnostic.Severity, diagnostic.Line, diagnostic.Column, diagnostic.Source)));
		Assert.Equal(FieldType.Int, result.Records[0]["A"].Type);
		Assert.Equal(FieldType.Text, result.Records[1]["A"].Type);
		Assert.Equal(FieldType.IPv4, result.Records[2]["B"].Type);
		Assert.Equal(FieldType.Text, result.Records[3]["B"].Type);
		Assert.Equal(FieldType.Mac, result.Records[4]["C"].Type);
	}

	/// <summary>The strict mode names the first cell in record order and then in field order, and a failure of the same texts under the default options still succeeds.</summary>
	[Fact]
	public void Extract_StrictTypes_FailsOnTheFirstCellInRecordThenFieldOrder()
	{
		// Arrange
		TextExtractTemplate template = Compile(TWO_TYPED);
		const string input = "1 1.2.3.4 aa:bb:cc:dd:ee:ff\n2 bad zz\n3 4.3.2.1 bad\nbad 1.1.1.1 aa:bb:cc:dd:ee:ff\n";

		// Act
		ExtractResult strict = template.Extract(input, STRICT);
		ExtractResult lenient = template.Extract(input);

		// Assert
		AssertFailure(template, strict, "TX1102", 0, "Record 2 holds a value that is not a valid ipv4 for field 'B'.");
		Assert.Equal(Stats(4, 0, 4, 4, 0), strict.Statistics);
		Assert.True(lenient.Succeeded);
		Assert.Equal(4, lenient.Records.Count);
	}

	/// <summary>With <c>StrictTypes</c> a run whose texts are all valid succeeds exactly as in the default mode, without a diagnostic.</summary>
	[Fact]
	public void Extract_StrictTypesWithValidTexts_SucceedsLikeTheDefaultMode()
	{
		// Arrange
		TextExtractTemplate template = Compile(TWO_TYPED);
		const string input = "1 1.2.3.4 aa:bb:cc:dd:ee:ff\n2 4.3.2.1 AA-BB-CC-DD-EE-FF\n";

		// Act
		ExtractResult strict = template.Extract(input, STRICT);
		ExtractResult lenient = template.Extract(input);

		// Assert
		Assert.True(strict.Succeeded);
		Assert.Empty(strict.Diagnostics);
		AssertSameResult(lenient, strict);
		Assert.Equal("aa:bb:cc:dd:ee:ff", strict.Records[1]["C"].Canonical);
	}

	/// <summary>A failure that comes first wins: an <c>abort</c> rule is reported as it is, and the cells that were read are not converted.</summary>
	[Fact]
	public void Extract_StrictTypesAndAnAbortRule_ReportsTheAbortOnly()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 2

			field N `\S+`  as int

			state Start
				match `stop` then abort "enough"
				match `{{N}}` then emit
			""");

		// Act
		ExtractResult result = template.Extract("bad\nstop\n", STRICT);

		// Assert
		AssertFailure(template, result, "TX1001", 2);
	}

	/// <summary>The record limit fails the run before any typed text is looked at, with the strict mode too.</summary>
	[Fact]
	public void Extract_StrictTypesAndTheRecordLimit_ReportsTheLimit()
	{
		// Arrange
		TextExtractTemplate template = Compile(TWO_TYPED);
		ExtractOptions options = STRICT with { Limits = ExtractLimits.Default with { MaxRecords = 1 } };

		// Act
		ExtractResult result = template.Extract("bad bad bad\nbad bad bad\n", options);

		// Assert
		AssertFailure(template, result, "TX1004", 2);
	}

	/// <summary>Every input form gives the same typed result, the same warning and the same strict failure.</summary>
	[Fact]
	public void Extract_AllInputForms_GiveTheSameTypedResult()
	{
		// Arrange
		TextExtractTemplate template = Compile(TWO_TYPED);
		const string input = "1 1.2.3.4 aa:bb:cc:dd:ee:ff\r\nx 1.1.1.1 aa:bb:cc:dd:ee:ff\r2 2.2.2.2 00:11:22:33:44:55";
		ExtractResult? firstLenient = null;
		ExtractResult? firstStrict = null;

		foreach (InputForm form in AllForms())
		{
			// Act
			ExtractResult lenient = RunForm(template, input, form);
			ExtractResult strict = RunForm(template, input, form, STRICT);

			// Assert
			Assert.True(lenient.Succeeded);
			Assert.Equal("TX1101 0:0", Position(Assert.Single(lenient.Diagnostics)));
			AssertFailure(template, strict, "TX1102", 0, "Record 2 holds a value that is not a valid int for field 'A'.");
			if (firstLenient is null)
			{
				firstLenient = lenient;
				firstStrict = strict;
				continue;
			}

			AssertSameResult(firstLenient, lenient);
			AssertSameResult(firstStrict!, strict);
			AssertSameTypes(firstLenient, lenient);
		}
	}

	/// <summary>A long input crosses the cancellation interval many times; a record in each ten has a text that is not valid, and the warning counts them all.</summary>
	[Fact]
	public void Extract_LongInput_CountsEveryTextThatIsNotValid()
	{
		// Arrange
		TextExtractTemplate template = Compile(TWO_TYPED);
		StringBuilder input = new();
		for (int line = 1; line <= 5_000; line++)
		{
			input.Append(line % 10 == 0 ? "ten" : line.ToString(CultureInfo.InvariantCulture)).Append(" 10.0.0.1 00:00:00:00:00:00\n");
		}

		// Act
		ExtractResult result = template.Extract(input.ToString());

		// Assert
		Assert.Equal(5_000, result.Records.Count);
		Diagnostic warning = Assert.Single(result.Diagnostics);
		Assert.Equal("Field 'A' has 500 values that are not a valid int; they stay texts, the first in record 10.", warning.Message);
		Assert.Equal(4_500, result.Records.Count(static record => record["A"].Type == FieldType.Int));
		Assert.Equal(1L, result.Records[0]["A"].TryGetInt64(out long one) ? one : -1);
	}

	/// <summary>Several threads that run one compiled template over the same text, in both modes, get the same result: a run owns everything it converts.</summary>
	[Fact]
	public void Extract_ConcurrentRuns_GiveTheSameResult()
	{
		// Arrange
		TextExtractTemplate template = Compile(TWO_TYPED);
		const string input = "1 1.2.3.4 aa:bb:cc:dd:ee:ff\nx 1.1.1.1 aa:bb:cc:dd:ee:ff\n3 3.3.3.3 00:11:22:33:44:55\n";
		ExtractResult expected = template.Extract(input);
		ExtractResult expectedStrict = template.Extract(input, STRICT);

		// Act & Assert
		ThreadRunner.Run(
			8,
			index =>
			{
				for (int round = 0; round < 200; round++)
				{
					ExtractResult result = template.Extract(input);
					AssertSameResult(expected, result);
					AssertSameTypes(expected, result);
					AssertSameResult(expectedStrict, template.Extract(input, STRICT));
				}
			});
	}

	/// <summary>When the first template of a set fails in the strict mode, the set fails with its diagnostic under its name, the later templates do not run, and the statistics are those of the first.</summary>
	[Fact]
	public void Extract_SetWhoseFirstTemplateFailsStrictly_StopsThere()
	{
		// Arrange
		TextExtractTemplate first = Compile(
			"""
			textextract 2

			field ID   `\S+`  key  as uint
			field NAME `\S+`

			state Start
				match `n {{ID}} {{NAME}}` then emit
			""");
		TextExtractTemplate second = Compile(
			"""
			textextract 2

			field ID   `\S+`  key
			field SIZE `\S+`  as bytes

			state Start
				match `s {{ID}} {{SIZE}}` then emit
			""");
		TemplateSetResult created = TemplateSet.Create("set", [first, second], ["first", "second"]);
		Assert.NotNull(created.Set);

		// Act
		ExtractResult result = created.Set.Extract("n x a\ns x 5K\n", STRICT);

		// Assert
		Assert.False(result.Succeeded);
		Assert.Empty(result.Records);
		Diagnostic error = Assert.Single(result.Diagnostics);
		Assert.Equal(("TX1102", "first", 0, 0), (error.Code, error.Source, error.Line, error.Column));
		Assert.Equal("Record 1 holds a value that is not a valid uint for field 'ID'.", error.Message);
		Assert.Equal(Stats(2, 1, 1, 1, 0), result.Statistics);
	}

	/// <summary>Both templates of a set report their own fields, in template order, each under its own name and with the number of its own record.</summary>
	[Fact]
	public void Extract_SetWithWarningsInBothTemplates_ReportsThemInTemplateOrder()
	{
		// Arrange
		TextExtractTemplate first = Compile(
			"""
			textextract 2

			field ID   `\S+`  key
			field SIZE `\S+`  as bytes

			state Start
				match `a {{ID}} {{SIZE}}` then emit
			""");
		TextExtractTemplate second = Compile(
			"""
			textextract 2

			field ID    `\S+`  key
			field SPEED `\S+`  as duration

			state Start
				match `b {{ID}} {{SPEED}}` then emit
			""");
		TemplateSetResult created = TemplateSet.Create("set", [first, second], ["alpha", "beta"]);
		Assert.NotNull(created.Set);

		// Act
		ExtractResult result = created.Set.Extract("a 1 1K\na 2 many\nb 1 soon\nb 2 5m\nb 3 later\n");

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(
			[
				"alpha: TX1101 0:0 Field 'SIZE' has 1 values that are not a valid bytes; they stay texts, the first in record 2.",
				"beta: TX1101 0:0 Field 'SPEED' has 2 values that are not a valid duration; they stay texts, the first in record 1.",
			],
			result.Diagnostics.Select(static diagnostic => diagnostic.Source + ": " + diagnostic.Code + " " + diagnostic.Line + ":" + diagnostic.Column + " " + diagnostic.Message));
		Assert.Equal(FieldType.Bytes, result.Records[0]["SIZE"].Type);
		Assert.Equal(FieldType.Text, result.Records[1]["SIZE"].Type);
		Assert.Equal(FieldType.Text, result.Records[0]["SPEED"].Type);
		Assert.Equal(FieldType.Duration, result.Records[1]["SPEED"].Type);
	}

	/// <summary>A typed field that no rule references has only empty cells: nothing is converted and nothing is reported.</summary>
	[Fact]
	public void Extract_TypedFieldNoRuleReferences_ConvertsNothing()
	{
		// Arrange
		TemplateParseResult parsed = TextExtractTemplate.Parse(
			Fence(
				"""
				textextract 2

				field WORD `\S+`
				field UNUSED `\d+`  as int

				state Start
					match `{{WORD}}` then emit
				"""));
		Assert.NotNull(parsed.Template);

		// Act
		ExtractResult result = parsed.Template.Extract("a\nb\n");

		// Assert
		Assert.Empty(result.Diagnostics);
		Assert.All(result.Records, static record => Assert.Equal((FieldType.Text, string.Empty), (record["UNUSED"].Type, record["UNUSED"].Text)));
	}

	private static void AssertSameTypes(ExtractResult expected, ExtractResult actual)
	{
		Assert.Equal(expected.Records.Count, actual.Records.Count);
		for (int record = 0; record < expected.Records.Count; record++)
		{
			for (int field = 0; field < expected.Records[record].Count; field++)
			{
				FieldValue left = expected.Records[record][field];
				FieldValue right = actual.Records[record][field];
				Assert.Equal((left.Type, left.Canonical), (right.Type, right.Canonical));
			}
		}
	}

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
