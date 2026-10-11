// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.RunTime;

/// <summary>
/// Tests of the guarantees of the line screen (section 4.3 of the TextExtract specification): a rule that has a screen never hands a line it does not match to the
/// backtracking engine, the screen is built from the anchored pattern, and a rule without a screen still works. Includes the vectors
/// E.SCREEN-1 and E.SCREEN-2 of Appendix E, which depend on how the platform's regular-expression engine behaves under a timeout: they
/// would time out without the screen, so success under a short timeout is the proof, and the time taken is only bounded generously.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class ScreeningTests
{
	private static readonly string PATHOLOGICAL_LINE = new string('a', 50) + "c";

	private static TemplateOptions Timeout(double milliseconds)
	{
		return TemplateOptions.Default with { MatchTimeout = TimeSpan.FromMilliseconds(milliseconds) };
	}

	/// <summary>E.SCREEN-1: the screen rejects the line in linear time, so the backtracking engine is never run and nothing times out.</summary>
	[Fact]
	public void Extract_EScreen1_ScreenRejectsThePathologicalLineAtOnce()
	{
		// Arrange
		TextExtractTemplate template = TextExtractTemplate.ParseOrThrow(
			Fence(
				"""
				textextract 1
				field X `(a|aa)+`
				state S
						match `{{X}}b`
				"""),
			Timeout(250));

		// Act & Assert
		foreach (InputForm form in AllForms())
		{
			Stopwatch stopwatch = Stopwatch.StartNew();
			ExtractResult result = RunForm(template, PATHOLOGICAL_LINE + "\n", form);
			stopwatch.Stop();
			Assert.True(result.Succeeded, form + ": " + string.Join("; ", result.Diagnostics.Select(static diagnostic => diagnostic.ToString())));
			Assert.Empty(result.Records);
			Diagnostic warning = Assert.Single(result.Diagnostics);
			Assert.Equal("TX1010", warning.Code);
			Assert.Equal(0, warning.Line);
			Assert.Equal(0, warning.Column);
			Assert.Equal("1 lines were read but no rule matched any of them.", warning.Message);
			Assert.Equal(Stats(1, 1, 0, 0, 0), result.Statistics);
			Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(30), "The screen did not reject the line in a generous time: " + stopwatch.Elapsed);
		}

		Assert.Equal(0, template.BacktrackingRuleCount);
	}

	/// <summary>E.SCREEN-2: the screen includes the start anchor, so a pattern that can match the empty text is not accepted at the end of the line.</summary>
	[Fact]
	public void Extract_EScreen2_AnchoredScreenRejectsALineThatOnlyMatchesTheEmptyTextAtItsEnd()
	{
		// Arrange
		TextExtractTemplate template = TextExtractTemplate.ParseOrThrow(
			Fence(
				"""
				textextract 1
				field OK `y`
				state S
						match `{{OK}}`
						match `(\s*-*)*\s*$`
				"""),
			Timeout(250));
		string line = new string(' ', 40) + "x";

		// Act & Assert
		foreach (InputForm form in AllForms())
		{
			Stopwatch stopwatch = Stopwatch.StartNew();
			ExtractResult result = RunForm(template, line + "\n", form);
			stopwatch.Stop();
			Assert.True(result.Succeeded, form + ": " + string.Join("; ", result.Diagnostics.Select(static diagnostic => diagnostic.ToString())));
			Assert.Empty(result.Records);
			Assert.Equal("TX1010", Assert.Single(result.Diagnostics).Code);
			Assert.Equal("1 lines were read but no rule matched any of them.", result.Diagnostics[0].Message);
			Assert.Equal(Stats(1, 1, 0, 0, 0), result.Statistics);
			Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(30), "The screen did not reject the line in a generous time: " + stopwatch.Elapsed);
		}
	}

	/// <summary>The screen rejects very long hostile lines in linear time, far past what the backtracking engine could do within the timeout.</summary>
	[Fact]
	public void Extract_VeryLongHostileLine_IsRejectedByTheScreenWithoutTimeout()
	{
		// Arrange
		TextExtractTemplate template = TextExtractTemplate.ParseOrThrow(
			Fence(
				"""
				textextract 1
				field X `(a|aa)+`
				state S
						match `{{X}}b`
				"""),
			Timeout(5000));
		string line = new string('a', 60_000) + "c";

		// Act
		Stopwatch stopwatch = Stopwatch.StartNew();
		ExtractResult result = template.Extract(line + "\n");
		stopwatch.Stop();

		// Assert
		Assert.True(result.Succeeded);
		Assert.Equal(Stats(1, 1, 0, 0, 0), result.Statistics);
		Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(30), "The screen did not reject the line in a generous time: " + stopwatch.Elapsed);
	}

	/// <summary>A line that the screened rule does match is extracted with the right captures.</summary>
	[Fact]
	public void Extract_ScreenedRuleOnAMatchingLine_ExtractsTheCaptures()
	{
		AssertVector(
			"""
			textextract 1

			field X  `(a|aa)+`

			state S
					match `{{X}}b` then emit
			""",
			"""
			aaab
			aac
			ab
			""",
			"""
			{"X": "aaa"}
			{"X": "a"}
			""",
			Stats(3, 1, 2, 2, 0));
	}

	/// <summary>A rule whose pattern can match the empty text matches lines of blanks and dashes, which the anchored screen accepts.</summary>
	[Fact]
	public void Extract_PatternThatCanMatchTheEmptyText_MatchesOnlyFromTheStartOfTheLine()
	{
		AssertVector(
			"""
			textextract 1

			field OK  `y`

			state S
					match `{{OK}}` then emit
					match `(\s*-*)*\s*$`
			""",
			"""
			y
					--  -
			x
			-
			""",
			"""
			{"OK": "y"}
			""",
			Stats(4, 1, 3, 1, 0));
	}

	/// <summary>The constructs that the non-backtracking engine does not support leave a rule without a screen, which is counted, and the rule still works.</summary>
	/// <param name="pattern">The rule pattern, with one reference to the field F (a digit).</param>
	/// <param name="matching">A line the rule matches, whose capture is the digit 5.</param>
	/// <param name="notMatching">A line the rule does not match.</param>
	[Theory]
	[InlineData("a{{F}}(?=;)", "a5;", "a5,")]
	[InlineData("\\d(?<=\\d)a{{F}}", "5a5", "xa5")]
	[InlineData("a(?!b){{F}}", "a5", "ab5")]
	[InlineData("(?>a+){{F}}", "aaa5", "bbb5")]
	[InlineData("(?(?=x)xa|yb){{F}}", "xa5", "zz5")]
	[InlineData("\\G{{F}}", "5", "a5")]
	[InlineData("(?:a(?<!b)|c){{F}}", "c5", "d5")]
	public void Extract_RuleWithoutScreen_CountsAsBacktrackingAndStillWorks(string pattern, string matching, string notMatching)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(pattern);
		ArgumentNullException.ThrowIfNull(matching);
		ArgumentNullException.ThrowIfNull(notMatching);
		TemplateParseResult parsed = TextExtractTemplate.Parse(Fence("textextract 1\nfield F `\\d`\nstate S\n  match `" + pattern.Replace("`", "``", StringComparison.Ordinal) + "` then emit"));
		Assert.True(parsed.Succeeded, string.Join("; ", parsed.Diagnostics.Select(static diagnostic => diagnostic.ToString())));
		TextExtractTemplate template = parsed.Template!;

		// Act
		ExtractResult result = template.Extract(matching + "\n" + notMatching + "\n");

		// Assert
		Assert.Equal(1, template.BacktrackingRuleCount);
		Assert.Contains(parsed.Diagnostics, static diagnostic => diagnostic.Code == "TX0310");
		Assert.Equal(["""{"F": "5"}"""], Render(result));
		Assert.Equal(Stats(2, 1, 1, 1, 0), result.Statistics);
	}

	/// <summary>A rule without any of those constructs has a screen and is not counted as backtracking.</summary>
	[Fact]
	public void BacktrackingRuleCount_RulesWithoutUnsupportedConstructs_IsZero()
	{
		// Arrange & Act
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field F  `\d`
			field G  `[a-z]+`

			state S
					match `a{{F}}`
					match `{{G}}(\s+\d)*`
					match `x|y|z`
			""");

		// Assert
		Assert.Equal(0, template.BacktrackingRuleCount);
		Assert.Equal(3, template.RuleCount);
	}

	/// <summary>Only the rules that use an unsupported construct count as backtracking.</summary>
	[Fact]
	public void BacktrackingRuleCount_MixedRules_CountsOnlyTheRulesWithoutScreen()
	{
		// Arrange & Act
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field F  `\d`

			state S
					match `a{{F}}`
					match `b{{F}}(?=;)`
					match `c{{F}}`
					match `(?<=d)e{{F}}`
			""");

		// Assert
		Assert.Equal(2, template.BacktrackingRuleCount);
		Assert.Equal(4, template.RuleCount);
	}

	/// <summary>A construct inside a character class or after a backslash is not a construct: the rule keeps its screen.</summary>
	[Fact]
	public void BacktrackingRuleCount_ConstructsInsideClassesAndEscapes_AreNotCounted()
	{
		// Arrange & Act
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field F  `\d`

			state S
					match `[(?=]a{{F}}`
					match `\(\?=a{{F}}`
			""");

		// Assert
		Assert.Equal(0, template.BacktrackingRuleCount);
	}

	/// <summary>The fixed counts do not change with extraction: running the template does not alter the number of backtracking rules.</summary>
	[Fact]
	public void BacktrackingRuleCount_AfterExtraction_IsUnchanged()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field F  `\d`

			state S
					match `a{{F}}`
					match `b{{F}}(?=;)`
			""");
		int before = template.BacktrackingRuleCount;

		// Act
		_ = template.Extract("a1\nb2;\nb3\n");

		// Assert
		Assert.Equal(before, template.BacktrackingRuleCount);
		Assert.Equal(1, template.BacktrackingRuleCount);
	}

	/// <summary>A line that the screen rejects allocates nothing: the allocation of a run does not grow with the number of rejected lines (section 8.1).</summary>
	[Fact]
	public void Extract_LinesRejectedByTheScreen_AllocateNothingPerLine()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field V  `\d+`

			state S
					match `value\s+{{V}}` then emit
			""");
		string small = string.Concat(Enumerable.Repeat("some other line of text that no rule matches\n", 20_000));
		string large = string.Concat(Enumerable.Repeat("some other line of text that no rule matches\n", 40_000));

		// Act
		long smallBytes = AllocatedBy(template, small);
		long largeBytes = AllocatedBy(template, large);

		// Assert
		Assert.True(largeBytes - smallBytes < 16_384, "Allocation grows with the lines: " + Inv(smallBytes) + " bytes for 20,000 lines, " + Inv(largeBytes) + " bytes for 40,000.");
	}

	/// <summary>A rule without a screen that fails to match allocates nothing either: the failed match is the shared empty one.</summary>
	[Fact]
	public void Extract_LinesFailingAnUnscreenedRule_AllocateNothingPerLine()
	{
		// Arrange
		TextExtractTemplate template = Compile(
			"""
			textextract 1

			field V  `\d+`

			state S
					match `(?=value)value\s+{{V}}` then emit
			""");
		string small = string.Concat(Enumerable.Repeat("some other line of text that no rule matches\n", 20_000));
		string large = string.Concat(Enumerable.Repeat("some other line of text that no rule matches\n", 40_000));

		// Act
		long smallBytes = AllocatedBy(template, small);
		long largeBytes = AllocatedBy(template, large);

		// Assert
		Assert.Equal(1, template.BacktrackingRuleCount);
		Assert.True(largeBytes - smallBytes < 16_384, "Allocation grows with the lines: " + Inv(smallBytes) + " bytes for 20,000 lines, " + Inv(largeBytes) + " bytes for 40,000.");
	}

	private static long AllocatedBy(TextExtractTemplate template, string text)
	{
		_ = template.Extract(text);
		_ = template.Extract(text);
		long before = GC.GetAllocatedBytesForCurrentThread();
		_ = template.Extract(text);
		return GC.GetAllocatedBytesForCurrentThread() - before;
	}

	/// <summary>Both engines are given the line alone: a rule with a screen and one without agree on a line that has no match.</summary>
	[Fact]
	public void Extract_ScreenedAndUnscreenedRulesOnTheSameLines_AgreeOnWhatMatches()
	{
		// Arrange
		TextExtractTemplate screened = Compile(
			"""
			textextract 1

			field F  `\d+`

			state S
					match `n{{F}}$` then emit
			""");
		TextExtractTemplate unscreened = Compile(
			"""
			textextract 1

			field F  `\d+`

			state S
					match `(?=n)n{{F}}$` then emit
			""");
		string text = "n1\nn22 \nn\nx3\nn444\n n5\nn6x\n";

		// Act
		ExtractResult withScreen = screened.Extract(text);
		ExtractResult withoutScreen = unscreened.Extract(text);

		// Assert
		Assert.Equal(0, screened.BacktrackingRuleCount);
		Assert.Equal(1, unscreened.BacktrackingRuleCount);
		Assert.Equal(Render(withScreen), Render(withoutScreen));
		Assert.Equal(withScreen.Statistics, withoutScreen.Statistics);
		Assert.Equal(["""{"F": "1"}""", """{"F": "444"}"""], Render(withScreen));
	}
}
