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
public sealed partial class TypedExtractionTests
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
}
