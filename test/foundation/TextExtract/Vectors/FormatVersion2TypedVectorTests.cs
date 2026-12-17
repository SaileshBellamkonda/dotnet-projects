// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Vectors;

/// <summary>
/// The semantic vectors D.32 to D.38 and D.43 of Appendix D (typed values of format version 2) and the contracts of section 5 of the TextExtract specification and 8.3 that go with them: a field
/// that declares <c>as TYPE</c> gets a typed value beside the captured text, a text that is not valid stays a text with one warning per field, strict
/// mode fails the extraction, and the options decide on the text. Records are shown as in Appendix D, with a typed integer, byte count or Boolean as a JSON
/// number or Boolean and every other typed cell as its canonical text in a string.
/// </summary>
[Trait("Spec", "FormatVersion2")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed partial class FormatVersion2TypedVectorTests
{
	private const string INVALID_MTU_TEMPLATE =
		"""
		textextract 2

		field IFACE `\S+`
		field MTU   `\S+`  as int

		state Start
				match `{{IFACE}}\s+{{MTU}}\s*$` then emit
		""";

	private const string INVALID_MTU_INPUT =
		"""
		Gi0/1 1500
		Gi0/3 jumbo
		Gi0/4 jumbo
		""";

	/// <summary>Texts that look typed, which a field without <c>as</c> must return unchanged in a template of version 2 as in version 1.</summary>
	public static TheoryData<string> TextsThatLookTyped => new()
	{
		"007", "1.50", "+5", "-0", "1e3", "0x1F", "1,234", "true", "null", "2024-01-31", "12:00:00", "NaN",
	};

	private static void AssertTyped(
		string template,
		string input,
		string records,
		ExtractStatistics statistics,
		string[]? diagnostics = null,
		ExtractOptions? options = null)
	{
		TextExtractTemplate compiled = Compile(template);
		ExtractResult? first = null;
		foreach (InputForm form in AllForms())
		{
			ExtractResult result = RunForm(compiled, Fence(input), form, options);
			Assert.True(result.Succeeded, "Unexpected failure: " + string.Join("; ", result.Diagnostics.Select(static diagnostic => diagnostic.ToString())));
			Assert.Equal(diagnostics ?? [], Positions(result));
			Assert.Equal(ExpectedRecords(records), TypedRecordRendering.Render(result));
			Assert.Equal(statistics, result.Statistics);
			if (first is null)
			{
				first = result;
			}
			else
			{
				AssertSameResult(first, result);
			}
		}
	}

	/// <summary>D.32: a field with <c>as TYPE</c> converts the text it captured; the others stay texts.</summary>
	[Fact]
	public void Extract_D32_TypedFields_ConvertTheCapturedText()
	{
		AssertTyped(
			"""
			textextract 2

			field IFACE `\S+`
			field MTU   `\d+`  as int
			field ADMIN `\S+`  as bool

			state Start
					match `{{IFACE}}\s+{{MTU}}\s+{{ADMIN}}\s*$` then emit
			""",
			"""
			Gi0/1 1500 true
			Gi0/2 9000 False
			""",
			"""
			{"IFACE": "Gi0/1", "MTU": 1500, "ADMIN": true}
			{"IFACE": "Gi0/2", "MTU": 9000, "ADMIN": false}
			""",
			Stats(2, 0, 2, 2, 0));
	}

	/// <summary>D.33: a text that is not valid for its type stays a text, and one warning per field names the number of such cells and the first record.</summary>
	[Fact]
	public void Extract_D33_TextThatIsNotValid_StaysATextWithOneWarningPerField()
	{
		// Arrange
		TextExtractTemplate template = Compile(INVALID_MTU_TEMPLATE);

		// Act
		ExtractResult result = template.Extract(Fence(INVALID_MTU_INPUT));

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(
			[
				"""{"IFACE": "Gi0/1", "MTU": 1500}""",
				"""{"IFACE": "Gi0/3", "MTU": "jumbo"}""",
				"""{"IFACE": "Gi0/4", "MTU": "jumbo"}""",
			],
			TypedRecordRendering.Render(result));
		Diagnostic warning = Assert.Single(result.Diagnostics);
		Assert.Equal("TX1101 0:0", Position(warning));
		Assert.Equal(DiagnosticSeverity.Warning, warning.Severity);
		Assert.Equal("Field 'MTU' has 2 values that are not a valid int; they stay texts, the first in record 2.", warning.Message);
		Assert.Equal(Stats(3, 0, 3, 3, 0), result.Statistics);
		Assert.Equal("jumbo", result.Records[1]["MTU"].Text);
		Assert.Equal(FieldType.Text, result.Records[1]["MTU"].Type);
		Assert.Equal("jumbo", result.Records[1]["MTU"].Canonical);
		Assert.False(result.Records[1]["MTU"].TryGetInt64(out _));
	}

	/// <summary>D.34: with <c>StrictTypes</c> the first cell that is not valid fails the extraction; the same compiled template serves both modes.</summary>
	[Fact]
	public void Extract_D34_StrictTypes_FailsTheExtractionOnTheFirstInvalidCell()
	{
		// Arrange
		TextExtractTemplate template = Compile(INVALID_MTU_TEMPLATE);
		ExtractOptions strict = ExtractOptions.Default with { StrictTypes = true };

		foreach (InputForm form in AllForms())
		{
			// Act
			ExtractResult result = RunForm(template, Fence(INVALID_MTU_INPUT), form, strict);

			// Assert
			Diagnostic error = AssertFailure(template, result, "TX1102", 0, "Record 2 holds a value that is not a valid int for field 'MTU'.");
			Assert.Equal(0, error.Column);
			Assert.Equal(Stats(3, 0, 3, 3, 0), result.Statistics);
		}

		Assert.True(template.Extract(Fence(INVALID_MTU_INPUT)).Succeeded);
	}

	/// <summary>With <c>StrictTypes</c> the first cell is the first in record order and then in field order.</summary>
	[Fact]
	public void Extract_StrictTypesWithTwoInvalidCells_NamesTheFirstInRecordOrderThenFieldOrder()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 2

			field A  `\S+`  as int
			field B  `\S+`  as uint

			state Start
					match `{{A}}\s+{{B}}\s*$` then emit
			""");

		// Act
		ExtractResult result = template.Extract(Fence("1 -2\nx 3\n"), ExtractOptions.Default with { StrictTypes = true });

		// Assert
		AssertFailure(template, result, "TX1102", 0, "Record 1 holds a value that is not a valid uint for field 'B'.");
	}

	/// <summary>Two typed fields with texts that are not valid give two warnings, in field order, each naming its field.</summary>
	[Fact]
	public void Extract_TwoFieldsWithInvalidText_ReportsOneWarningPerFieldInFieldOrder()
	{
		AssertTyped(
			"""
			textextract 2

			field A  `\S+`  as int
			field B  `\S+`  as bool

			state Start
					match `{{A}}\s+{{B}}\s*$` then emit
			""",
			"""
			1 yes
			x maybe
			y maybe
			z no
			""",
			"""
			{"A": 1, "B": true}
			{"A": "x", "B": "maybe"}
			{"A": "y", "B": "maybe"}
			{"A": "z", "B": false}
			""",
			Stats(4, 0, 4, 4, 0),
			["TX1101 0:0", "TX1101 0:0"]);
	}

	/// <summary>D.35: an empty or absent capture is not converted and not reported.</summary>
	[Fact]
	public void Extract_D35_EmptyOrAbsentCapture_IsNotConvertedAndNotReported()
	{
		AssertTyped(
			"""
			textextract 2

			field IFACE `\S+`
			field MTU   `\d+`  as int

			state Start
					match `{{IFACE}}(\s+{{MTU}})?\s*$` then emit
			""",
			"""
			Gi0/1 1500
			Gi0/2
			""",
			"""
			{"IFACE": "Gi0/1", "MTU": 1500}
			{"IFACE": "Gi0/2", "MTU": ""}
			""",
			Stats(2, 0, 2, 2, 0));
	}

	/// <summary>D.36: a carried cell keeps its text and so its typed value; <c>int</c> accepts leading zeros.</summary>
	[Fact]
	public void Extract_D36_Carry_KeepsTheTypedValueAndAcceptsLeadingZeros()
	{
		AssertTyped(
			"""
			textextract 2

			field VLAN `\d+`  as int  carry
			field PORT `\S+`

			at-end discard

			state Start
					match `vlan\s+{{VLAN}}\s*$`
					match `port\s+{{PORT}}\s*$` then emit
			""",
			"""
			vlan 10
			port a
			port b
			vlan 020
			port c
			""",
			"""
			{"VLAN": 10, "PORT": "a"}
			{"VLAN": 10, "PORT": "b"}
			{"VLAN": 20, "PORT": "c"}
			""",
			Stats(5, 0, 5, 3, 0));
	}

	/// <summary>D.36: a back-filled cell receives the text, and its typed value follows from it; the text of the cell is the text as written.</summary>
	[Fact]
	public void Extract_D36_Backfill_GivesTheRowsTheTypedValueOfTheText()
	{
		// Arrange
		const string template =
			"""
			textextract 2

			field PORT  `\S+`
			field TOTAL `\d+`  as uint  backfill

			at-end discard

			state Start
					match `port\s+{{PORT}}\s*$` then emit
					match `total\s+{{TOTAL}}\s*$`
			""";
		const string input =
			"""
			port a
			port b
			total 02
			""";

		// Act & Assert
		AssertTyped(
			template,
			input,
			"""
			{"PORT": "a", "TOTAL": 2}
			{"PORT": "b", "TOTAL": 2}
			""",
			Stats(3, 0, 3, 2, 0));
		ExtractResult result = Compile(template).Extract(Fence(input));
		Assert.Equal("02", result.Records[0]["TOTAL"].Text);
		Assert.Equal("2", result.Records[0]["TOTAL"].Canonical);
	}

	/// <summary>A back-filled cell that is not valid counts in every row that holds it.</summary>
	[Fact]
	public void Extract_BackfilledTextThatIsNotValid_CountsInEachRow()
	{
		AssertTyped(
			"""
			textextract 2

			field PORT  `\S+`
			field TOTAL `\S+`  as uint  backfill

			at-end discard

			state Start
					match `port\s+{{PORT}}\s*$` then emit
					match `total\s+{{TOTAL}}\s*$`
			""",
			"""
			port a
			port b
			total x
			""",
			"""
			{"PORT": "a", "TOTAL": "x"}
			{"PORT": "b", "TOTAL": "x"}
			""",
			Stats(3, 0, 3, 2, 0),
			["TX1101 0:0"]);
	}

	/// <summary>The options decide on the text: a <c>required</c> field is satisfied by a text that is not valid for its type.</summary>
	[Fact]
	public void Extract_RequiredTypedField_IsSatisfiedByATextThatIsNotValid()
	{
		AssertTyped(
			"""
			textextract 2

			field N  `\S+`  as int  required

			state Start
					match `{{N}}` then emit
			""",
			"""
			abc
			12
			""",
			"""
			{"N": "abc"}
			{"N": 12}
			""",
			Stats(2, 0, 2, 2, 0),
			["TX1101 0:0"]);
	}

	/// <summary>A field without <c>as</c> in a template of version 2 returns text that looks typed unchanged, and without a typed value (the version 1 contract of section 5).</summary>
	/// <param name="text">The captured text.</param>
	[Theory]
	[MemberData(nameof(TextsThatLookTyped))]
	public void Extract_UntypedFieldOfVersion2_TextThatLooksTypedStaysAString(string text)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(text);
		TextExtractTemplate template = Compile(
			"""
			textextract 2

			field V  `\S+`
			field L  `\S+`  collect

			state Start
					match `v\s+{{V}}\s+{{L}}` then emit
			""");

		// Act
		ExtractResult result = template.Extract("v " + text + " " + text + "\n");

		// Assert
		ExtractRecord record = Assert.Single(result.Records);
		Assert.Empty(result.Diagnostics);
		Assert.Equal(text, record["V"].Text);
		Assert.Equal(FieldType.Text, record["V"].Type);
		Assert.Equal([text], record["L"].Items.ToArray());
	}
}
