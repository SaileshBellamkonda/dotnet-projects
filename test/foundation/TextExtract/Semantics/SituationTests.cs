// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Semantics;

/// <summary>Tests of the situations table of section 3.9 of the TextExtract specification, one behaviour each.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class SituationTests
{
	private const string SIMPLE_TEMPLATE = "textextract 1\nfield A `\\S+`\nstate Start\n  match `a\\s+{{A}}`\n  match `go` then emit\n";

	/// <summary>A line that matches no rule of the current state is dropped without any effect on the cells.</summary>
	[Fact]
	public void Extract_LineMatchingNoRule_IsDroppedWithoutEffectOnTheCells()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\S+`

			state Start
					match `a\s+{{A}}`
					match `go` then emit
			""",
			"""
			a 1
			zzz
			go
			""",
			"""
			{"A": "1"}
			""",
			Stats(3, 1, 2, 1, 0));
	}

	/// <summary>Blank input has no lines: success, no records, no diagnostics, all statistics zero, whatever the input form.</summary>
	[Fact]
	public void Extract_BlankInput_SucceedsWithNothing()
	{
		// Arrange
		TextExtractTemplate template = Compile(SIMPLE_TEMPLATE);

		// Act & Assert
		foreach (InputForm form in AllForms())
		{
			ExtractResult result = RunForm(template, string.Empty, form);
			Assert.True(result.Succeeded, form.ToString());
			Assert.Empty(result.Records);
			Assert.Empty(result.Diagnostics);
			Assert.Equal(Stats(0, 0, 0, 0, 0), result.Statistics);
			Assert.Equal(["A"], result.FieldNames.ToArray());
		}
	}

	/// <summary>Input of only empty lines: the empty lines are examined like any line, and a rule such as <c>\s*$</c> matches them.</summary>
	[Fact]
	public void Extract_OnlyEmptyLines_AreExaminedLikeAnyLine()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\S+`

			state Start
					match `\s*$`
					match `a\s+{{A}}` then emit
			""",
			"\n\n\n",
			string.Empty,
			Stats(3, 0, 3, 0, 0));
	}

	/// <summary>Input of only empty lines that no rule matches: each is unmatched, and the extraction reports that no rule matched.</summary>
	[Fact]
	public void Extract_OnlyEmptyLinesWithoutMatchingRule_AreUnmatchedAndWarned()
	{
		// Arrange
		TextExtractTemplate template = Compile(SIMPLE_TEMPLATE);

		// Act
		ExtractResult result = template.Extract("\n\n");

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(Stats(2, 2, 0, 0, 0), result.Statistics);
		Diagnostic warning = Assert.Single(result.Diagnostics);
		Assert.Equal("TX1010", warning.Code);
	}

	/// <summary>The last line of an input without a final terminator is processed like any other, whatever the input form.</summary>
	[Fact]
	public void Extract_NoFinalNewline_TheLastLineIsProcessed()
	{
		AssertVectorText(
			SIMPLE_TEMPLATE,
			"a 1\ngo\na 2\ngo",
			"""
			{"A": "1"}
			{"A": "2"}
			""",
			Stats(4, 0, 4, 2, 0));
	}

	/// <summary>A group that matched empty gives an empty item to a list, and a group that did not take part gives nothing.</summary>
	[Fact]
	public void Extract_ListGroupThatMatchedEmptyOrDidNotTakePart_AppendsEmptyItemOrNothing()
	{
		AssertVector(
			"""
			textextract 1

			field H  `\S+`
			field L  `\d*`  collect

			state Start
					match `h\s+{{H}}(\s+l{{L}})?` then emit
			""",
			"""
			h a l
			h b
			h c l5
			""",
			"""
			{"H": "a", "L": [""]}
			{"H": "b", "L": []}
			{"H": "c", "L": ["5"]}
			""",
			Stats(3, 0, 3, 3, 0));
	}

	/// <summary>A group that did not take part assigns the empty text to a scalar, overwriting what the cell held.</summary>
	[Fact]
	public void Extract_ScalarGroupThatDidNotTakePart_OverwritesTheCellWithEmptyText()
	{
		AssertVector(
			"""
			textextract 1

			field H  `\S+`
			field S  `\d+`

			state Start
					match `s\s+{{S}}`
					match `h\s+{{H}}(\s+s{{S}})?` then emit
			""",
			"""
			s 9
			h a
			""",
			"""
			{"H": "a", "S": ""}
			""",
			Stats(2, 0, 2, 1, 0));
	}

	/// <summary>A <c>goto</c> to an undeclared state is a template error (TX0220), so the template is not usable.</summary>
	[Fact]
	public void Parse_GotoToUndeclaredState_IsTX0220()
	{
		// Arrange
		string source = "textextract 1\nfield A `\\S+`\nstate Start\n  match `{{A}}` then goto Nowhere\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		Assert.False(result.Succeeded);
		Assert.Null(result.Template);
		Assert.Contains(result.Diagnostics, static diagnostic => diagnostic.Code == "TX0220");
	}

	/// <summary>An empty template text, or one with only comments, is rejected with TX0002, TX0109 and TX0204.</summary>
	/// <param name="source">The template text.</param>
	[Theory]
	[InlineData("")]
	[InlineData("# a template that holds nothing but a comment\n")]
	[InlineData("\n\n# one\n# two\n\n")]
	public void Parse_EmptyTemplateOrOnlyComments_ReportsNoHeaderNoFieldsNoStates(string source)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(source);

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		Assert.False(result.Succeeded);
		string[] codes = [.. result.Diagnostics.Select(static diagnostic => diagnostic.Code).Order(StringComparer.Ordinal)];
		Assert.Equal(["TX0002", "TX0109", "TX0204"], codes);
	}

	/// <summary>A header alone is rejected with TX0109 and TX0204.</summary>
	[Fact]
	public void Parse_HeaderOnly_ReportsNoFieldsAndNoStates()
	{
		// Act
		TemplateParseResult result = TextExtractTemplate.Parse("textextract 1\n");

		// Assert
		Assert.False(result.Succeeded);
		string[] codes = [.. result.Diagnostics.Select(static diagnostic => diagnostic.Code).Order(StringComparer.Ordinal)];
		Assert.Equal(["TX0109", "TX0204"], codes);
	}

	/// <summary>A state without rules is legal: every line read in it is dropped and the end of the input is handled normally.</summary>
	[Fact]
	public void Extract_StateWithoutRulesAsTheOnlyState_DropsEveryLineAndWarnsThatNothingMatched()
	{
		// Arrange
		TextExtractTemplate template = Compile("textextract 1\nfield A `\\S+`\nstate Start\n");

		// Act
		ExtractResult result = template.Extract("a\nb\n");

		// Assert
		Assert.True(result.Succeeded);
		Assert.Empty(result.Records);
		Assert.Equal(Stats(2, 2, 0, 0, 0), result.Statistics);
		Assert.Equal("TX1010", Assert.Single(result.Diagnostics).Code);
	}

	/// <summary>Lines unmatched in the middle do not disturb later matching.</summary>
	[Fact]
	public void Extract_UnmatchedLinesBetweenMatches_DoNotDisturbTheRun()
	{
		AssertVector(
			"""
			textextract 1

			field A  `\S+`

			state Start
					match `a\s+{{A}}` then emit
			""",
			"""
			noise
			a 1
			more noise

			a 2
			""",
			"""
			{"A": "1"}
			{"A": "2"}
			""",
			Stats(5, 3, 2, 2, 0));
	}
}
