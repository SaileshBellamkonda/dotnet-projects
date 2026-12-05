// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.TextOperators;

public sealed class JsonLogicTextTransformsTests
{
	#region ExcludeLines and IncludeLines

	[Theory]
	[InlineData(TextLineMatchMode.StartsWith, "b", "a\nc")]
	[InlineData(TextLineMatchMode.EndsWith, "2", "a\nb1\nc")]
	[InlineData(TextLineMatchMode.Contains, "b", "a\nc")]
	[InlineData(TextLineMatchMode.Equals, "B1", "a\nb2\nc")]
	[InlineData(TextLineMatchMode.Regex, "^b\\d$", "a\nc")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldRemoveTheMatchingLines_ForEveryMode(TextLineMatchMode mode, string value, string expected)
		=> Assert.Equal(expected, JsonLogicTextTransforms.ExcludeLines("a\nb1\nb2\nc", mode, value));

	[Theory]
	[InlineData(TextLineMatchMode.StartsWith, "b", "b1\nb2")]
	[InlineData(TextLineMatchMode.EndsWith, "2", "b2")]
	[InlineData(TextLineMatchMode.Contains, "b", "b1\nb2")]
	[InlineData(TextLineMatchMode.Equals, "B1", "b1")]
	[InlineData(TextLineMatchMode.Regex, "^b\\d$", "b1\nb2")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void IncludeLines_ShouldKeepTheMatchingLines_ForEveryMode(TextLineMatchMode mode, string value, string expected)
		=> Assert.Equal(expected, JsonLogicTextTransforms.IncludeLines("a\nb1\nb2\nc", mode, value));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldReturnAnEmptyString_ForANullOrEmptyText()
	{
		Assert.Equal(string.Empty, JsonLogicTextTransforms.ExcludeLines(null, TextLineMatchMode.Contains, "a"));
		Assert.Equal(string.Empty, JsonLogicTextTransforms.ExcludeLines(string.Empty, TextLineMatchMode.Contains, "a"));
		Assert.Equal(string.Empty, JsonLogicTextTransforms.IncludeLines(null, TextLineMatchMode.Contains, "a"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldKeepABlankLine_WhenItDoesNotMatch()
	{
		Assert.Equal("a\n\nc", JsonLogicTextTransforms.ExcludeLines("a\n\nb\nc", TextLineMatchMode.Equals, "b"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldHonourOrdinalForALiteralMode()
	{
		Assert.Equal("Foo", JsonLogicTextTransforms.ExcludeLines("Foo\nfoo", TextLineMatchMode.Equals, "foo", "Ordinal"));
		Assert.Equal(string.Empty, JsonLogicTextTransforms.ExcludeLines("Foo\nfoo", TextLineMatchMode.Equals, "foo", "OrdinalIgnoreCase"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldRejectACultureComparison_ForALiteralMode()
	{
		Assert.Throws<JsonLogicException>(() => JsonLogicTextTransforms.ExcludeLines("a", TextLineMatchMode.Contains, "a", "InvariantCulture"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExcludeLines_ShouldRejectAModeThatIsNotDefined()
	{
		Assert.Throws<JsonLogicException>(() => JsonLogicTextTransforms.ExcludeLines("a", (TextLineMatchMode)99, "a"));
	}

	#endregion

	#region Extract, ExtractAll and Replace

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Extract_ShouldReturnTheDefaultGroup_AndNullWhenNothingMatches()
	{
		Assert.Equal("E42", JsonLogicTextTransforms.Extract("Error code: E42", @"code:\s*(\w+)"));
		Assert.Equal("code: E42", JsonLogicTextTransforms.Extract("Error code: E42", @"code:\s*\w+"));
		Assert.Equal("code: E42", JsonLogicTextTransforms.Extract("Error code: E42", @"code:\s*(\w+)", 0));
		Assert.Null(JsonLogicTextTransforms.Extract("nothing", @"code:\s*(\w+)"));
		Assert.Null(JsonLogicTextTransforms.Extract(null, @"code:\s*(\w+)"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Extract_ShouldSupportNamedGroupsByNumber()
	{
		Assert.Equal("web01", JsonLogicTextTransforms.Extract("host=web01", @"host=(?<name>\w+)"));
		Assert.Equal("web01", JsonLogicTextTransforms.Extract("host=web01", @"host=(?<name>\w+)", 1));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExtractAll_ShouldReturnEveryMatch()
	{
		Assert.Equal(["1", "22", "333"], JsonLogicTextTransforms.ExtractAll("1 22 333", @"(\d+)"));
		Assert.Empty(JsonLogicTextTransforms.ExtractAll(null, @"(\d+)"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Replace_ShouldReplaceEveryMatch_AndRejectANullReplacement()
	{
		Assert.Equal("a#b#", JsonLogicTextTransforms.Replace("a1b22", @"\d+", "#"));
		Assert.Equal(string.Empty, JsonLogicTextTransforms.Replace(null, "a", "b"));
		Assert.Throws<JsonLogicException>(() => JsonLogicTextTransforms.Replace("a", "a", null!));
	}

	#endregion

	#region Normalize

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Normalize_ShouldTrimCollapseAndLowerCase_ByDefault()
	{
		Assert.Equal("disk full on web01", JsonLogicTextTransforms.Normalize("  Disk   FULL\r\n on\tweb01 \n"));
	}

	[Theory]
	[InlineData(false, true, true, " a b c ")]
	[InlineData(true, false, true, "a   b\nc")]
	[InlineData(true, true, false, "A b c")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Normalize_ShouldApplyOnlyTheRequestedSteps(bool trim, bool collapse, bool ignoreCase, string expected)
	{
		// Each case switches one step off for the input "  A   b\nc  "; the other two still apply.
		Assert.Equal(expected, JsonLogicTextTransforms.Normalize("  A   b\nc  ", trim, collapse, ignoreCase));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Normalize_ShouldReturnAnEmptyString_ForANullText()
	{
		Assert.Equal(string.Empty, JsonLogicTextTransforms.Normalize(null));
	}

	#endregion

	#region Validation helpers

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CheckLineFilter_ShouldReturnNull_ForValidArguments()
	{
		Assert.Null(JsonLogicTextTransforms.CheckLineFilter(TextLineMatchMode.StartsWith, "Sent from", null));
		Assert.Null(JsonLogicTextTransforms.CheckLineFilter(TextLineMatchMode.Contains, "x", "Ordinal"));
		Assert.Null(JsonLogicTextTransforms.CheckLineFilter(TextLineMatchMode.Regex, "^a", "IgnoreCase"));
	}

	[Theory]
	[InlineData(TextLineMatchMode.Contains, null)]
	[InlineData(TextLineMatchMode.Contains, "")]
	[InlineData(TextLineMatchMode.Regex, "")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CheckLineFilter_ShouldReportAnEmptyValue(TextLineMatchMode mode, string? value)
		=> Assert.NotNull(JsonLogicTextTransforms.CheckLineFilter(mode, value, null));

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CheckLineFilter_ShouldReportBadOptionsAndUnsupportedRegexes()
	{
		Assert.NotNull(JsonLogicTextTransforms.CheckLineFilter(TextLineMatchMode.Contains, "x", "IgnoreCase"));
		Assert.NotNull(JsonLogicTextTransforms.CheckLineFilter(TextLineMatchMode.Regex, "x", "NotAnOption"));
		Assert.NotNull(JsonLogicTextTransforms.CheckLineFilter(TextLineMatchMode.Regex, "(?<=a)b", null));
		Assert.NotNull(JsonLogicTextTransforms.CheckLineFilter((TextLineMatchMode)99, "x", null));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void CheckRegex_ShouldReturnNullForAValidPattern_AndAMessageOtherwise()
	{
		Assert.Null(JsonLogicTextTransforms.CheckRegex(@"Error code:\s*(\w+)", null));
		Assert.NotNull(JsonLogicTextTransforms.CheckRegex(null, null));
		Assert.NotNull(JsonLogicTextTransforms.CheckRegex(string.Empty, null));
		Assert.NotNull(JsonLogicTextTransforms.CheckRegex("(", null));
		Assert.NotNull(JsonLogicTextTransforms.CheckRegex("(a)\\1", null));
		Assert.NotNull(JsonLogicTextTransforms.CheckRegex("(?>a)", null));
		Assert.NotNull(JsonLogicTextTransforms.CheckRegex("a", "RightToLeft"));
	}

	#endregion

	#region Unsupported constructs

	[Theory]
	[InlineData("(?<=a)b")]
	[InlineData("(?<!a)b")]
	[InlineData("a(?=b)")]
	[InlineData("a(?!b)")]
	[InlineData(@"(a)\1")]
	[InlineData("(?>a)")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Transforms_ShouldRejectAConstructTheLinearTimeEngineCannotEvaluate(string pattern)
	{
		Assert.Throws<JsonLogicException>(() => JsonLogicTextTransforms.Extract("ab", pattern));
		Assert.Throws<JsonLogicException>(() => JsonLogicTextTransforms.ExtractAll("ab", pattern));
		Assert.Throws<JsonLogicException>(() => JsonLogicTextTransforms.Replace("ab", pattern, "x"));
		Assert.Throws<JsonLogicException>(() => JsonLogicTextTransforms.ExcludeLines("ab", TextLineMatchMode.Regex, pattern));
		Assert.Throws<JsonLogicException>(() => JsonLogicTextTransforms.IncludeLines("ab", TextLineMatchMode.Regex, pattern));
	}

	[Theory]
	[InlineData("RightToLeft")]
	[InlineData("ECMAScript")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Transforms_ShouldRejectAnOptionTheLinearTimeEngineCannotHonour(string options)
	{
		Assert.Throws<JsonLogicException>(() => JsonLogicTextTransforms.Extract("ab", "a", null, options));
	}

	#endregion

	#region Text length

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Transforms_ShouldRejectATextLongerThanTheLimit_AndAcceptOneAtTheLimit()
	{
		string atLimit = new('a', JsonLogicTextTransforms.MAX_TEXT_LENGTH);
		string overLimit = atLimit + "a";

		Assert.Equal(atLimit.Length, JsonLogicTextTransforms.Normalize(atLimit, trim: false, collapseWhitespace: false, ignoreCase: false).Length);
		Assert.Throws<JsonLogicException>(() => JsonLogicTextTransforms.ExcludeLines(overLimit, TextLineMatchMode.Contains, "b"));
		Assert.Throws<JsonLogicException>(() => JsonLogicTextTransforms.IncludeLines(overLimit, TextLineMatchMode.Contains, "b"));
		Assert.Throws<JsonLogicException>(() => JsonLogicTextTransforms.Extract(overLimit, "b"));
		Assert.Throws<JsonLogicException>(() => JsonLogicTextTransforms.ExtractAll(overLimit, "b"));
		Assert.Throws<JsonLogicException>(() => JsonLogicTextTransforms.Replace(overLimit, "b", "c"));
		Assert.Throws<JsonLogicException>(() => JsonLogicTextTransforms.Normalize(overLimit));
	}

	#endregion

	#region Many patterns and options

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Extract_ShouldGiveTheSameResult_AfterManyMorePatternsThanACacheHolds()
	{
		Assert.Equal("1", JsonLogicTextTransforms.Extract("cache-reuse-probe-1", "cache-reuse-probe-(\\d+)"));

		for (int index = 0; index < 600; index++)
		{
			Assert.Null(JsonLogicTextTransforms.Extract("text", $"cache-bound-probe-{index}"));
		}

		Assert.Equal("1", JsonLogicTextTransforms.Extract("cache-reuse-probe-1", "cache-reuse-probe-(\\d+)"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Extract_ShouldKeepTheSamePatternWithDifferentOptionsApart()
	{
		Assert.Equal("OPTIONS-PROBE", JsonLogicTextTransforms.Extract("OPTIONS-PROBE", "options-probe", options: "IgnoreCase"));
		Assert.Null(JsonLogicTextTransforms.Extract("OPTIONS-PROBE", "options-probe", options: "None"));
	}

	#endregion

	#region Catastrophic backtracking

	// The rules bound their expressions with a match timeout of their own; the test timeout only ends a run where that fails.
	[Fact(Timeout = 60_000)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Transforms_ShouldFinishQuickly_OnAPatternThatBacktracksCatastrophically()
	{
		string text = new string('a', 60) + "b";

		await Task.Run(
			() =>
			{
				Assert.Null(JsonLogicTextTransforms.Extract(text, "(a+)+$"));
				Assert.Equal(text, JsonLogicTextTransforms.ExcludeLines(text, TextLineMatchMode.Regex, "^(a+)+$x"));
				Assert.Empty(JsonLogicTextTransforms.ExtractAll(text, "(a+)+$"));
				Assert.Equal(text, JsonLogicTextTransforms.Replace(text, "(a+)+$", "x"));
			},
			TestContext.Current.CancellationToken);
	}

	[Fact(Timeout = 60_000)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Transforms_ShouldFinishQuickly_OnAVeryLongText()
	{
		string text = string.Join('\n', Enumerable.Repeat("line of ordinary text with some words", 20_000));

		string kept = await Task.Run(() => JsonLogicTextTransforms.IncludeLines(text, TextLineMatchMode.Regex, "ordinary .* words$"), TestContext.Current.CancellationToken);

		Assert.Equal(text.Length, kept.Length);
	}

	#endregion
}
