// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Examples;

/// <summary>
/// Tests of how the reader treats the <c>example</c>, <c>input</c> and <c>expect</c> lines of a template of format version 2 where the vectors of
/// Appendix E leave a case open: what an invalid example keeps, repeated and combined problems of the cells, the words that are values, the order in
/// which the sections are read, and the words that stay ordinary names.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ExampleReadingTests
{
	private const string HEAD = "textextract 2\nfield OK `y`\nstate S\n  match `{{OK}}`\n";
	private const string TYPED_HEAD = "textextract 2\nfield N `\\d+` as int\nstate S\n  match `{{N}}`\n";

	/// <summary>Source text after the head, and the diagnostics that reading it gives, as <c>CODE line:column</c> joined by a vertical bar.</summary>
	public static TheoryData<string, string> Readings => new()
	{
		// An invalid example keeps reading its clauses: extra tokens after an input are reported, an expect line is checked for its shape only.
		{ "example\n  input `y` x\n", "TX0501 5:1|TX0012 6:13" },
		{ "example\n  expect NOPE \"x\"\n", "TX0501 5:1" },
		{ "example\n  expect OK\n", "TX0501 5:1|TX0505 6:3" },
		{ "example `e`\n  input y\n", "TX0501 5:1|TX0504 6:3" },

		// The first example line, accepted or not, closes the section of declarations.
		{ "example\nfield B `z`\n", "TX0501 5:1|TX0510 6:1" },
		{ "example\nstate T\n", "TX0501 5:1|TX0510 6:1" },
		{ "example \"e\"\nmatch `y`\n", "TX0510 6:1" },

		// A clause before the first example line has no example, and does not take the example that follows.
		{ "input `y`\nexample \"e\"\n", "TX0503 5:1" },
		{ "expect OK \"y\"\nexample \"e\"\n", "TX0503 5:1" },

		// A scalar field given more often than twice is reported at every repetition after the first; an unknown name is reported each time it appears.
		{ "example \"e\"\n  expect OK \"a\", OK \"b\", OK \"c\"\n", "TX0508 6:18|TX0508 6:26" },
		{ "example \"e\"\n  expect NOPE \"a\", NOPE \"b\"\n", "TX0507 6:10|TX0507 6:20" },

		// The cells of a line are read one after the other: the first problem of the line ends it.
		{ "example \"e\"\n  expect `x` \"y\"\n", "TX0505 6:3" },
		{ "example \"e\"\n  expect OK `x`\n", "TX0505 6:3" },
		{ "example \"e\"\n  expect OK , \"y\"\n", "TX0505 6:3" },
		{ "example \"e\"\n  expect OK \"y\", N\n", "TX0505 6:3" },
		{ "example \"e\"\n  expect OK 5 6\n", "TX0506 6:15" },
		{ "example \"e\"\n  expect OK \"y\" , , OK \"z\"\n", "TX0506 6:19" },
		{ "example \"e\"\n  expect ,\n", "TX0506 6:10" },

		// A bare Boolean or integer is a value of a field that has no type, and is its own text.
		{ "example \"e\"\n  expect OK true\n  expect OK false\n  expect OK 0\n  expect OK 007\n  expect OK -5\n", string.Empty },
		{ "example \"e\"\n  expect OK 123456789012345678901234567890\n", string.Empty },

		// The lines of the template that are lexical errors are dropped, inside an example as well.
		{ "example \"e\"\n  input `a\u0001b`\n", "TX0005 6:11" },
		{ "example \"a\u0001b\"\n", "TX0005 5:11" },
	};

	/// <summary>The words that are not a value of an <c>expect</c> line, although they look like one.</summary>
	public static TheoryData<string> BareWordsThatAreNotValues => new()
	{
		"True",
		"FALSE",
		"-",
		"--5",
		"1_0",
		"5x",
		"yes",
		"null",
		"0x10",
	};

	/// <summary>Reading the head followed by the given lines gives exactly the listed diagnostics, in order.</summary>
	/// <param name="tail">The lines after the head.</param>
	/// <param name="expected">The diagnostics as <c>CODE line:column</c> joined by a vertical bar; empty for none.</param>
	[Theory]
	[MemberData(nameof(Readings))]
	public void Parse_ExampleBlock_ReportsExactDiagnostics(string tail, string expected)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(tail);
		ArgumentNullException.ThrowIfNull(expected);

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(HEAD + tail);

		// Assert
		Assert.Equal(expected, string.Join('|', Positions(result)));
		AssertOutcome(result);
	}

	/// <summary>A bare word that is neither an integer nor a Boolean in lower case is not a value (TX0505), at the keyword of the line.</summary>
	/// <param name="word">The word written as a value.</param>
	[Theory]
	[MemberData(nameof(BareWordsThatAreNotValues))]
	public void Parse_BareWordThatIsNotAValue_IsMalformedExpectation(string word)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(word);

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(HEAD + "example \"e\"\n  expect OK " + word + "\n");

		// Assert
		AssertDiagnostics(result, "TX0505 6:3");
	}

	/// <summary>A scalar field that is given twice with a value that is not valid reports both problems, at the second name and at the second value.</summary>
	[Fact]
	public void Parse_DuplicateCellWithInvalidValue_ReportsBothProblems()
	{
		// Arrange
		string source = TYPED_HEAD + "example \"e\"\n  expect N 5, N \"x\"\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0508 6:15", "TX0509 6:17");
		Assert.Equal("The text for field 'N' is not a valid int.", result.Diagnostics[1].Message);
	}

	/// <summary>The checks of the cells are made on the declared fields of the template, so a name is matched exactly, also against a field that a rule never uses.</summary>
	[Fact]
	public void Parse_ExpectNamesFieldThatNoRuleUses_AcceptsTheNameAndWarnsOnce()
	{
		// Arrange
		string source = "textextract 2\nfield OK `y`\nfield U `z`\nstate S\n  match `{{OK}}`\nexample \"e\"\n  expect OK \"y\", U \"z\"\n  expect U \"z\"\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0112 3:7");
		Assert.True(result.Succeeded);
	}

	/// <summary>Reading stops at a limit on counts, so the cells of an example that follows are not examined.</summary>
	[Fact]
	public void Parse_ReadingStoppedByALimit_DoesNotCheckTheCells()
	{
		// Arrange
		string source = "textextract 2\nfield A `a`\nfield B `b`\nstate S\n  match `{{A}}{{B}}`\nexample \"e\"\n  expect NOPE \"x\"\n";
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxFields = 1 });

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		AssertDiagnostics(result, "TX0110 3:1");
	}

	/// <summary>The lines of an example are neither rules nor states: the counts of the template and the names of its states do not change.</summary>
	[Fact]
	public void Parse_Examples_DoNotChangeRulesStatesOrFields()
	{
		// Arrange
		string source = HEAD + "example \"a\"\n  input `y`\n  expect OK \"y\"\nexample \"b\"\n";

		// Act
		TextExtractTemplate template = ParseClean(source);
		TextExtractTemplate plain = ParseClean(HEAD);

		// Assert
		Assert.Equal(2, template.ExampleCount);
		Assert.Equal(plain.RuleCount, template.RuleCount);
		Assert.Equal(plain.StateNames, template.StateNames);
		Assert.Equal(plain.FieldNames, template.FieldNames);
		Assert.Equal(plain.AtEnd, template.AtEnd);
	}

	/// <summary>A comment, a blank line and an <c>at-end</c> line between the clauses of an example do not end it.</summary>
	[Fact]
	public void Parse_CommentsAndBlankLinesBetweenClauses_KeepTheExampleOpen()
	{
		// Arrange
		string source = HEAD + "example \"e\"  # the name\n\n  # the input\n  input `y`\n\nat-end emit\n  expect OK \"y\" # the record\n";

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal(1, template.ExampleCount);
	}

	/// <summary>The names <c>example</c>, <c>input</c> and <c>expect</c> are ordinary words in every version: a field and a state may have them.</summary>
	/// <param name="header">The header line.</param>
	[Theory]
	[InlineData("textextract 1")]
	[InlineData("textextract 2")]
	public void Parse_ExampleWordsAsFieldAndStateNames_AreAccepted(string header)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(header);
		string source = header + "\nfield example `a`\nfield input `b`\nfield expect `c`\nstate input\n  match `{{example}}{{input}}{{expect}}` then goto expect\nstate expect\n  match `x`\n";

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal(["example", "input", "expect"], template.FieldNames);
		Assert.Equal(["input", "expect"], template.StateNames);
	}

	/// <summary>A header that is refused leaves the rules of version 1 in force, so the words of version 2 stay unknown keywords after it.</summary>
	[Fact]
	public void Parse_ExampleAfterARefusedHeader_IsAnUnknownKeyword()
	{
		// Arrange
		string source = "textextract 4\nfield OK `y`\nstate S\n  match `{{OK}}`\nexample \"e\"\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0003 1:13", "TX0011 5:1");
	}

	/// <summary>A second header does not change the version in force: after <c>textextract 1</c> a later <c>textextract 2</c> is a duplicate and the example stays unknown.</summary>
	[Fact]
	public void Parse_SecondHeaderOfVersion2_DoesNotEnableExamples()
	{
		// Arrange
		string source = "textextract 1\ntextextract 2\nfield OK `y`\nstate S\n  match `{{OK}}`\nexample \"e\"\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0009 2:1", "TX0011 6:1");
	}

	/// <summary>The input of an example is a pattern literal taken literally, with tabs and spaces kept and a doubled backtick read as one.</summary>
	[Fact]
	public void Parse_InputWithTabAndSpaces_IsAccepted()
	{
		// Arrange
		string source = HEAD + "example \"e\"\n  input `  y\ty  `\n  input `a``b`\n";

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal(1, template.ExampleCount);
	}
}
