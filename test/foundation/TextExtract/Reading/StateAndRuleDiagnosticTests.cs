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
public sealed class StateAndRuleDiagnosticTests
{
	private const string ACTIONS = "actions are emit, reset, reset-all, fall-through, goto, stop, finish and abort.";

	private const string MALFORMED_LIST = "Actions are separated by single commas and the list must not end with a comma.";

	/// <summary>
	/// A token after a complete action in each of the three line forms (LF, CR LF, lone CR): the line terminator, the text after the
	/// pattern, the expected code, the expected column and the expected message.
	/// </summary>
	public static TheoryData<string, string, string, int, string> TokenAfterACompleteActionInEveryLineForm
	{
		get
		{
			TheoryData<string, string, string, int, string> data = new();
			string[] terminators = ["\n", "\r\n", "\r"];
			foreach (string terminator in terminators)
			{
				data.Add(terminator, "then emit foo", "TX0213", 23, UnknownActionMessage("foo"));
				data.Add(terminator, "then emit reset", "TX0215", 23, MALFORMED_LIST);
				data.Add(terminator, "then emit \"x\"", "TX0215", 23, MALFORMED_LIST);
				data.Add(terminator, "then emit `x`", "TX0215", 23, MALFORMED_LIST);
			}

			return data;
		}
	}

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

