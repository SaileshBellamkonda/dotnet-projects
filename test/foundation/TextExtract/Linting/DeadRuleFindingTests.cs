// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Linting.LintSupport;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Linting;

/// <summary>
/// Tests of <c>TX0607</c>, a rule that can never fire because an earlier rule of its state matches every line and does not fall
/// through. Each pattern that counts as matching every line is also run through the engine, so that the claim of the finding and
/// the behaviour of an extraction agree.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeadRuleFindingTests
{
	// The lines a probing extraction reads: the empty line, blank lines and lines of several shapes.
	private const string PROBE_INPUT = "\nabc\n   \na1 b2\nx\n\t y \n";

	// A probing template: the rule under test, then a rule that matches every line and aborts. The run fails when some line gets
	// past the first rule.
	private static string Probe(string pattern) =>
		"textextract 1\n"
		+ "field R `.*`\n"
		+ "state Start\n"
		+ "  match `" + pattern + "`\n"
		+ "  match `` then abort \"reached\"\n";

	/// <summary>A rule after one that matches every line is reported, and the engine never lets a line get to it.</summary>
	/// <param name="pattern">The pattern of the first rule.</param>
	[Theory]
	[InlineData(".*")]
	[InlineData(".*?")]
	[InlineData(".{0,}")]
	[InlineData(".*$")]
	[InlineData("^.*")]
	[InlineData("^.*$")]
	[InlineData("")]
	[InlineData("x*")]
	[InlineData("(?:ab)?")]
	[InlineData("a*b*")]
	[InlineData("a|b*")]
	[InlineData("a?.*$")]
	[InlineData("a|.*$")]
	[InlineData("(?:x|.*)$")]
	[InlineData("{{R}}")]
	[InlineData("{{R}}$")]
	[InlineData("^{{R}}$")]
	public void Lint_RuleAfterOneThatMatchesEveryLine_IsReported(string pattern)
	{
		// Arrange
		string template = Probe(pattern);

		// Act
		Diagnostic[] findings = Lint(template, "TX0607");
		ExtractResult result = Compile(template).Extract(PROBE_INPUT, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["TX0607 5:0"], Render(findings));
		Assert.Equal(DiagnosticSeverity.Info, findings[0].Severity);
		Assert.True(result.Succeeded, "A line reached the rule that the finding calls dead.");
	}

	/// <summary>A pattern that some line does not match makes no rule dead: the engine lets that line get to the next rule.</summary>
	/// <param name="pattern">The pattern of the first rule.</param>
	[Theory]
	[InlineData(".")]
	[InlineData(".+")]
	[InlineData("$")]
	[InlineData("\\s*$")]
	[InlineData("x*$")]
	[InlineData(".*x")]
	[InlineData("\\S*\\s")]
	[InlineData("^.+$")]
	[InlineData(".*\\$")]
	[InlineData("a*(?=b)")]
	[InlineData(".*(?<=x)")]
	[InlineData("x*\\b")]
	[InlineData("\\s*$|x")]
	[InlineData(".*x$")]
	[InlineData("(?>|.*)$")]
	public void Lint_RuleAfterOneThatDoesNotMatchEveryLine_IsNotReported(string pattern)
	{
		// Arrange
		string template = Probe(pattern);

		// Act
		Diagnostic[] findings = Lint(template, "TX0607");
		ExtractResult result = Compile(template).Extract(PROBE_INPUT, cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Empty(findings);
		Assert.False(result.Succeeded, "No probe line gets past the first rule, so the probe says nothing about the pattern.");
	}

	/// <summary>Every flow action but <c>fall-through</c> consumes the line, with or without a record action before it.</summary>
	/// <param name="actions">The actions of the rule that matches every line.</param>
	[Theory]
	[InlineData("")]
	[InlineData(" then emit")]
	[InlineData(" then reset")]
	[InlineData(" then stop")]
	[InlineData(" then finish")]
	[InlineData(" then abort")]
	[InlineData(" then goto Start")]
	[InlineData(" then emit, goto Start")]
	public void Lint_RuleAfterACatchAllThatDoesNotFallThrough_IsReported(string actions)
	{
		// Arrange
		string template = "textextract 1\nfield A `\\S+`\nstate Start\n  match `.*`" + actions + "\n  match `{{A}}` then emit\n";

		// Act
		Diagnostic[] findings = Lint(template, "TX0607");

		// Assert
		Assert.Equal(["TX0607 5:0"], Render(findings));
	}

	/// <summary>A rule that matches every line and falls through hands the line on, so the rules after it can fire.</summary>
	/// <param name="actions">The actions of the rule that matches every line.</param>
	[Theory]
	[InlineData(" then fall-through")]
	[InlineData(" then emit, fall-through")]
	public void Lint_RuleAfterACatchAllThatFallsThrough_IsNotReported(string actions)
	{
		// Arrange
		string template = "textextract 1\nfield A `\\S+`\nstate Start\n  match `.*`" + actions + "\n  match `{{A}}` then emit\n";

		// Act
		Diagnostic[] findings = Lint(template, "TX0607");

		// Assert
		Assert.Empty(findings);
	}

	/// <summary>
	/// Every rule after the first catch-all of a state is reported, and names that catch-all, even a later catch-all; the rules before
	/// it and the rules of another state are not.
	/// </summary>
	[Fact]
	public void Lint_SeveralRulesAfterACatchAll_ReportsEachNamingTheFirstCatchAll()
	{
		// Arrange
		string template = "textextract 1\n"
			+ "field A `\\S+`\n"
			+ "state Start\n"
			+ "  match `{{A}}` then emit, goto Next\n"
			+ "  match `.*` then fall-through\n"
			+ "  match `.*`\n"
			+ "  match `x`\n"
			+ "  match `.*$`\n"
			+ "state Next\n"
			+ "  match `y`\n";

		// Act
		Diagnostic[] findings = Lint(template, "TX0607");

		// Assert
		Assert.Equal(["TX0607 7:0", "TX0607 8:0"], Render(findings));
		Assert.All(findings, static finding => Assert.Equal("This rule can never fire: the rule at line 6 of state 'Start' matches every line and does not fall through.", finding.Message));
	}

	/// <summary>A catch-all that is the last rule of its state makes no rule dead.</summary>
	[Fact]
	public void Lint_CatchAllAsTheLastRule_ReportsNothing()
	{
		// Arrange
		string template = "textextract 1\nfield A `\\S+`\nstate Start\n  match `{{A}}` then emit\n  match `.*` then abort\n";

		// Act
		Diagnostic[] findings = Lint(template, "TX0607");

		// Assert
		Assert.Empty(findings);
	}
}
