// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// Tests of the lexical rules of section 2.3 of the TextExtract specification: line terminators, whitespace, comments, words and names, pattern literals, string
/// literals, punctuation and reserved words. The shape is asserted through the public API of the compiled template.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class LexicalRulesTests
{
	/// <summary>Every reserved word of section 2.3.8, each once.</summary>
	public static TheoryData<string> ReservedWords =>
		new()
		{
			"textextract", "field", "at-end", "state", "match",
			"then", "emit", "discard",
			"reset", "reset-all", "fall-through", "goto", "stop", "finish", "abort",
			"carry", "backfill", "collect", "required", "key", "placeholder",
			"type", "as", "include", "default", "import", "catalog", "entry", "uses",
		};

	// ---------------------------------------------------------------- 2.3.1 encoding and line terminators

	/// <summary>LF, CR LF and a lone CR each end a line (section 2.3.1).</summary>
	/// <param name="terminator">The line terminator.</param>
	[Theory]
	[InlineData("\n")]
	[InlineData("\r\n")]
	[InlineData("\r")]
	public void Parse_AnyLineTerminator_IsAccepted(string terminator)
	{
		// Arrange
		string source = BASE_TEMPLATE.Replace("\n", terminator, StringComparison.Ordinal);

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		AssertNames(template.FieldNames, "OK");
		AssertNames(template.StateNames, "S");
		Assert.Equal(1, template.RuleCount);
	}

	/// <summary>A CR LF pair is one terminator; LF, CR LF and a lone CR can be mixed in one text (section 2.3.1).</summary>
	[Fact]
	public void Parse_MixedTerminators_CountEachTerminatorOnce()
	{
		// Arrange
		string source = "textextract 1\r\nfield OK `y`\rfield A `x\nstate S\r\n  match `{{OK}}`\r\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0006 3:9");
	}

	/// <summary>An LF followed by a CR is two terminators, so it leaves an empty line between them (section 2.3.1).</summary>
	[Fact]
	public void Parse_LfFollowedByCr_IsTwoTerminators()
	{
		// Arrange
		string source = "textextract 1\n\rfield A = `x`\nfield OK `y`\nstate S\n  match `{{OK}}`\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0004 3:9");
	}

	/// <summary>A final line without terminator is a line (section 2.3.1).</summary>
	[Fact]
	public void Parse_FinalLineWithoutTerminator_IsALine()
	{
		// Arrange
		string source = "textextract 1\nfield OK `y`\nstate S\n  match `{{OK}}`\n  match";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0211 5:3");
	}

	/// <summary>A text whose last line is a complete directive without terminator is read in full (section 2.3.1).</summary>
	[Fact]
	public void Parse_LastRuleWithoutTerminator_IsRead()
	{
		// Arrange
		string source = "textextract 1\nfield OK `y`\nstate S\n  match `{{OK}}`";

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal(1, template.RuleCount);
	}

	/// <summary>U+2028 and U+2029 do not end a line: inside a pattern literal they are ordinary characters (section 2.3.1).</summary>
	/// <param name="separator">The separator character.</param>
	[Theory]
	[InlineData('\u2028')]
	[InlineData('\u2029')]
	public void Parse_LineAndParagraphSeparatorInsideLiteral_IsAnOrdinaryCharacter(char separator)
	{
		// Arrange
		string pattern = "x" + separator + "y";
		string source = Lines("textextract 1", "field OK `y`", "field A `" + pattern + "`", "state S", "  match `{{OK}}{{A}}`");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal(pattern, template.Fields[1].Pattern);
	}

	/// <summary>
	/// Vertical tab, form feed, NEL and the separators of the C0 range do not end a line either; as control characters they are
	/// invalid inside a literal, and the error is reported on the line that holds them (sections 2.3.1 and 2.3.5).
	/// </summary>
	/// <param name="control">The control character.</param>
	[Theory]
	[InlineData('\u000B')]
	[InlineData('\u000C')]
	[InlineData('\u0085')]
	[InlineData('\u001C')]
	[InlineData('\u001D')]
	[InlineData('\u001E')]
	[InlineData('\u001F')]
	[InlineData('\u0000')]
	[InlineData('\u007F')]
	[InlineData('\u009F')]
	public void Parse_ControlCharacterInsideLiteral_IsReportedOnItsOwnLine(char control)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x" + control + "y`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0005 3:11");
	}

	/// <summary>
	/// Outside a literal a control character, a line or paragraph separator, a no-break space or an ideographic space is not
	/// whitespace and cannot start a token: TX0004, on the line that holds it (sections 2.3.1 and 2.3.2).
	/// </summary>
	/// <param name="character">The character.</param>
	[Theory]
	[InlineData('\u000B')]
	[InlineData('\u000C')]
	[InlineData('\u0085')]
	[InlineData('\u007F')]
	[InlineData('\u2028')]
	[InlineData('\u2029')]
	[InlineData('\u00A0')]
	[InlineData('\u3000')]
	public void Parse_NonWhitespaceCharacterOutsideLiteral_IsAnInvalidCharacter(char character)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A " + character + " `x`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0004 3:9");
	}

	/// <summary>A leading byte-order mark is ignored (section 2.3.1).</summary>
	[Fact]
	public void Parse_LeadingByteOrderMark_IsIgnored()
	{
		// Arrange
		string source = "\uFEFF" + BASE_TEMPLATE;

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		AssertNames(template.FieldNames, "OK");
	}

	/// <summary>A U+FEFF anywhere but at the very start is an ordinary character: invalid outside a literal (section 2.3.1).</summary>
	[Fact]
	public void Parse_ByteOrderMarkAtTheStartOfALaterLine_IsAnInvalidCharacter()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "\uFEFFfield A `x`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0004 3:1");
	}

	/// <summary>Inside a pattern literal a U+FEFF is an ordinary character (section 2.3.5).</summary>
	[Fact]
	public void Parse_ByteOrderMarkInsideLiteral_IsKept()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x\uFEFFy`", "state S", "  match `{{OK}}{{A}}`");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal("x\uFEFFy", template.Fields[1].Pattern);
	}

	/// <summary>Non-ASCII text inside literals and comments is read as UTF-16 text (section 2.3.1).</summary>
	[Fact]
	public void Parse_NonAsciiTextInsideLiteral_IsKept()
	{
		// Arrange
		string pattern = "caf\u00E9 \U0001F600";
		string source = Lines("textextract 1", "# caf\u00E9 \U0001F600", "field OK `y`", "field A `" + pattern + "`", "state S", "  match `{{OK}}{{A}}`");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal(pattern, template.Fields[1].Pattern);
	}

	// ---------------------------------------------------------------- 2.3.2 whitespace

	/// <summary>Space and tab are whitespace, in any number and mixture, also around and after a directive (section 2.3.2).</summary>
	[Fact]
	public void Parse_TabsAndSpacesAsWhitespace_AreAccepted()
	{
		// Arrange
		string source = Lines(
			"  \t textextract \t 1 \t",
			"field\tOK\t`y`\t",
			"\t field \t A\t\t`x`   carry\t",
			"state\tS\t",
			"\tmatch\t`{{OK}}{{A}}`\t");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		AssertNames(template.FieldNames, "OK", "A");
		Assert.True(template.Fields[1].IsCarry);
		Assert.Equal(1, template.RuleCount);
	}

	/// <summary>Whitespace is optional between a literal and the token before or after it (sections 2.3.2 and 2.4).</summary>
	/// <param name="fieldLine">The field line.</param>
	/// <param name="ruleLine">The rule line.</param>
	[Theory]
	[InlineData("field OK`y`", "  match `{{OK}}`")]
	[InlineData("field OK `y`carry", "  match `{{OK}}`")]
	[InlineData("field OK `y`collect placeholder\"-\"", "  match `{{OK}}`")]
	[InlineData("field OK `y`", "  match`{{OK}}`")]
	[InlineData("field OK `y`", "  match `{{OK}}`then emit")]
	[InlineData("field OK `y`", "  match `{{OK}}`then goto S")]
	[InlineData("field OK `y`", "  match `{{OK}}` then emit,stop")]
	[InlineData("field OK `y`", "  match `{{OK}}` then emit , stop")]
	[InlineData("field OK `y`", "  match `{{OK}}` then emit\t,\tstop")]
	[InlineData("field OK `y`", "  match `{{OK}}`then abort\"stop\"")]
	[InlineData("field OK `y`", "  match `{{OK}}` then abort \"stop\"")]
	public void Parse_OptionalWhitespaceAroundLiterals_IsAccepted(string fieldLine, string ruleLine)
	{
		// Arrange
		string source = Lines("textextract 1", fieldLine, "state S", ruleLine);

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal(1, template.RuleCount);
		AssertNames(template.FieldNames, "OK");
	}

	/// <summary>Whitespace is required between two adjacent words: a keyword stuck to the next word is one unknown word (section 2.3.2).</summary>
	/// <param name="line">The line.</param>
	[Theory]
	[InlineData("fieldA `x`")]
	[InlineData("at-endemit")]
	[InlineData("stateS")]
	[InlineData("matchx")]
	public void Parse_AdjacentWordsWithoutWhitespace_AreOneUnknownKeyword(string line)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", line, "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0011 3:1");
	}

	/// <summary>A keyword stuck to the next word in a field line is not an option (section 2.3.2).</summary>
	[Fact]
	public void Parse_OptionStuckToPreviousOption_IsOneUnknownOption()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x` carrycarry", "state S", "  match `{{OK}}{{A}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0105 3:13");
	}

	/// <summary>Characters that are part of no token are TX0004 whatever they are, including non-ASCII letters (section 2.3.2).</summary>
	/// <param name="character">The character.</param>
	[Theory]
	[InlineData('=')]
	[InlineData(';')]
	[InlineData(':')]
	[InlineData('.')]
	[InlineData('@')]
	[InlineData('$')]
	[InlineData('(')]
	[InlineData(')')]
	[InlineData('[')]
	[InlineData('{')]
	[InlineData('|')]
	[InlineData('/')]
	[InlineData('\\')]
	[InlineData('!')]
	[InlineData('\'')]
	[InlineData('\u00E9')]
	[InlineData('\u00DF')]
	public void Parse_CharacterThatIsPartOfNoToken_IsAnInvalidCharacter(char character)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A " + character + " `x`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0004 3:9");
	}

	/// <summary>Only the first lexical error of a line is reported and the line is dropped (section 6.1.1).</summary>
	[Fact]
	public void Parse_SeveralInvalidCharactersOnOneLine_ReportOnlyTheFirst()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A = ; `x`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0004 3:9");
	}

	// ---------------------------------------------------------------- 2.3.3 comments

	/// <summary>Comments and blank lines may precede the header (section 2.2).</summary>
	[Fact]
	public void Parse_CommentsAndBlankLinesBeforeTheHeader_AreAccepted()
	{
		// Arrange
		string source = "# first\n\n   # second\n\t\n" + BASE_TEMPLATE;

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		AssertNames(template.FieldNames, "OK");
	}

	/// <summary>A comment may follow any directive on the same line, with or without whitespace before the hash (section 2.3.3).</summary>
	[Fact]
	public void Parse_TrailingCommentOnEveryDirective_IsIgnored()
	{
		// Arrange
		string source = Lines(
			"textextract 1 # header",
			"field OK `y` # field",
			"field A `x`collect# directly after an option",
			"at-end emit # policy",
			"state S # first",
			"  match `{{OK}}` then goto T # to T",
			"  match `{{A}}` then emit,stop # two actions",
			"state T#second",
			"  match `{{OK}}`# nothing after the pattern");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		AssertNames(template.StateNames, "S", "T");
		Assert.Equal(3, template.RuleCount);
		Assert.True(template.Fields[1].IsCollect);
		Assert.Equal(AtEndBehavior.Emit, template.AtEnd);
	}

	/// <summary>A hash inside a pattern or string literal is an ordinary character (sections 2.3.3, 2.3.5 and 2.3.6).</summary>
	[Fact]
	public void Parse_HashInsideLiterals_IsNotAComment()
	{
		// Arrange
		string source = Lines(
			"textextract 1",
			"field OK `y`",
			"field A `a#b` collect placeholder \"#\"",
			"state S",
			"  match `{{OK}}{{A}}#x`");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal("a#b", template.Fields[1].Pattern);
		Assert.Equal("#", template.Fields[1].Placeholder);
	}

	/// <summary>A comment may hold any character but the line terminators (section 2.4: <c>comment</c>).</summary>
	[Fact]
	public void Parse_CommentWithAnyCharacters_IsIgnored()
	{
		// Arrange
		string comment = "# `unclosed \"string {{ ( \u0000 \t \u007F \U0001F600 \u00E9";
		string source = Lines("textextract 1 " + comment, comment, "field OK `y`", comment, "state S", "  match `{{OK}}` " + comment);

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal(1, template.RuleCount);
	}
}