	/// <summary>TX0211: a <c>match</c> without a pattern literal is reported at the keyword.</summary>
	/// <param name="line">The rule line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[InlineData("  match", 3)]
	[InlineData("  match then emit", 3)]
	[InlineData("  match \"x\"", 3)]
	[InlineData("  match ,", 3)]
	[InlineData("  match goto S", 3)]
	[InlineData("match", 1)]
	[InlineData("\tmatch", 2)]
	public void Read_TX0211_MatchWithoutAPattern_ReportsAtTheKeyword(string line, int column)
	{
		// Arrange
		string source = BASE_TEMPLATE + line + "\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0211", DiagnosticSeverity.Error, 5, column);
	}

	/// <summary>TX0212: a token other than <c>then</c> after the pattern is reported at that token.</summary>
	/// <param name="tail">The text after the pattern.</param>
	[Theory]
	[InlineData("emit")]
	[InlineData(",")]
	[InlineData("`y`")]
	[InlineData("\"s\"")]
	[InlineData("goto S")]
	[InlineData("carry")]
	[InlineData("Then emit")]
	public void Read_TX0212_TokenOtherThanThenAfterThePattern_ReportsAtThatToken(string tail)
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `x` " + tail + "\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0212", DiagnosticSeverity.Error, 5, 13);
	}

	/// <summary>TX0213: an unknown action, a literal, or <c>then</c> with nothing after it is reported at the token (or at <c>then</c>).</summary>
	/// <param name="tail">The text after the pattern.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[InlineData("then record", 18)]
	[InlineData("then", 13)]
	[InlineData("then `x`", 18)]
	[InlineData("then \"x\"", 18)]
	[InlineData("then Emit", 18)]
	[InlineData("then carry", 18)]
	[InlineData("then discard", 18)]
	[InlineData("then then", 18)]
	[InlineData("then 1", 18)]
	[InlineData("then emit, record", 24)]
	[InlineData("then emit,\trecord", 24)]
	public void Read_TX0213_UnknownAction_ReportsAtTheToken(string tail, int column)
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `x` " + tail + "\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0213", DiagnosticSeverity.Error, 5, column);
	}

	/// <summary>TX0214: <c>goto</c> without a state name word is reported at <c>goto</c>.</summary>
	/// <param name="tail">The text after the pattern.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[InlineData("then goto", 18)]
	[InlineData("then goto `x`", 18)]
	[InlineData("then goto \"x\"", 18)]
	[InlineData("then goto , emit", 18)]
	[InlineData("then goto,", 18)]
	[InlineData("then emit, goto", 24)]
	public void Read_TX0214_GotoWithoutAStateName_ReportsAtGoto(string tail, int column)
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `x` " + tail + "\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0214", DiagnosticSeverity.Error, 5, column);
	}

	/// <summary>TX0215: a missing, doubled, leading or trailing comma is reported at the comma or at the second action.</summary>
	/// <param name="tail">The text after the pattern.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[InlineData("then emit,", 22)]
	[InlineData("then emit goto S", 23)]
	[InlineData("then emit,, stop", 23)]
	[InlineData("then , emit", 18)]
	[InlineData("then emit , , stop", 25)]
	[InlineData("then goto S emit", 25)]
	[InlineData("then emit, goto S,", 30)]
	public void Read_TX0215_MalformedActionList_ReportsAtTheCommaOrTheSecondAction(string tail, int column)
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `x` " + tail + "\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0215", DiagnosticSeverity.Error, 5, column);
	}

	// ---------------------------------------------------------------- the token after a complete action (TX0213 or TX0215)

	/// <summary>
	/// TX0213: a word that is not an action name, met after a complete action where a comma was expected, is an unknown action reported
	/// at that word (with the word in the message), not a missing comma.
	/// </summary>
	/// <param name="tail">The text after the pattern.</param>
	/// <param name="column">The expected column.</param>
	/// <param name="word">The text of the offending token as written, as the message shows it.</param>
	[Theory]
	[InlineData("then emit foo", 23, "foo")]
	[InlineData("then emit Emit", 23, "Emit")]
	[InlineData("then emit 1", 23, "1")]
	[InlineData("then emit then", 23, "then")]
	[InlineData("then emit discard", 23, "discard")]
	[InlineData("then stop foo", 23, "foo")]
	[InlineData("then reset-all foo", 28, "foo")]
	[InlineData("then goto S foo", 25, "foo")]
	[InlineData("then abort foo", 24, "foo")]
	[InlineData("then abort \"why\" foo", 30, "foo")]
	[InlineData("then emit, stop foo", 29, "foo")]
	[InlineData("then emit foo, stop", 23, "foo")]
	[InlineData("then emit foo,", 23, "foo")]
	[InlineData("then emit foo bar", 23, "foo")]
	[InlineData("then emit, `x`", 24, "`x`")]
	public void Read_TX0213_WordThatIsNotAnActionAfterACompleteAction_ReportsAtThatWord(string tail, int column, string word)
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `x` " + tail + "\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnlyWithMessage(result, "TX0213", 5, column, UnknownActionMessage(word));
	}

	/// <summary>
	/// TX0215: an action word met after a complete action where a comma was expected is still two actions without a comma, reported at
	/// the second action.
	/// </summary>
	/// <param name="tail">The text after the pattern.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[InlineData("then emit reset", 23)]
	[InlineData("then emit emit", 23)]
	[InlineData("then emit reset-all", 23)]
	[InlineData("then stop finish", 23)]
	[InlineData("then abort abort", 24)]
	[InlineData("then abort \"x\" stop", 28)]
	[InlineData("then goto S emit", 25)]
	[InlineData("then goto S goto T", 25)]
	[InlineData("then emit, reset reset-all", 30)]
	public void Read_TX0215_ActionWordAfterACompleteAction_ReportsAtTheSecondAction(string tail, int column)
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `x` " + tail + "\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnlyWithMessage(result, "TX0215", 5, column, MALFORMED_LIST);
	}

	/// <summary>
	/// TX0215: a string or a pattern literal met after a complete action where a comma was expected stays two actions without a comma,
	/// reported at the literal (only <c>abort</c> takes a string, and only once).
	/// </summary>
	/// <param name="tail">The text after the pattern.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[InlineData("then emit \"x\"", 23)]
	[InlineData("then emit `x`", 23)]
	[InlineData("then stop \"x\"", 23)]
	[InlineData("then reset-all \"x\"", 28)]
	[InlineData("then goto S \"x\"", 25)]
	[InlineData("then goto S `x`", 25)]
	[InlineData("then abort `x`", 24)]
	[InlineData("then abort \"x\" \"y\"", 28)]
	[InlineData("then abort \"x\" `y`", 28)]
	public void Read_TX0215_LiteralAfterACompleteAction_ReportsAtTheLiteral(string tail, int column)
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `x` " + tail + "\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnlyWithMessage(result, "TX0215", 5, column, MALFORMED_LIST);
	}

	/// <summary>
	/// TX0213 and TX0215: the ruling for a token after a complete action holds whatever terminates the lines (LF, CR LF or a lone CR);
	/// code, line, column and message are the same.
	/// </summary>
	/// <param name="terminator">The line terminator used between the lines of the template.</param>
	/// <param name="tail">The text after the pattern.</param>
	/// <param name="code">The expected code.</param>
	/// <param name="column">The expected column.</param>
	/// <param name="message">The expected message.</param>
	[Theory]
	[MemberData(nameof(TokenAfterACompleteActionInEveryLineForm))]
	public void Read_TokenAfterACompleteAction_ReportsTheSameDiagnosticInEveryLineForm(string terminator, string tail, string code, int column, string message)
	{
		// Arrange
		string source = (BASE_TEMPLATE + "  match `x` " + tail + "\n").Replace("\n", terminator, StringComparison.Ordinal);

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnlyWithMessage(result, code, 5, column, message);
	}

	/// <summary>TX0216: two record actions or two flow actions are reported at the later action word.</summary>
	/// <param name="tail">The text after the pattern.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[InlineData("then emit, reset", 24)]
	[InlineData("then reset, reset-all", 25)]
	[InlineData("then emit, emit", 24)]
	[InlineData("then goto S, stop", 26)]
	[InlineData("then stop, finish", 24)]
	[InlineData("then fall-through, stop", 32)]
	[InlineData("then finish, goto S", 26)]
	[InlineData("then emit, reset, goto S, stop", 24)]
	[InlineData("then goto S, emit, stop", 32)]
	public void Read_TX0216_TwoActionsOfTheSameKind_ReportsAtTheLaterOne(string tail, int column)
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `x` " + tail + "\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0216", DiagnosticSeverity.Error, 5, column);
	}

	/// <summary>TX0217: <c>abort</c> together with any other action is reported at the <c>match</c> keyword, before TX0216 is considered.</summary>
	/// <param name="tail">The text after the pattern.</param>
	[Theory]
	[InlineData("then abort, emit")]
	[InlineData("then emit, abort")]
	[InlineData("then abort \"x\", stop")]
	[InlineData("then goto S, abort")]
	[InlineData("then fall-through, abort \"m\"")]
	[InlineData("then emit, reset, abort")]
	public void Read_TX0217_AbortCombinedWithAnotherAction_ReportsAtTheMatchKeyword(string tail)
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `x` " + tail + "\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0217", DiagnosticSeverity.Error, 5, 3);
	}

	/// <summary>TX0217: <c>abort</c> alone, with or without a message, is fine.</summary>
	/// <param name="tail">The text after the pattern.</param>
	[Theory]
	[InlineData("then abort")]
	[InlineData("then abort \"message\"")]
	public void Read_TX0217_AbortAlone_IsAccepted(string tail)
	{
		// Arrange
		string source = BASE_TEMPLATE + "  match `x` " + tail + "\n";

		// Act & Assert
		AssertDiagnostics(TextExtractTemplate.Parse(source));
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

	private static string UnknownActionMessage(string word)
	{
		return "Unknown action '" + word + "'; " + ACTIONS;
	}

	private static void AssertOnlyWithMessage(TemplateParseResult result, string code, int line, int column, string message)
	{
		AssertOnly(result, code, DiagnosticSeverity.Error, line, column);
		Assert.Equal(message, result.Diagnostics[0].Message);
	}
}
