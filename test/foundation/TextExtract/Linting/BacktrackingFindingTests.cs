// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Linting.LintSupport;

namespace GoldBull.TextExtract.Linting;

/// <summary>
/// Tests of <c>TX0604</c>, the warning for a pattern whose repeated parts can split the same text in many ways: a table of risky and safe
/// patterns, with the typical shapes of the converted templates among the safe ones, and the way a finding is positioned and counted.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class BacktrackingFindingTests
{
	private const string NESTED = "a repeated group holds a repetition that can match characters which the rest of the group, or the next repetition of the group, could match";
	private const string ALTERNATIVES = "a repeated group has alternatives that can match the same text";

	// An element that must match: with it after the pattern of a rule, the match can fail, which is when a backtracking engine gives back what a group matched.
	private const string FAILING_TAIL = "!";

	/// <summary>Patterns that can backtrack catastrophically, with the reason that the finding gives.</summary>
	public static TheoryData<string, string> RiskyPatterns => new()
	{
		{ @"(a+)+", NESTED },
		{ @"(.*)*", NESTED },
		{ @"(\w+\s?)*$", NESTED },
		{ @"^(\w+\s?)*$", NESTED },
		{ @"(\w+\s*)+", NESTED },
		{ @"(\w+ ?)*", NESTED },
		{ @"(\d+,?)+", NESTED },
		{ @"(\S+\s*)*", NESTED },
		{ @"(x+x+)+y", NESTED },
		{ @"([a-z]+\.?)+", NESTED },
		{ @"(\s*\S+)*", NESTED },
		{ @"(.*a)*", NESTED },
		{ @"(a|b+)+", NESTED },
		{ @"(a+?)+", NESTED },
		{ @"(?:a*)*b", NESTED },
		{ @"(a+){2,}", NESTED },
		{ @"((a+)b?)+", NESTED },
		{ @"^(\d+\s*)+$", NESTED },
		{ @"(a|aa)+", ALTERNATIVES },
		{ @"(a|a)*", ALTERNATIVES },
		{ @"(\d|\w)+", ALTERNATIVES },
		{ @"(.|\s)*", ALTERNATIVES },
		{ @"(a|b|ab)+", ALTERNATIVES },
		{ @"(\d+|\w+)*", ALTERNATIVES },
		{ @"(\S|\S\S)+", ALTERNATIVES },
		{ @"((a|aa)+b)+", ALTERNATIVES },
		{ @"((a)+)+", NESTED },
		{ @"(?:(?:ab)+c?)+", NESTED },
		{ @"(?:(?:\w|\.)+\s*)+$", NESTED },
		{ @"(?:(?:[a-z])+.)+[A-Z]", NESTED },
	};

	/// <summary>Patterns that are linear, among them the shapes that are common in the converted templates.</summary>
	public static TheoryData<string> SafePatterns => new()
	{
		@"\S+",
		@".*",
		@".+?",
		@"\d+",
		@"\S*",
		@"[\S\s]+",
		@"\d+(\.\d+)*",
		@"^\d+(\.\d+)*$",
		@"\S+(\s\S+)*",
		@"\S+(\s\S+)*\s*:",
		@"(\s\S+)*\S",
		@"\w+(\s\w+)*\w",
		@"(,\d+)*\d",
		@"^\S+(\s\S+)*$",
		@"(\S+\s+)*\S+",
		@"(\S+\s)*",
		@"(\d+\.)*\d+",
		@"(\d+,)+",
		@"([a-z]+\.)+[a-z]+",
		@"(?:\s*,\s*\d+)*",
		@"^\s*(\S+)\s+(\S+)\s*$",
		@"\d+\.\d+\.\d+\.\d+",
		@"\d{1,3}\.\d{1,3}\.\d{1,3}\.\d{1,3}",
		@"(\d{1,3}\.){3}\d{1,3}",
		@"(Gi|Fa|Te)\d+(/\d+)*",
		@"(up|down|administratively down|deleted)",
		@"([-\+]?\d+\.\d+|(N\/A))",
		@"\S.+\S",
		@"\S+|\S.+\S",
		@"(foo|foobar)+",
		@"(ab|ac)+",
		@"(up|down)+",
		@"(x|xy)+",
		@"(.|\n)*",
		@"(\s|,)+",
		@"\s*(\S+\s+)+(\S+)?",
		@"(?>a+)+",
		@"(?:(?>\w+)\s?)*",
		@"(?=(a+)+)x",
		@"(?<=(a+)+)x",
		@"((?# a comment )a)+",
		@"(?i)(a|b)+",
		@"(a{0}b)+",
		@"\s+((\d+|\d+\-\d+),)+\s*$",
		@"([a-z]+\.|[a-z]+:)+",
		@"(\d+\.|\d+,)+",
		@"(?:(?:\.\d+)+\s)*",
		@"(a?b|a?c)+",
	};

	/// <summary>Patterns that the check does not analyse: a construct it does not model makes it keep silent.</summary>
	public static TheoryData<string> UnanalysedPatterns => new()
	{
		@"(\p{L}+)+",
		@"([a-z-[aeiou]]+)+",
		@"(?(?=a)a+|b)+",
		@"(?x) (a+)+",
		@"(\cA+)+",
	};

	/// <summary>Each risky pattern gives one warning at the line of its rule, with the reason of its shape, once an element that can fail follows it.</summary>
	/// <param name="pattern">The pattern of the rule.</param>
	/// <param name="reason">The reason that the message gives.</param>
	[Theory]
	[MemberData(nameof(RiskyPatterns))]
	public void Lint_RiskyPattern_ReportsOneWarning(string pattern, string reason)
	{
		// Arrange & Act
		Diagnostic[] findings = Lint(OneRule(pattern + FAILING_TAIL), DiagnosticCodes.TX0604);

		// Assert
		Diagnostic finding = Assert.Single(findings);
		Assert.Equal("The pattern of this rule may backtrack catastrophically: " + reason + ".", finding.Message);
		Assert.Equal(DiagnosticSeverity.Warning, finding.Severity);
		Assert.Equal(["TX0604 4:0"], Render(findings));
	}

	/// <summary>A linear pattern is not reported.</summary>
	/// <param name="pattern">The pattern of the rule.</param>
	[Theory]
	[MemberData(nameof(SafePatterns))]
	public void Lint_LinearPattern_ReportsNothing(string pattern)
	{
		// Arrange & Act
		Diagnostic[] atTheEnd = Lint(OneRule(pattern), DiagnosticCodes.TX0604);
		Diagnostic[] beforeAnElementThatCanFail = Lint(OneRule(pattern + FAILING_TAIL), DiagnosticCodes.TX0604);

		// Assert
		Assert.Empty(atTheEnd);
		Assert.Empty(beforeAnElementThatCanFail);
	}

	/// <summary>A construct that the check does not model makes it keep silent: it reports only what it can show.</summary>
	/// <param name="pattern">The pattern of the rule.</param>
	[Theory]
	[MemberData(nameof(UnanalysedPatterns))]
	public void Lint_PatternWithAConstructThatIsNotModelled_ReportsNothing(string pattern)
	{
		// Arrange & Act
		Diagnostic[] findings = Lint(OneRule(pattern), DiagnosticCodes.TX0604);

		// Assert
		Assert.Empty(findings);
	}

	/// <summary>The pattern of a field is analysed where a rule uses it, and the finding is at the rule.</summary>
	[Fact]
	public void Lint_RiskyFieldPatternUsedByARule_ReportsTheRule()
	{
		// Arrange
		string template = "textextract 1\nfield A `(\\w+\\s?)*`\nstate Start\n  match `x` then reset\n  match `{{A}}$` then emit\n";

		// Act
		Diagnostic[] findings = Lint(template, DiagnosticCodes.TX0604);

		// Assert
		Assert.Equal(["TX0604 5:0"], Render(findings));
	}

	/// <summary>The clean twin: a field with the same risky pattern that no rule uses is not analysed (reading reports the unused field).</summary>
	[Fact]
	public void Lint_RiskyFieldPatternUsedByNoRule_ReportsNothing()
	{
		// Arrange
		string template = "textextract 1\nfield A `\\S+`\nfield B `(\\w+\\s?)*`\nstate Start\n  match `{{A}}` then emit\n";

		// Act
		Diagnostic[] findings = Lint(template, DiagnosticCodes.TX0604);

		// Assert
		Assert.Empty(findings);
	}

	/// <summary>A rule with two risky parts gets one finding, and every rule is judged on its own.</summary>
	[Fact]
	public void Lint_RuleWithTwoRiskyParts_ReportsOneFindingForEachRule()
	{
		// Arrange
		string template = "textextract 1\nfield A `\\S+`\nstate Start\n  match `(a+)+(b+)+` then reset\n  match `{{A}}` then emit\n  match `(c|cc)+x` then reset\n";

		// Act
		Diagnostic[] findings = Lint(template, DiagnosticCodes.TX0604);

		// Assert
		Assert.Equal(["TX0604 4:0", "TX0604 6:0"], Render(findings));
		Assert.Contains(NESTED, findings[0].Message, StringComparison.Ordinal);
		Assert.Contains(ALTERNATIVES, findings[1].Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// A repeated group that ends the pattern of a rule is not reported: the pattern is anchored at the start of the line only, so the
	/// match succeeds when the loop ends and nothing is given back. The same group in front of an element that can fail is reported.
	/// </summary>
	[Fact]
	public void Lint_RiskyGroupThatEndsThePattern_ReportsNothingUntilSomethingCanFailAfterIt()
	{
		// Arrange
		string atTheEnd = "textextract 1\nfield MTU `\\d+`\nfield BW `\\d+`\nstate Start\n  match `^.*MTU\\s+{{MTU}}(.*BW\\s+{{BW}})*` then emit\n";
		string anchored = "textextract 1\nfield MTU `\\d+`\nfield BW `\\d+`\nstate Start\n  match `^.*MTU\\s+{{MTU}}(.*BW\\s+{{BW}})*$` then emit\n";

		// Act
		Diagnostic[] open = Lint(atTheEnd, DiagnosticCodes.TX0604);
		Diagnostic[] closed = Lint(anchored, DiagnosticCodes.TX0604);

		// Assert
		Assert.Empty(open);
		Assert.Equal(["TX0604 5:0"], Render(closed));
	}

	/// <summary>The common field patterns of the converted templates give nothing, however often rules use them.</summary>
	[Fact]
	public void Lint_CommonFieldPatterns_ReportsNothing()
	{
		// Arrange
		string template = string.Join(
			'\n',
			"textextract 1",
			"field NAME `\\S+(\\s\\S+)*`",
			"field VALUE `\\d+(\\.\\d+)*`",
			"field REST `.*`",
			"field WORDS `\\S.+\\S`",
			"state Start",
			"  match `^{{NAME}}\\s+{{VALUE}}\\s+{{REST}}$` then emit",
			"  match `^\\s+{{NAME}}\\s*:\\s*{{WORDS}}` then emit",
			string.Empty);

		// Act
		Diagnostic[] findings = Lint(template, DiagnosticCodes.TX0604);

		// Assert
		Assert.Empty(findings);
	}
}
