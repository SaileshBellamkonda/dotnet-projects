// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Tests of the two passes and of the model after errors (section 6.1.1 of the TextExtract specification): which line is dropped, which declaration is kept although
/// something is wrong with it, what later checks still examine, and when reading stops.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ErrorRecoveryTests
{
	// ---------------------------------------------------------------- dropped lines and accepted declarations

	/// <summary>A dropped field line declares nothing, so a rule that references the field reports TX0306 (section 6.1.1).</summary>
	[Fact]
	public void Parse_DroppedFieldLine_LeavesItsNameUndeclared()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A $ `x`", "state S", "  match `{{OK}}{{A}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0004 3:9", "TX0306 5:9");
	}

	/// <summary>A field dropped for its name leaves the name undeclared; a duplicate leaves the earlier declaration in place (section 6.1.1).</summary>
	[Fact]
	public void Parse_FieldDroppedForItsName_LeavesTheEarlierDeclarationInPlace()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field ok `x`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0104 3:7");
	}

	/// <summary>An accepted field stays declared whatever is wrong with its options, and its references count as uses (section 6.1.1).</summary>
	[Fact]
	public void Parse_FieldWithBadOptions_StaysDeclaredAndUsed()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x` bogus carry carry backfill", "state S", "  match `{{OK}}{{A}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0105 3:13", "TX0106 3:25", "TX0108 3:31");
	}

	/// <summary>The rules that use a field with a bad pattern are scanned but not expanded: no TX0303 follows (section 6.1.1).</summary>
	[Fact]
	public void Parse_RuleUsingAFieldWithABadPattern_IsNotExpanded()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxExpandedPatternChars = 8 });
		string source = Lines("textextract 1", "field OK `y`", "field B `(x`", "state S", "  match `{{OK}}`", "  match `{{B}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		AssertDiagnostics(result, "TX0309 3:9");
	}

	/// <summary>An empty field pattern leaves the field declared, so the rules that use it report nothing more (section 6.1.1).</summary>
	[Fact]
	public void Parse_FieldWithAnEmptyPattern_StaysDeclared()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field B ``", "state S", "  match `{{OK}}`", "  match `{{B}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0113 3:9");
	}

	/// <summary>A field with a capture group of its own stays declared and its rules are not expanded (section 6.1.1).</summary>
	[Fact]
	public void Parse_FieldWithAForeignCapture_StaysDeclared()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field B `(?<g>x)`", "state S", "  match `{{OK}}`", "  match `{{B}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0304 3:9");
	}

	/// <summary>A dropped rule line records nothing: its goto is not checked and its references do not count as uses (section 6.1.1).</summary>
	[Fact]
	public void Parse_DroppedRuleLine_RecordsNothing()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x`", "state S", "  match `{{OK}}`", "  match `{{A}}` goto Nowhere");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0112 3:7", "TX0212 6:17");
	}

	/// <summary>A directive reports at most one syntax problem: the pattern of a dropped rule is not examined (section 6.1.1).</summary>
	[Fact]
	public void Parse_DroppedRuleWithABadPattern_ReportsOnlyTheSyntaxProblem()
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `(` emit\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0212 5:13");
	}

	/// <summary>A rule with a pattern problem is accepted: its goto target is checked and counted (section 6.1.1).</summary>
	[Fact]
	public void Parse_RuleWithAPatternProblem_IsAcceptedWithItsGoto()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `(` then goto Nowhere");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0301 5:9", "TX0220 5:23");
	}

	/// <summary>A rejected state is never the initial state: the first accepted state is exempt from the unreachable-state warning (section 6.1.1).</summary>
	[Fact]
	public void Parse_RejectedFirstState_DoesNotMakeTheNextStateReachableOrUnreachable()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state Bad-Name", "  match `{{OK}}`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0202 3:7");
	}

	/// <summary>The rules under a rejected state count their goto, so the target is reachable although the state cannot be entered (section 6.1.1).</summary>
	[Fact]
	public void Parse_GotoInARejectedState_MakesTheTargetReachable()
	{
		// Arrange
		string source = Lines(
			"textextract 1",
			"field OK `y`",
			"state S",
			"  match `{{OK}}`",
			"state Bad-Name",
			"  match `{{OK}}` then goto T",
			"state T",
			"  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0202 5:7");
	}

	/// <summary>A goto to a rejected state is unknown: a rejected state is not a target (section 6.1.1).</summary>
	[Fact]
	public void Parse_GotoToARejectedState_IsUnknown()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}` then goto Bad-Name", "state Bad-Name", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0220 4:28", "TX0202 5:7");
	}

	/// <summary>The check of a goto target and the checks of the pattern of the same rule are independent: both are reported (section 6.1.1).</summary>
	[Fact]
	public void Parse_RuleWithABadPatternAndABadGoto_ReportsBoth()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{OK}}(` then goto Nowhere");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0301 5:9", "TX0220 5:29");
	}

	// ---------------------------------------------------------------- independent problems and stopping

	/// <summary>Independent problems of different kinds are all reported in one pass (section 6.1.1).</summary>
	[Fact]
	public void Parse_IndependentProblems_AreAllReportedInOnePass()
	{
		// Arrange
		string source = Lines(
			"textextract 1",
			"field OK `y`",
			"field A = `x`",
			"field B `z` filldown",
			"state S",
			"  match `{{OK}}{{B}}` then goto Missing",
			"  match `(`",
			"  match `{{A}}`",
			"  match `x` then emit, reset",
			"state S",
			"state Extra",
			"  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(
			result,
			"TX0004 3:9",
			"TX0105 4:13",
			"TX0220 6:33",
			"TX0301 7:9",
			"TX0306 8:9",
			"TX0216 9:24",
			"TX0203 10:7",
			"TX0206 11:7");
	}

	/// <summary>A fatal limit keeps the diagnostics found so far and runs none of the final checks (section 6.1.1).</summary>
	[Fact]
	public void Parse_FatalLimit_KeepsEarlierDiagnosticsAndSkipsTheFinalChecks()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxRulesPerState = 2 });
		string source = Lines(
			"textextract 1",
			"field OK `y`",
			"field Spare `x`",
			"state S",
			"  match `{{OK}}` then goto Nowhere",
			"  match ` emit",
			"  match `{{OK}}`",
			"  match `{{OK}}`",
			"state Orphan");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		AssertDiagnostics(result, "TX0006 6:9", "TX0219 8:3");
	}

	/// <summary>A template with only warnings and information is valid and its diagnostics accompany it, sorted by position (section 2.7).</summary>
	[Fact]
	public void Parse_WarningsAndInformation_AccompanyAValidTemplate()
	{
		// Arrange
		string source = Lines(
			"textextract 1",
			"field OK `y`",
			"field Spare `x`",
			"state S",
			"  match `{{OK}}(?=a)`",
			"state Orphan",
			"  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0112 3:7", "TX0310 5:9", "TX0206 6:7");
		Assert.True(result.Succeeded);
		Assert.NotNull(result.Template);
		AssertNames(result.Template.FieldNames, "OK", "Spare");
		AssertNames(result.Template.StateNames, "S", "Orphan");
		Assert.Equal(1, result.Template.BacktrackingRuleCount);
	}

	/// <summary>One error among warnings rejects the whole template: no model is returned (section 2.7).</summary>
	[Fact]
	public void Parse_OneErrorAmongWarnings_RejectsTheTemplate()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field Spare `x`", "state S", "  match `{{OK}}`", "  match `(`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0112 3:7", "TX0301 6:9");
		Assert.False(result.Succeeded);
		Assert.Null(result.Template);
	}

	/// <summary>A lexical error stops the scan of the line at the first invalid character; nothing else is reported for that line (section 6.1.1).</summary>
	[Fact]
	public void Parse_LiteralThatRunsToTheEndOfTheLine_ReportsNoLaterCharacter()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x = ; \u0001", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0005 3:16");
	}
}
