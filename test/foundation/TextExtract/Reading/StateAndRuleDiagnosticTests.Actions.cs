// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

public sealed partial class StateAndRuleDiagnosticTests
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

	private static string UnknownActionMessage(string word)
	{
		return "Unknown action '" + word + "'; " + ACTIONS;
	}
}
