// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Linting.LintSupport;

namespace GoldBull.TextExtract.Linting;

/// <summary>
/// Tests of the findings about the structure of a template: <c>TX0601</c> (a state that can never be entered), <c>TX0602</c> (a field
/// that is never recorded) and <c>TX0603</c> (a rule that repeats an earlier rule). Each finding has a template that has it and a clean twin.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StructureFindingTests
{
	// Left and Right only go to each other: both are named by a goto, and neither can be reached from Start.
	private const string TWO_STATES_ENTERING_EACH_OTHER =
		"textextract 1\n"
		+ "field A `\\S+`\n"
		+ "state Start\n"
		+ "  match `{{A}}` then emit\n"
		+ "state Left\n"
		+ "  match `x` then goto Right\n"
		+ "state Right\n"
		+ "  match `y` then goto Left\n";

	private const string TWO_STATES_REACHED_FROM_START =
		"textextract 1\n"
		+ "field A `\\S+`\n"
		+ "state Start\n"
		+ "  match `{{A}}` then emit, goto Left\n"
		+ "state Left\n"
		+ "  match `x` then goto Right\n"
		+ "state Right\n"
		+ "  match `y` then goto Left\n";

	/// <summary>Two states that only go to each other cannot be entered from the first state, although a goto names each of them.</summary>
	[Fact]
	public void Lint_StatesThatOnlyEnterEachOther_ReportsBothAsNeverEntered()
	{
		// Arrange & Act
		Diagnostic[] findings = Lint(TWO_STATES_ENTERING_EACH_OTHER, DiagnosticCodes.TX0601);

		// Assert
		Assert.Equal(
			[
				"State 'Left' can never be entered: every goto that names it is in a state that can never be entered.",
				"State 'Right' can never be entered: every goto that names it is in a state that can never be entered.",
			],
			findings.Select(static finding => finding.Message));
		Assert.All(findings, static finding => Assert.Equal(DiagnosticSeverity.Warning, finding.Severity));
	}

	/// <summary>The clean twin enters the cycle from the first state: no state is left out.</summary>
	[Fact]
	public void Lint_StatesEnteredFromTheFirstState_ReportsNoStateNeverEntered()
	{
		// Arrange & Act
		Diagnostic[] findings = Lint(TWO_STATES_REACHED_FROM_START, DiagnosticCodes.TX0601);

		// Assert
		Assert.Empty(findings);
	}

	/// <summary>A state whose only goto is its own cannot be entered; reading does not see it, because a goto names the state.</summary>
	[Fact]
	public void Lint_StateWithOnlyAGotoToItself_ReportsItAsNeverEntered()
	{
		// Arrange
		string template = "textextract 1\nfield A `\\S+`\nstate Start\n  match `{{A}}` then emit\nstate Loop\n  match `x` then goto Loop\n";

		// Act
		TemplateParseResult parsed = TextExtractTemplate.Parse(template);
		Diagnostic[] findings = Lint(template, DiagnosticCodes.TX0601);

		// Assert
		Assert.DoesNotContain(parsed.Diagnostics, static diagnostic => diagnostic.Code == DiagnosticCodes.TX0206);
		Assert.Single(findings);
		Assert.Contains("State 'Loop'", findings[0].Message, StringComparison.Ordinal);
	}

	/// <summary>A state that no goto names is the business of the warning of reading (<c>TX0206</c>): the linter does not repeat it, but reports the state it only leads to.</summary>
	[Fact]
	public void Lint_StateNamedByNoGoto_IsLeftToReadingAndItsTargetIsReported()
	{
		// Arrange
		string template = "textextract 1\nfield A `\\S+`\nstate Start\n  match `{{A}}` then emit\nstate Orphan\n  match `x` then goto Next\nstate Next\n  match `y`\n";

		// Act
		TemplateParseResult parsed = TextExtractTemplate.Parse(template);
		Diagnostic[] findings = Lint(template, DiagnosticCodes.TX0601);

		// Assert
		Assert.Single(parsed.Diagnostics, static diagnostic => diagnostic.Code == DiagnosticCodes.TX0206);
		Assert.Single(findings);
		Assert.Contains("State 'Next'", findings[0].Message, StringComparison.Ordinal);
	}

	/// <summary>A state that can never be entered is reported at the line and column of its name.</summary>
	[Fact]
	public void Lint_StateNeverEntered_IsPositionedAtTheNameOfTheState()
	{
		// Arrange & Act
		Diagnostic[] findings = Lint(TWO_STATES_ENTERING_EACH_OTHER, DiagnosticCodes.TX0601);

		// Assert
		Assert.Equal(["TX0601 5:7", "TX0601 7:7"], Render(findings));
		Assert.All(findings, static finding => Assert.Null(finding.Source));
	}

	/// <summary>The position follows the layout of the line: an indented state line and extra blanks before the name move the column.</summary>
	[Fact]
	public void Lint_StateNeverEnteredWithExtraBlanks_GivesTheColumnOfTheName()
	{
		// Arrange
		string template = "textextract 1\nfield A `\\S+`\nstate Start\n  match `{{A}}` then emit\n  state    Left\n  match `x` then goto Right\n\n# between\nstate  Right\n  match `y` then goto Left\n";

		// Act
		Diagnostic[] findings = Lint(template, DiagnosticCodes.TX0601);

		// Assert
		Assert.Equal(["TX0601 5:12", "TX0601 9:8"], Render(findings));
	}

	/// <summary>The positions hold for a text with a byte-order mark, CR LF line endings and tabs: CR LF ends one line and a tab is one column.</summary>
	[Fact]
	public void Lint_TextWithByteOrderMarkCarriageReturnsAndTabs_GivesTheLinesAndColumnsOfTheNames()
	{
		// Arrange: the text goes to the reader as it is, because the lint helper of these tests turns CR LF into LF.
		string source =
			"﻿textextract 1\r\n"
			+ "field A `\\S+`\r\n"
			+ "\tfield\tB `\\d+`\r\n"
			+ "state Start\r\n"
			+ "\tmatch `{{A}}` then emit\r\n"
			+ "\tstate\t\tLoop\r\n"
			+ "\tmatch `{{B}}` then goto Loop\r\n";

		// Act
		TextExtractTemplate template = TextExtractTemplate.ParseOrThrow(source);
		IReadOnlyList<Diagnostic> findings = TemplateLinter.Lint(template, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(["TX0602 3:8", "TX0601 6:9"], Render(findings));
	}

	/// <summary>A field that is referenced only in a state that cannot be entered is never recorded.</summary>
	[Fact]
	public void Lint_FieldReferencedOnlyInAStateNeverEntered_ReportsTheFieldAsNeverRecorded()
	{
		// Arrange
		string template = "textextract 1\nfield A `\\S+`\nfield B `\\d+`\nstate Start\n  match `{{A}}` then emit\nstate Loop\n  match `{{B}}` then goto Loop\n";

		// Act
		Diagnostic[] findings = Lint(template, DiagnosticCodes.TX0602);

		// Assert
		Assert.Single(findings);
		Assert.Equal("Field 'B' is never recorded: every rule that references it is in a state that can never be entered or aborts the extraction.", findings[0].Message);
		Assert.Equal(DiagnosticSeverity.Warning, findings[0].Severity);
		Assert.Equal(["TX0602 3:7"], Render(findings));
	}

	/// <summary>A field that is never recorded is reported at the line and column of its name, wherever the line puts it.</summary>
	[Fact]
	public void Lint_FieldNeverRecordedWithExtraBlanks_GivesTheColumnOfTheName()
	{
		// Arrange
		string template = "textextract 1\nfield A `\\S+`\n\n    field    B `\\d+`\nstate Start\n  match `{{A}}` then emit\nstate Loop\n  match `{{B}}` then goto Loop\n";

		// Act
		Diagnostic[] findings = Lint(template, DiagnosticCodes.TX0602);

		// Assert
		Assert.Equal(["TX0602 4:14"], Render(findings));
	}

	/// <summary>The clean twin references the field in a rule of the first state.</summary>
	[Fact]
	public void Lint_FieldReferencedInAReachableState_ReportsNoFieldNeverRecorded()
	{
		// Arrange
		string template = "textextract 1\nfield A `\\S+`\nfield B `\\d+`\nstate Start\n  match `{{A}}\\s{{B}}` then emit\nstate Loop\n  match `{{B}}` then goto Loop\n";

		// Act
		Diagnostic[] findings = Lint(template, DiagnosticCodes.TX0602);

		// Assert
		Assert.Empty(findings);
	}

	/// <summary>A field that only a rule with <c>abort</c> references is never recorded: the extraction fails and returns no record.</summary>
	[Fact]
	public void Lint_FieldReferencedOnlyByAnAbortRule_ReportsTheFieldAsNeverRecorded()
	{
		// Arrange
		string template = "textextract 1\nfield A `\\S+`\nfield B `\\d+`\nstate Start\n  match `{{A}}` then emit\n  match `bad {{B}}` then abort \"bad line\"\n";

		// Act
		Diagnostic[] findings = Lint(template, DiagnosticCodes.TX0602);

		// Assert
		Assert.Single(findings);
		Assert.Contains("Field 'B'", findings[0].Message, StringComparison.Ordinal);
	}

	/// <summary>A field that another reachable rule also references is recorded, whatever the abort rule does.</summary>
	[Fact]
	public void Lint_FieldReferencedByAnAbortRuleAndByAReachableRule_ReportsNoFieldNeverRecorded()
	{
		// Arrange
		string template = "textextract 1\nfield A `\\S+`\nfield B `\\d+`\nstate Start\n  match `{{A}}\\s{{B}}` then emit\n  match `bad {{B}}` then abort\n";

		// Act
		Diagnostic[] findings = Lint(template, DiagnosticCodes.TX0602);

		// Assert
		Assert.Empty(findings);
	}

	/// <summary>A field that no rule references is the business of the warning of reading (<c>TX0112</c>): the linter does not repeat it.</summary>
	[Fact]
	public void Lint_FieldReferencedByNoRule_IsLeftToReading()
	{
		// Arrange
		string template = "textextract 1\nfield A `\\S+`\nfield Unused `\\d+`\nstate Start\n  match `{{A}}` then emit\n";

		// Act
		TemplateParseResult parsed = TextExtractTemplate.Parse(template);
		Diagnostic[] findings = Lint(template, DiagnosticCodes.TX0602);

		// Assert
		Assert.Single(parsed.Diagnostics, static diagnostic => diagnostic.Code == DiagnosticCodes.TX0112);
		Assert.Empty(findings);
	}

	/// <summary>The same rule twice in a state is reported at the second, with the line of the first.</summary>
	[Fact]
	public void Lint_RuleRepeatedInTheSameState_ReportsTheSecondAtItsLine()
	{
		// Arrange
		string template = "textextract 1\nfield A `\\S+`\nstate Start\n  match `{{A}}` then emit\n  match `{{A}}` then emit\n";

		// Act
		Diagnostic[] findings = Lint(template, DiagnosticCodes.TX0603);

		// Assert
		Assert.Single(findings);
		Assert.Equal("This rule repeats the rule at line 4 of state 'Start': same pattern and same actions.", findings[0].Message);
		Assert.Equal(DiagnosticSeverity.Warning, findings[0].Severity);
		Assert.Equal(["TX0603 5:0"], Render(findings));
	}

	/// <summary>A third copy names the first rule too.</summary>
	[Fact]
	public void Lint_RuleRepeatedTwice_ReportsEachCopyWithTheLineOfTheFirst()
	{
		// Arrange
		string template = "textextract 1\nfield A `\\S+`\nstate Start\n  match `{{A}}`\n  match `{{A}}`\n  match `{{A}}`\n";

		// Act
		Diagnostic[] findings = Lint(template, DiagnosticCodes.TX0603);

		// Assert
		Assert.Equal(["TX0603 5:0", "TX0603 6:0"], Render(findings));
		Assert.All(findings, static finding => Assert.Contains("at line 4 ", finding.Message, StringComparison.Ordinal));
	}

	/// <summary>The clean twins differ in the record action, the flow action, the target of a goto or the text of an abort.</summary>
	/// <param name="second">The text of the second rule.</param>
	[Theory]
	[InlineData("match `{{A}}` then reset")]
	[InlineData("match `{{A}}`")]
	[InlineData("match `{{A}}` then emit, goto Other")]
	[InlineData("match `{{A}}` then emit, stop")]
	[InlineData("match `{{A}}x` then emit")]
	public void Lint_RuleThatDiffersInPatternOrAction_ReportsNoDuplicateRule(string second)
	{
		// Arrange
		string template = "textextract 1\nfield A `\\S+`\nstate Start\n  match `{{A}}` then emit\n  " + second + "\nstate Other\n  match `x` then goto Start\n";

		// Act
		Diagnostic[] findings = Lint(template, DiagnosticCodes.TX0603);

		// Assert
		Assert.Empty(findings);
	}

	/// <summary>The same pattern and action in two states are two rules, not a repeated one.</summary>
	[Fact]
	public void Lint_SameRuleInTwoStates_ReportsNoDuplicateRule()
	{
		// Arrange
		string template = "textextract 1\nfield A `\\S+`\nstate Start\n  match `{{A}}` then goto Next\nstate Next\n  match `{{A}}` then goto Next\n";

		// Act
		Diagnostic[] findings = Lint(template, DiagnosticCodes.TX0603);

		// Assert
		Assert.Empty(findings);
	}

	/// <summary>Two rules that abort with the same text repeat each other; with another text they do not.</summary>
	[Fact]
	public void Lint_AbortRules_AreComparedByTheirText()
	{
		// Arrange
		string same = "textextract 1\nfield A `\\S+`\nstate Start\n  match `{{A}}` then emit\n  match `bad` then abort \"x\"\n  match `bad` then abort \"x\"\n";
		string other = "textextract 1\nfield A `\\S+`\nstate Start\n  match `{{A}}` then emit\n  match `bad` then abort \"x\"\n  match `bad` then abort \"y\"\n";

		// Act
		Diagnostic[] repeated = Lint(same, DiagnosticCodes.TX0603);
		Diagnostic[] distinct = Lint(other, DiagnosticCodes.TX0603);

		// Assert
		Assert.Equal(["TX0603 6:0"], Render(repeated));
		Assert.Empty(distinct);
	}
}
