// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

public sealed partial class TemplateLimitBoundaryTests
{
	// ---------------------------------------------------------------- MaxRules and MaxRulesPerState

	/// <summary>With <c>MaxRules</c> of two, two rules are read and a third is TX0218 at its keyword (section 7.1).</summary>
	[Fact]
	public void Parse_RuleCount_PassesAtTheLimitAndFailsAboveIt()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxRules = 2 });
		string two = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `x`");
		string three = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `x`", "  match `z`");

		// Act
		TextExtractTemplate template = ParseClean(two, options);
		TemplateParseResult result = TextExtractTemplate.Parse(three, options);

		// Assert
		Assert.Equal(2, template.RuleCount);
		AssertDiagnostics(result, "TX0218 6:3");
	}

	/// <summary><c>MaxRules</c> counts the rules of all states together (section 7.1).</summary>
	[Fact]
	public void Parse_RuleLimit_CountsAllStatesTogether()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxRules = 2 });
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}` then goto T", "state T", "  match `x`", "state U", "  match `y`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		AssertDiagnostics(result, "TX0218 8:3");
	}

	/// <summary>A rule line that was dropped does not count towards <c>MaxRules</c> (section 6.1.1).</summary>
	[Fact]
	public void Parse_DroppedRuleLine_DoesNotCountTowardsTheRuleLimit()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxRules = 1 });
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		AssertDiagnostics(result, "TX0211 5:3");
	}

	/// <summary>The count of rules is checked before the count of rules per state (section 6.1.1).</summary>
	[Fact]
	public void Parse_RuleOverBothLimits_ReportsTheTotalFirst()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxRules = 1, MaxRulesPerState = 1 });
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		AssertDiagnostics(result, "TX0218 5:3");
	}

	/// <summary>With <c>MaxRulesPerState</c> of one, one rule per state is read and a second in a state is TX0219 (section 7.1).</summary>
	[Fact]
	public void Parse_RulesPerState_PassesAtTheLimitAndFailsAboveIt()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxRulesPerState = 1 });
		string oneEach = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}` then goto T", "state T", "  match `{{OK}}`");
		string two = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `x`");

		// Act
		TextExtractTemplate template = ParseClean(oneEach, options);
		TemplateParseResult result = TextExtractTemplate.Parse(two, options);

		// Assert
		Assert.Equal(2, template.RuleCount);
		AssertDiagnostics(result, "TX0219 5:3");
	}

	/// <summary>The per-state limit applies to an invalid state too (section 6.2: TX0219).</summary>
	[Fact]
	public void Parse_RulesInARejectedState_CountTowardsThePerStateLimit()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxRulesPerState = 1 });
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "state Bad-Name", "  match `{{OK}}`", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		AssertDiagnostics(result, "TX0202 5:7", "TX0219 7:3");
	}

	/// <summary>The default per-state limit is 1,024: that many rules are read, 1,025 are TX0219 at the 1,025th (section 7.1).</summary>
	[Fact]
	public void Parse_DefaultRulesPerStateLimit_Is1024()
	{
		// Arrange
		string atLimit = ManyRulesInOneState(1_024);
		string above = ManyRulesInOneState(1_025);

		// Act
		TextExtractTemplate template = ParseClean(atLimit);
		TemplateParseResult tooMany = TextExtractTemplate.Parse(above);

		// Assert
		Assert.Equal(1_024, template.RuleCount);
		AssertDiagnostics(tooMany, "TX0219 1028:3");
	}

	/// <summary>The default total rule limit is 4,096: that many rules are read, one more is TX0218 (section 7.1).</summary>
	[Fact]
	public void Parse_DefaultRuleLimit_Is4096()
	{
		// Arrange
		List<string> lines = ["textextract 1", "field OK `y`"];
		for (int state = 0; state < 4; state++)
		{
			lines.Add("state S" + Inv(state));
			for (int rule = 0; rule < 1_024; rule++)
			{
				lines.Add("  match `{{OK}}`");
			}
		}

		string atLimit = Lines(lines.ToArray());
		lines.Add("state Extra");
		lines.Add("  match `{{OK}}`");
		string above = Lines(lines.ToArray());

		// Act
		TemplateParseResult fits = TextExtractTemplate.Parse(atLimit);
		TemplateParseResult tooMany = TextExtractTemplate.Parse(above);

		// Assert
		Assert.True(fits.Succeeded);
		Assert.Equal(4_096, fits.Template!.RuleCount);
		AssertDiagnostics(tooMany, "TX0218 4104:3");
	}
}
