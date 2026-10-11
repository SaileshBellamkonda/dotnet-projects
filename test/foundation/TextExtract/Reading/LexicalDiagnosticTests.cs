// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

/// <summary>
/// One or more tests for each of the template diagnostics TX0001 to TX0012 of section 6.2 of the TextExtract specification, the size, header and lexical errors:
/// each asserts code, severity, line and column, and that a rejected template has no model.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LexicalDiagnosticTests
{
	/// <summary>TX0001: a text longer than <c>MaxTemplateChars</c> is the only diagnostic, at 1:1.</summary>
	[Fact]
	public void Read_TX0001_TextLongerThanTheLimit_IsTheOnlyDiagnostic()
	{
		// Arrange
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxTemplateChars = 20 });

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(BASE_TEMPLATE, options);

		// Assert
		AssertOnly(result, "TX0001", DiagnosticSeverity.Error, 1, 1);
		Assert.False(result.Succeeded);
		Assert.Null(result.Template);
	}

	/// <summary>TX0002: the first directive is not the header; the diagnostic is at the first token of that line, whatever precedes it.</summary>
	/// <param name="prefix">The text before the first token of the line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[InlineData("", 1)]
	[InlineData("  ", 3)]
	[InlineData("\t", 2)]
	[InlineData("\t  ", 4)]
	public void Read_TX0002_FirstDirectiveIsNotTheHeader_ReportsAtTheFirstToken(string prefix, int column)
	{
		// Arrange
		string source = Lines(prefix + "field OK `y`", "state S", "  match `{{OK}}`", "textextract 1");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0002", DiagnosticSeverity.Error, 1, column);
	}

	/// <summary>TX0002: comments and blank lines before the first directive are skipped when locating it.</summary>
	[Fact]
	public void Read_TX0002_CommentsBeforeTheFirstDirective_AreSkipped()
	{
		// Arrange
		string source = Lines("# comment", string.Empty, "   field OK `y`", "state S", "  match `{{OK}}`", "textextract 1");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0002", DiagnosticSeverity.Error, 3, 4);
	}

	/// <summary>TX0002: a text with nothing but lines dropped for lexical errors holds no directive, and is also missing fields and states.</summary>
	[Fact]
	public void Read_TX0002_OnlyLexicallyDroppedLines_HoldsNoDirective()
	{
		// Arrange
		const string source = "=\n";

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0002 1:1", "TX0004 1:1", "TX0109 1:1", "TX0204 1:1");
	}

	/// <summary>TX0002: a line dropped for a lexical error is not the first directive line, so the header after it is the first directive.</summary>
	[Fact]
	public void Read_TX0002_DroppedLineBeforeTheHeader_IsNotTheFirstDirective()
	{
		// Arrange
		string source = Lines("field A = `x`", "textextract 1", "field OK `y`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0004 1:9");
	}

	/// <summary>TX0003: a version other than the word 1 is reported at the version token, which may be far from the keyword.</summary>
	[Fact]
	public void Read_TX0003_VersionAfterSeveralBlanks_ReportsAtTheVersionToken()
	{
		// Arrange
		string source = Lines("textextract   4 # comment", "field OK `y`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0003", DiagnosticSeverity.Error, 1, 15);
	}

	/// <summary>TX0003: a missing version is reported right after the keyword.</summary>
	[Fact]
	public void Read_TX0003_MissingVersion_ReportsAfterTheKeyword()
	{
		// Arrange
		string source = Lines("textextract", "field OK `y`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0003", DiagnosticSeverity.Error, 1, 12);
	}

	/// <summary>TX0003: the line with a bad version still counts as the header, so no TX0002 accompanies it.</summary>
	[Fact]
	public void Read_TX0003_BadVersionLine_StillCountsAsTheHeader()
	{
		// Arrange
		string source = Lines("textextract 7", "field OK `y`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		Assert.DoesNotContain(result.Diagnostics, static diagnostic => diagnostic.Code == "TX0002");
		AssertOnly(result, "TX0003", DiagnosticSeverity.Error, 1, 13);
	}

	/// <summary>TX0004: a character that is part of no token is reported at the character, and the line is dropped.</summary>
	[Fact]
	public void Read_TX0004_InvalidCharacterInAFieldLine_DropsTheLine()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A ; `x`", "state S", "  match `{{OK}}{{A}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0004 3:9", "TX0306 5:9");
	}

	/// <summary>TX0004: a supplementary character is one character of two code units and the column is that of its first unit.</summary>
	[Fact]
	public void Read_TX0004_SupplementaryCharacter_IsReportedAtItsFirstUnit()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field \U0001F600 `x`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0004", DiagnosticSeverity.Error, 3, 7);
	}

	/// <summary>TX0004: columns after a supplementary character inside a literal count both code units.</summary>
	[Fact]
	public void Read_TX0004_ColumnAfterASupplementaryCharacter_CountsCodeUnits()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `\U0001F600\U0001F600` =", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0004", DiagnosticSeverity.Error, 3, 16);
	}

	/// <summary>TX0004: an unpaired surrogate is an invalid character like any other.</summary>
	[Fact]
	public void Read_TX0004_LoneSurrogate_IsAnInvalidCharacter()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A \uD800 `x`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0004", DiagnosticSeverity.Error, 3, 9);
	}

	/// <summary>TX0005: a control character inside a rule literal is reported at the character.</summary>
	[Fact]
	public void Read_TX0005_ControlCharacterInARuleLiteral_ReportsAtTheCharacter()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `ab\u0000cd`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0005", DiagnosticSeverity.Error, 5, 12);
	}

	/// <summary>TX0005: a control character inside a string is reported at the character.</summary>
	[Fact]
	public void Read_TX0005_ControlCharacterInAString_ReportsAtTheCharacter()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{OK}}` then abort \"a\u0007b\"");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0005", DiagnosticSeverity.Error, 5, 31);
	}

	/// <summary>TX0006: a rule literal that is not closed on its line is reported at the opening backtick, and the line is dropped.</summary>
	[Fact]
	public void Read_TX0006_UnterminatedRuleLiteral_ReportsAtTheOpeningBacktick()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{OK}}");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0006", DiagnosticSeverity.Error, 5, 9);
	}

	/// <summary>TX0006: an unterminated literal after other tokens of a field line is reported at its own opening backtick.</summary>
	[Fact]
	public void Read_TX0006_UnterminatedFieldLiteralWithOptionsAfterIt_ReportsAtTheOpeningBacktick()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x collect", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0006", DiagnosticSeverity.Error, 3, 9);
	}

	/// <summary>TX0007: a string that is not closed on its line is reported at the opening quote.</summary>
	[Fact]
	public void Read_TX0007_UnterminatedString_ReportsAtTheOpeningQuote()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{OK}}` then abort \"msg");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0007", DiagnosticSeverity.Error, 5, 29);
	}

	/// <summary>TX0008: a backslash sequence other than <c>\"</c> and <c>\\</c> in a string is reported at the backslash.</summary>
	[Fact]
	public void Read_TX0008_InvalidEscapeInAString_ReportsAtTheBackslash()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `{{OK}}` then abort \"a\\nb\"");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0008", DiagnosticSeverity.Error, 5, 31);
	}

	/// <summary>TX0009: a second header line is a duplicate, whatever its version, reported at its keyword.</summary>
	/// <param name="header">The second header line.</param>
	[Theory]
	[InlineData("textextract 1")]
	[InlineData("textextract 2")]
	[InlineData("textextract")]
	[InlineData("  textextract 1 extra")]
	public void Read_TX0009_SecondHeaderLine_IsADuplicate(string header)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(header);
		string source = Lines("textextract 1", "field OK `y`", header, "state S", "  match `{{OK}}`");
		int column = header.Length - header.TrimStart().Length + 1;

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0009", DiagnosticSeverity.Error, 3, column);
	}

	/// <summary>TX0010: a line whose first token is a literal or a comma is reported at that token.</summary>
	/// <param name="line">The line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[InlineData("`x`", 1)]
	[InlineData("\"x\"", 1)]
	[InlineData(",", 1)]
	[InlineData(", field A `x`", 1)]
	[InlineData("  `x` field", 3)]
	[InlineData("\t\"x\"", 2)]
	public void Read_TX0010_LineStartingWithALiteralOrComma_ReportsAtTheToken(string line, int column)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", line, "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0010", DiagnosticSeverity.Error, 3, column);
	}

	/// <summary>TX0011: a first word that is not a directive keyword is reported at the word, also for reserved words and numbers.</summary>
	/// <param name="line">The line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[InlineData("feild A `x`", 1)]
	[InlineData("include x", 1)]
	[InlineData("emit", 1)]
	[InlineData("then", 1)]
	[InlineData("catalog 1", 1)]
	[InlineData("entry `a` `b` uses c", 1)]
	[InlineData("42", 1)]
	[InlineData("  goto S", 3)]
	public void Read_TX0011_WordThatIsNotADirectiveKeyword_ReportsAtTheWord(string line, int column)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", line, "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0011", DiagnosticSeverity.Error, 3, column);
	}

	/// <summary>TX0012: extra tokens after a state that is accepted are reported at the first extra token.</summary>
	[Fact]
	public void Read_TX0012_ExtraTokenAfterAState_ReportsAtTheToken()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S extra", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0012", DiagnosticSeverity.Error, 3, 9);
	}

	/// <summary>TX0012: extra tokens after <c>at-end</c> are reported at the first one.</summary>
	[Fact]
	public void Read_TX0012_ExtraTokenAfterAtEnd_ReportsAtTheToken()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "at-end discard extra", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0012", DiagnosticSeverity.Error, 3, 16);
	}

	/// <summary>TX0012: extra tokens after the header are reported at the first one.</summary>
	[Fact]
	public void Read_TX0012_ExtraTokenAfterTheHeader_ReportsAtTheToken()
	{
		// Arrange
		string source = Lines("textextract 1 2", "field OK `y`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0012", DiagnosticSeverity.Error, 1, 15);
	}

	/// <summary>TX0012: on a field line a string, a pattern or a comma where an option is expected ends the scan of the options.</summary>
	/// <param name="tail">The text after the pattern.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[InlineData("\"text\"", 13)]
	[InlineData("`y`", 13)]
	[InlineData(",", 13)]
	[InlineData("carry \"text\"", 19)]
	[InlineData("carry, required", 18)]
	[InlineData("carry `y` required", 19)]
	public void Read_TX0012_StringPatternOrCommaWhereAnOptionIsExpected_EndsTheScan(string tail, int column)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x` " + tail, "state S", "  match `{{OK}}{{A}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertOnly(result, "TX0012", DiagnosticSeverity.Error, 3, column);
	}

	/// <summary>TX0012: a directive that is dropped for another reason reports that reason alone, not its extra tokens.</summary>
	[Fact]
	public void Read_TX0012_ExtraTokensOnADroppedDirective_AreNotReported()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "at-end keep extra tokens", "state Bad-Name extra", "  match `{{OK}}`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0114 3:1", "TX0202 4:7");
	}
}
