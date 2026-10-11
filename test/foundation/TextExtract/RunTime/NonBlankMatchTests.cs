// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.RunTime;

/// <summary>Tests of <see cref="ExtractResult.MatchedNonBlankLine"/>: whether a rule matched a line that holds more than white space.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines.")]
public sealed class NonBlankMatchTests
{
	private const string BLANKS_AND_ROWS = "textextract 1\nfield ID `\\S+` key\nat-end discard\nstate Start\n  match `^\\s*$`\n  match `\\s*row\\s+{{ID}}`\n";

	private const string BLANKS_ONLY = "textextract 1\nfield ID `\\S+` key\nat-end discard\nstate Start\n  match `^\\s*$`\n";

	private const string ROWS = "textextract 1\nfield ID `\\S+` key\nstate Start\n  match `row\\s+{{ID}}` then emit\n";

	/// <summary>Every input form says the same: only a rule that matched a line with a character other than white space counts.</summary>
	/// <param name="text">The input.</param>
	/// <param name="matches">The number of rule matches of the run.</param>
	/// <param name="expected">Whether one of them was on a line that is not blank.</param>
	[Theory]
	[InlineData("", 0L, false)]
	[InlineData("\n\n\n", 3L, false)]
	[InlineData("  \n\t\n", 2L, false)]
	[InlineData(" \n", 1L, false)]
	[InlineData("other\n\n", 1L, false)]
	[InlineData("other\n", 0L, false)]
	[InlineData("\nrow 1\n", 2L, true)]
	[InlineData("row 1\n\n", 2L, true)]
	[InlineData("   row 1   ", 1L, true)]
	public void Extract_SaysWhetherARuleMatchedALineThatIsNotBlank(string text, long matches, bool expected)
	{
		// Arrange
		TextExtractTemplate template = Compile(BLANKS_AND_ROWS);

		// Act & Assert
		foreach (InputForm form in AllForms())
		{
			ExtractResult result = RunForm(template, text, form);
			Assert.True(result.Succeeded, form.ToString());
			Assert.Equal(matches, result.Statistics.RuleMatches);
			Assert.True(expected == result.MatchedNonBlankLine, form.ToString());
		}
	}

	/// <summary>A rule that falls through to the next line counts as every other rule does.</summary>
	[Fact]
	public void Extract_RuleThatContinues_Counts()
	{
		// Arrange
		TextExtractTemplate template = Compile("textextract 1\nfield ID `\\S+`\nat-end discard\nstate Start\n  match `.` then fall-through\n  match `NEVER`\n");

		// Act
		ExtractResult result = template.Extract("x\n");

		// Assert
		Assert.True(result.MatchedNonBlankLine);
	}

	/// <summary>A run that a rule ends with an error reports what it had seen.</summary>
	[Fact]
	public void Extract_AbortingRule_Counts()
	{
		// Arrange
		TextExtractTemplate template = Compile("textextract 1\nfield ID `\\S+` key\nstate Start\n  match `.` then abort \"stop\"\n");

		// Act
		ExtractResult result = template.Extract("x\n");

		// Assert
		Assert.False(result.Succeeded);
		Assert.True(result.MatchedNonBlankLine);
	}

	/// <summary>The first template of a set provides the rows, so only it decides.</summary>
	/// <param name="first">The first template of the set.</param>
	/// <param name="second">The second template.</param>
	/// <param name="text">The input.</param>
	/// <param name="expected">Whether the first template matched a line that is not blank.</param>
	[Theory]
	[InlineData(BLANKS_ONLY, ROWS, "\nrow 1\n", false)]
	[InlineData(BLANKS_AND_ROWS, BLANKS_ONLY, "\nrow 1\n", true)]
	public void Extract_Set_TheFirstTemplateDecides(string first, string second, string text, bool expected)
	{
		// Arrange
		TemplateSetResult created = TemplateSet.Create("set", [Compile(first), Compile(second)], ["first", "second"]);
		TemplateSet set = Assert.IsType<TemplateSet>(created.Set);

		// Act & Assert
		foreach (InputForm form in AllForms())
		{
			ExtractResult result = RunForm(set, text, form);
			Assert.True(result.Succeeded, form.ToString());
			Assert.True(expected == result.MatchedNonBlankLine, form.ToString());
		}
	}

	/// <summary>A set whose second template fails still says what the first one saw.</summary>
	[Fact]
	public void Extract_SetThatFailsInALaterTemplate_KeepsTheFactOfTheFirst()
	{
		// Arrange
		TemplateSetResult created = TemplateSet.Create(
			"set",
			[Compile(ROWS), Compile("textextract 1\nfield ID `\\S+` key\nstate Start\n  match `.` then abort \"stop\"\n")],
			["first", "second"]);
		TemplateSet set = Assert.IsType<TemplateSet>(created.Set);

		// Act
		ExtractResult result = set.Extract("row 1\n");

		// Assert
		Assert.False(result.Succeeded);
		Assert.True(result.MatchedNonBlankLine);
	}
}
