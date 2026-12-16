// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// One or more tests for each of the template diagnostics TX0201 to TX0220 of section 6.2 of the TextExtract specification, the state and rule directives and their
/// actions: each asserts code, severity, line and column, and the outcome of the read. A rule line in these tests is line 5, after
/// the four lines of the base template.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class StateAndRuleDiagnosticTests
{
	// ---------------------------------------------------------------- TX0201 to TX0206

	/// <summary>TX0201: a state line without a name word is reported at the keyword.</summary>
	/// <param name="line">The state line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[InlineData("state", 1)]
	[InlineData("state `x`", 1)]
	[InlineData("state \"x\"", 1)]
	[InlineData("state ,", 1)]
	[InlineData("  state", 3)]
	[InlineData("\tstate # no name", 2)]
	public void Read_TX0201_StateWithoutAName_ReportsAtTheKeyword(string line, int column)
	{
		// Arrange
		string source = BASE_TEMPLATE + line + "\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0201", DiagnosticSeverity.Error, 5, column);
	}

	/// <summary>TX0202: a state name of 65 characters is reported at the name; the rules under it are still checked.</summary>
	[Fact]
	public void Read_TX0202_StateNameOf65Characters_ReportsAtTheName()
	{
		// Arrange
		string name = new('S', 65);
		string source = BASE_TEMPLATE + "state " + name + "\n  match `{{OK}}`\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0202", DiagnosticSeverity.Error, 5, 7);
	}

	/// <summary>TX0202: the rules under a rejected state are read and checked like any others.</summary>
	[Fact]
	public void Read_TX0202_RulesUnderARejectedState_AreStillChecked()
	{
		// Arrange
		string source = BASE_TEMPLATE + "state Bad-Name\n  match `(`\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0202 5:7", "TX0301 6:9");
	}

	/// <summary>TX0203: the same state name twice is reported at the name of the second; the rules under it are still checked.</summary>
	[Fact]
	public void Read_TX0203_SameStateNameTwice_ReportsAtTheSecond()
	{
		// Arrange
		string source = BASE_TEMPLATE + "state S\n  match `{{OK}}`\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0203", DiagnosticSeverity.Error, 5, 7);
	}

	/// <summary>TX0203: state names are compared case-sensitively, so another case is a different (here unreachable) state.</summary>
	[Fact]
	public void Read_TX0203_StateNameInAnotherCase_IsADifferentState()
	{
		// Arrange
		string source = BASE_TEMPLATE + "state s\n  match `{{OK}}`\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0206", DiagnosticSeverity.Warning, 5, 7);
		Assert.True(result.Succeeded);
	}

	/// <summary>TX0204: a template with fields but no state is reported at 1:1, with the unused field.</summary>
	[Fact]
	public void Read_TX0204_NoStateAccepted_ReportsAtTheStartOfTheText()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0204 1:1", "TX0112 2:7");
		Assert.False(result.Succeeded);
	}

	/// <summary>TX0204: a template whose only state was rejected has no state.</summary>
	[Fact]
	public void Read_TX0204_OnlyStateRejected_ReportsNoStates()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state Bad-Name", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0204 1:1", "TX0202 3:7");
	}

	/// <summary>TX0205: the first state above the limit is reported at its keyword and is fatal.</summary>
	[Fact]
	public void Read_TX0205_StateAboveTheLimit_ReportsAtTheKeyword()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxStates = 1 });
		string source = BASE_TEMPLATE + "  state T\n  match `{{OK}}`\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		AssertOnly(result, "TX0205", DiagnosticSeverity.Error, 5, 3);
		Assert.False(result.Succeeded);
	}

	/// <summary>TX0206: a state that no rule moves to is a warning at its name, and the template stays valid.</summary>
	[Fact]
	public void Read_TX0206_StateNeverTheTargetOfGoto_IsAWarningAtTheName()
	{
		// Arrange
		string source = BASE_TEMPLATE + "state Orphan\n  match `{{OK}}`\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0206", DiagnosticSeverity.Warning, 5, 7);
		Assert.True(result.Succeeded);
		AssertNames(result.Template!.StateNames, "S", "Orphan");
	}

	/// <summary>TX0206: several unreachable states are reported in declaration order; the first state never is, and any goto counts, also one in an unreachable state.</summary>
	[Fact]
	public void Read_TX0206_SeveralOrphans_AreReportedInDeclarationOrder()
	{
		// Arrange
		string source = BASE_TEMPLATE + "state A\n  match `{{OK}}`\nstate B\n  match `{{OK}}` then goto A\nstate C\n  match `{{OK}}`\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0206 7:7", "TX0206 9:7");
	}

	/// <summary>TX0206: a <c>goto</c> in a rule that was dropped for a syntax error does not make the target reachable.</summary>
	[Fact]
	public void Read_TX0206_GotoOfADroppedRule_DoesNotCount()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}` goto T", "state T", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0212 4:18", "TX0206 5:7");
	}

	/// <summary>TX0206: a <c>goto</c> in a rule that fails a pattern check still counts, because the rule is accepted.</summary>
	[Fact]
	public void Read_TX0206_GotoOfARuleWithAPatternError_StillCounts()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `(` then goto T", "state T", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0301 4:9");
	}

	// ---------------------------------------------------------------- TX0210 to TX0217

	/// <summary>TX0210: a <c>match</c> line before any state line is reported at the keyword, and the line is dropped.</summary>
	[Fact]
	public void Read_TX0210_RuleBeforeAnyState_ReportsAtTheKeyword()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "  match `{{OK}}`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0210", DiagnosticSeverity.Error, 3, 3);
	}

	/// <summary>TX0210: the check precedes the check of the rule's shape, so a bare <c>match</c> before any state is TX0210 alone.</summary>
	[Fact]
	public void Read_TX0210_BareMatchBeforeAnyState_IsNotAlsoMalformed()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "match", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0210", DiagnosticSeverity.Error, 3, 1);
	}

	/// <summary>TX0210: a state line dropped for a lexical error is no state line, so the rule below it has none.</summary>
	[Fact]
	public void Read_TX0210_RuleAfterALexicallyDroppedStateLine_HasNoState()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S $", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0204 1:1", "TX0112 2:7", "TX0004 3:9", "TX0210 4:3");
	}

	// ---------------------------------------------------------------- TX0218 to TX0220

	/// <summary>TX0218: the first rule above <c>MaxRules</c> is reported at its keyword and is fatal.</summary>
	[Fact]
	public void Read_TX0218_RuleAboveTheTotalLimit_ReportsAtTheKeyword()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxRules = 1 });
		string source = BASE_TEMPLATE + "\t\tmatch `x`\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		AssertOnly(result, "TX0218", DiagnosticSeverity.Error, 5, 3);
		Assert.False(result.Succeeded);
	}

	/// <summary>TX0219: the first rule above <c>MaxRulesPerState</c> is reported at its keyword and is fatal.</summary>
	[Fact]
	public void Read_TX0219_RuleAboveThePerStateLimit_ReportsAtTheKeyword()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxRulesPerState = 1 });
		string source = BASE_TEMPLATE + "  match `x`\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source, options);

		// Assert
		AssertOnly(result, "TX0219", DiagnosticSeverity.Error, 5, 3);
		Assert.False(result.Succeeded);
	}

	/// <summary>TX0220: a <c>goto</c> target that is not a declared state is reported at the target name.</summary>
	/// <param name="tail">The text after the pattern.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[InlineData("then goto Nowhere", 23)]
	[InlineData("then goto s", 23)]
	[InlineData("then emit, goto Nowhere", 29)]
	[InlineData("then goto emit", 23)]
	[InlineData("then goto Bad-Name", 23)]
	[InlineData("then goto 1", 23)]
	public void Read_TX0220_GotoToAnUndeclaredState_ReportsAtTheTarget(string tail, int column)
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `x` " + tail + "\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0220", DiagnosticSeverity.Error, 5, column);
	}

	/// <summary>TX0220: the target may be declared later in the text.</summary>
	[Fact]
	public void Read_TX0220_GotoToALaterState_IsFine()
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `x` then goto Later\nstate Later\n  match `{{OK}}`\n";

		// Act & Assert
		AssertDiagnostics(TextExtractTemplate.Parse(source));
	}

	/// <summary>TX0220: a goto in a rule of a rejected state is checked like any other.</summary>
	[Fact]
	public void Read_TX0220_GotoInARejectedState_IsChecked()
	{
		// Arrange
		string source = BASE_TEMPLATE + "state Bad-Name\n  match `x` then goto Nowhere\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0202 5:7", "TX0220 6:23");
	}

	private static void AssertOnlyWithMessage(TemplateParseResult result, string code, int line, int column, string message)
	{
		AssertOnly(result, code, DiagnosticSeverity.Error, line, column);
		Assert.Equal(message, result.Diagnostics[0].Message);
	}
}
