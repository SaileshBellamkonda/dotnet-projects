// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Vectors;

/// <summary>
/// The semantic vectors D.39 to D.41 of Appendix D (the example check of format version 2) and the contracts of section 2.5.5 of the TextExtract specification and 8.5 that go with them:
/// <c>CheckExamples</c> runs the input of each example through the template, compares the records with the expectation, and returns one warning for each
/// example that fails; <c>Parse</c> never runs an example.
/// </summary>
[Trait("Spec", "FormatVersion2")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class FormatVersion2ExampleVectorTests
{
	private const string MTU_TEMPLATE =
		"""
		textextract 2

		field IFACE `\S+`
		field MTU   `\d+`  as int

		state Start
				match `{{IFACE}}\s+{{MTU}}\s*$` then emit
		""";

	private const string VERSION_ONE_TEMPLATE =
		"""
		textextract 1

		field IFACE `\S+`
		field MTU   `\d+`

		state Start
				match `{{IFACE}}\s+{{MTU}}\s*$` then emit
		""";

	private const string PASSING_EXAMPLE =
		"""
		example "one"
			input `Gi0/1 1500`
			expect IFACE "Gi0/1", MTU 1500
		""";

	private static TextExtractTemplate Template(string examples, string template = MTU_TEMPLATE)
	{
		return Compile(template + "\n\n" + examples);
	}

	private static string[] Check(TextExtractTemplate template, ExtractOptions? options = null)
	{
		return [.. template.CheckExamples(options, TestContext.Current.CancellationToken).Select(static diagnostic => Position(diagnostic) + " " + diagnostic.Message)];
	}

	/// <summary>D.39: an example passes when the records equal the expected ones; <c>CheckExamples</c> returns no diagnostic.</summary>
	[Fact]
	public void CheckExamples_D39_PassingExample_ReturnsNoDiagnostic()
	{
		// Arrange
		TextExtractTemplate template = Template(PASSING_EXAMPLE);

		// Act
		IReadOnlyList<Diagnostic> diagnostics = template.CheckExamples(cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Empty(diagnostics);
		Assert.Equal(1, template.ExampleCount);
	}

	/// <summary>D.39: a typed field is compared by typed value, so <c>01500</c> and <c>1500</c> are the same integer.</summary>
	[Fact]
	public void CheckExamples_D39_TypedFieldWrittenWithLeadingZeros_PassesAsTheSameInteger()
	{
		// Arrange
		TextExtractTemplate template = Template(PASSING_EXAMPLE.Replace("MTU 1500", "MTU \"01500\"", StringComparison.Ordinal));

		// Act
		IReadOnlyList<Diagnostic> diagnostics = template.CheckExamples(cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Empty(diagnostics);
	}

	/// <summary>D.39: an address written in another notation passes for a <c>mac</c> field.</summary>
	[Fact]
	public void CheckExamples_D39_MacWrittenInDottedForm_PassesAsTheSameAddress()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 2

			field MAC `\S+`  as mac

			state Start
					match `{{MAC}}` then emit

			example "dotted"
				input `aa:bb:cc:dd:ee:ff`
				expect MAC "AABB.CCDD.EEFF"
			""");

		// Act
		IReadOnlyList<Diagnostic> diagnostics = template.CheckExamples(cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Empty(diagnostics);
	}

	/// <summary>D.40: the first cell that differs is reported with both values, at the line of the <c>example</c> keyword.</summary>
	[Fact]
	public void CheckExamples_D40_DifferingCell_ReportsTheFirstCellThatDiffers()
	{
		// Arrange
		TextExtractTemplate template = Template(PASSING_EXAMPLE.Replace("MTU 1500", "MTU 9000", StringComparison.Ordinal));

		// Act
		string[] diagnostics = Check(template);

		// Assert
		Assert.Equal(["TX1111 9:1 Example 'one': record 1, field 'MTU' expects 9000 and the input gives 1500."], diagnostics);
		Assert.Equal(DiagnosticSeverity.Warning, template.CheckExamples(cancellationToken: TestContext.Current.CancellationToken)[0].Severity);
	}

	/// <summary>D.40: a different number of records is reported by count, and the cells are not compared.</summary>
	[Fact]
	public void CheckExamples_D40_WrongNumberOfRecords_ReportsTheCounts()
	{
		// Arrange
		TextExtractTemplate template = Template(PASSING_EXAMPLE + "\n\texpect IFACE \"Gi0/2\", MTU 1\n");

		// Act
		string[] diagnostics = Check(template);

		// Assert
		Assert.Equal(["TX1110 9:1 Example 'one' expects 2 records and the input gives 1."], diagnostics);
	}

	/// <summary>D.40: an extraction that fails (here the limit of records) is reported by the code of its error, and not also by a difference.</summary>
	[Fact]
	public void CheckExamples_D40_ExtractionThatFails_ReportsTheCodeOfTheFailure()
	{
		// Arrange
		TextExtractTemplate template = Template(
			"example \"two\"\n\tinput `Gi0/1 1`\n\tinput `Gi0/2 2`\n\texpect IFACE \"Gi0/1\", MTU 1\n\texpect IFACE \"Gi0/2\", MTU 2\n");
		ExtractOptions options = With(ExtractLimits.Default with { MaxRecords = 1 });

		// Act
		string[] diagnostics = Check(template, options);

		// Assert
		Assert.Equal(["TX1112 9:1 Example 'two': the extraction failed with TX1004."], diagnostics);
	}

	/// <summary>D.40: a template with a failing example is a valid template, and <c>Parse</c> and <c>Extract</c> never run an example.</summary>
	[Fact]
	public void Parse_D40_TemplateWithAFailingExample_IsValidAndExtractsNormally()
	{
		// Arrange
		TextExtractTemplate template = Template(PASSING_EXAMPLE.Replace("MTU 1500", "MTU 9000", StringComparison.Ordinal));

		// Act
		ExtractResult result = template.Extract("Gi0/5 7\n");

		// Assert
		Assert.True(result.Succeeded);
		Assert.Empty(result.Diagnostics);
		Assert.Equal(["""{"IFACE": "Gi0/5", "MTU": 7}"""], TypedRecordRendering.Render(result));
	}

	/// <summary>D.41: two examples, the second differing: one diagnostic, at the line of the second <c>example</c>, and the examples are checked in file order.</summary>
	[Fact]
	public void CheckExamples_D41_TwoExamplesOneFailing_ReturnsOneDiagnosticForTheFailingExample()
	{
		// Arrange
		TextExtractTemplate template = Template(
			PASSING_EXAMPLE + "\nexample \"two\"\n\tinput `Gi0/2 2`\n\texpect IFACE \"Gi0/2\", MTU 3\n");

		// Act
		string[] diagnostics = Check(template);

		// Assert
		Assert.Equal(["TX1111 12:1 Example 'two': record 1, field 'MTU' expects 3 and the input gives 2."], diagnostics);
	}

	/// <summary>D.41: every failing example gives its own diagnostic, in the order of the examples.</summary>
	[Fact]
	public void CheckExamples_D41_TwoFailingExamples_ReturnsTheDiagnosticsInFileOrder()
	{
		// Arrange
		TextExtractTemplate template = Template(
			"example \"a\"\n\tinput `Gi0/1 1`\n\texpect IFACE \"Gi0/1\", MTU 2\nexample \"b\"\n\tinput `Gi0/1 1`\n");

		// Act
		string[] diagnostics = Check(template);

		// Assert
		Assert.Equal(
			[
				"TX1111 9:1 Example 'a': record 1, field 'MTU' expects 2 and the input gives 1.",
				"TX1110 12:1 Example 'b' expects 0 records and the input gives 1.",
			],
			diagnostics);
	}

	/// <summary>An example with no <c>expect</c> line expects no record: it passes when no rule fires.</summary>
	[Fact]
	public void CheckExamples_ExampleWithoutExpectLines_ExpectsNoRecord()
	{
		// Arrange
		TextExtractTemplate template = Template("example \"none\"\n\tinput `not an interface line`\n");

		// Act
		IReadOnlyList<Diagnostic> diagnostics = template.CheckExamples(cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Empty(diagnostics);
	}

	/// <summary>A field that is not named in an <c>expect</c> line is expected empty.</summary>
	[Fact]
	public void CheckExamples_FieldNotNamed_IsExpectedEmpty()
	{
		// Arrange
		TextExtractTemplate template = Template("example \"partial\"\n\tinput `Gi0/1 1500`\n\texpect IFACE \"Gi0/1\"\n");

		// Act
		string[] diagnostics = Check(template);

		// Assert
		Assert.Equal(["TX1111 9:1 Example 'partial': record 1, field 'MTU' expects \"\" and the input gives 1500."], diagnostics);
	}

	/// <summary>A captured text that was not valid for the type stays a text and is never equal to an expected typed value.</summary>
	[Fact]
	public void CheckExamples_CapturedTextNotValidForTheType_NeverEqualsAnExpectedValue()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 2

			field IFACE `\S+`
			field MTU   `\S+`  as int

			state Start
					match `{{IFACE}}\s+{{MTU}}` then emit

			example "bad"
				input `Gi0/1 abc`
				expect IFACE "Gi0/1", MTU 5
			""");

		// Act
		string[] diagnostics = Check(template);

		// Assert
		Assert.Equal(["TX1111 9:1 Example 'bad': record 1, field 'MTU' expects 5 and the input gives \"abc\"."], diagnostics);
	}

	/// <summary>A field without a type is compared by text, ordinally: <c>007</c> is not <c>7</c>.</summary>
	[Fact]
	public void CheckExamples_UntypedField_IsComparedByText()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 2

			field N `\d+`

			state Start
					match `{{N}}` then emit

			example "text"
				input `007`
				expect N 7
			""");

		// Act
		string[] diagnostics = Check(template);

		// Assert
		Assert.Equal(["TX1111 8:1 Example 'text': record 1, field 'N' expects \"7\" and the input gives \"007\"."], diagnostics);
	}

	/// <summary>A <c>collect</c> field is given once per item, and the items are compared in order.</summary>
	[Fact]
	public void CheckExamples_ListField_IsComparedItemByItem()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 2

			field HOST  `\S+`
			field PORTS `\S+`  collect

			state Start
					match `host\s+{{HOST}}`
					match `port\s+{{PORTS}}`
					match `end` then emit

			example "ports"
				input `host a`
				input `port 1`
				input `port 2`
				input `end`
				expect HOST "a", PORTS 1, PORTS 2
			example "swapped"
				input `host a`
				input `port 1`
				input `port 2`
				input `end`
				expect HOST "a", PORTS 2, PORTS 1
			""");

		// Act
		string[] diagnostics = Check(template);

		// Assert
		Assert.Equal(["TX1111 17:1 Example 'swapped': record 1, field 'PORTS' expects [\"2\", \"1\"] and the input gives [\"1\", \"2\"]."], diagnostics);
	}

	/// <summary>The empty string is a valid value of a typed field and expects the empty cell, as if the field were not named.</summary>
	[Fact]
	public void CheckExamples_EmptyStringForTypedField_ExpectsTheEmptyCell()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 2

			field IFACE `\S+`
			field MTU   `\d+`  as int

			state Start
					match `{{IFACE}}(\s+{{MTU}})?\s*$` then emit

			example "empty"
				input `Gi0/2`
				expect IFACE "Gi0/2", MTU ""
			example "not empty"
				input `Gi0/1 1500`
				expect IFACE "Gi0/1", MTU ""
			""");

		// Act
		string[] diagnostics = Check(template);

		// Assert
		Assert.Equal(["TX1111 12:1 Example 'not empty': record 1, field 'MTU' expects \"\" and the input gives 1500."], diagnostics);
	}

	/// <summary>A bare Boolean is converted with the type of the field like a string: <c>yes</c> in the input is the same Boolean as <c>true</c> in the expectation.</summary>
	[Fact]
	public void CheckExamples_BareBooleanForBoolField_ComparesByTypedValue()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 2

			field NAME `\S+`
			field FLAG `\S+`  as bool

			state Start
					match `{{NAME}}\s+{{FLAG}}` then emit

			example "bare"
				input `a yes`
				expect NAME "a", FLAG true
			example "string"
				input `b Off`
				expect NAME "b", FLAG "false"
			""");

		// Act
		IReadOnlyList<Diagnostic> diagnostics = template.CheckExamples(cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Empty(diagnostics);
	}

	/// <summary>A template of version 1 has no example, and <c>CheckExamples</c> returns an empty list.</summary>
	[Fact]
	public void CheckExamples_TemplateOfVersion1_ReturnsNoDiagnostic()
	{
		// Arrange
		TextExtractTemplate template = Compile(VERSION_ONE_TEMPLATE);

		// Act
		IReadOnlyList<Diagnostic> diagnostics = template.CheckExamples(cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Empty(diagnostics);
		Assert.Equal(0, template.ExampleCount);
	}

	/// <summary>Options that are not valid make <c>CheckExamples</c> throw, as every method that takes options (section 8.4).</summary>
	[Fact]
	public void CheckExamples_InvalidOptions_ThrowsArgumentOutOfRangeException()
	{
		// Arrange
		TextExtractTemplate template = Template(PASSING_EXAMPLE);
		ExtractOptions options = With(ExtractLimits.Default with { MaxRecords = 0 });

		// Act
		Exception? thrown = Record.Exception(() => template.CheckExamples(options, TestContext.Current.CancellationToken));

		// Assert
		Assert.IsType<ArgumentOutOfRangeException>(thrown);
	}
}
