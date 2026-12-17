// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Reading.ReadingTestSupport;

namespace GoldBull.TextExtract.Reading;

public sealed partial class LexicalRulesTests
{
	// ---------------------------------------------------------------- 2.3.5 pattern literals

	/// <summary>Everything between the delimiters is taken literally, backslashes, tabs, hashes and quotes included (section 2.3.5).</summary>
	[Fact]
	public void Parse_PatternLiteral_IsTakenLiterally()
	{
		// Arrange
		string pattern = "\\d+\t#\"x\\\\";
		string source = Lines("textextract 1", "field OK `y`", "field A `" + pattern + "`", "state S", "  match `{{OK}}{{A}}`");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal(pattern, template.Fields[1].Pattern);
	}

	/// <summary>Leading and trailing spaces inside a literal are part of the pattern (section 2.3.5).</summary>
	[Fact]
	public void Parse_LeadingAndTrailingSpacesInsideLiteral_AreKept()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `  a b  `", "state S", "  match `{{OK}}{{A}}`");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal("  a b  ", template.Fields[1].Pattern);
	}

	/// <summary>A backtick inside a literal is written as two backticks and decoded to one (section 2.3.5).</summary>
	/// <param name="written">The literal text as written between the delimiters.</param>
	/// <param name="decoded">The decoded pattern.</param>
	[Theory]
	[InlineData("a``b", "a`b")]
	[InlineData("````", "``")]
	[InlineData("``", "`")]
	[InlineData("``a", "`a")]
	[InlineData("a``", "a`")]
	[InlineData("a``b``c", "a`b`c")]
	public void Parse_DoubledBacktickInsideLiteral_IsDecodedToOne(string written, string decoded)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `" + written + "`", "state S", "  match `{{OK}}{{A}}`");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal(decoded, template.Fields[1].Pattern);
	}

	/// <summary>A literal whose last two backticks are a doubled backtick is not closed (section 2.3.5).</summary>
	[Fact]
	public void Parse_LiteralEndingInADoubledBacktick_IsUnterminated()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x``", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0006 3:9");
	}

	/// <summary>A literal must close on the line it starts on, also when the next line holds a backtick (section 2.3.5).</summary>
	[Fact]
	public void Parse_LiteralClosedOnTheNextLine_IsUnterminated()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x", "y`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		Assert.Contains("TX0006 3:9", Positions(result));
		Assert.False(result.Succeeded);
	}

	/// <summary>A tab inside a pattern literal is allowed and kept (section 2.3.5).</summary>
	[Fact]
	public void Parse_TabInsideLiteral_IsAllowed()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x\ty`", "state S", "  match `{{OK}}{{A}}`");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal("x\ty", template.Fields[1].Pattern);
	}

	/// <summary>A control character other than tab inside a rule literal is TX0005 (section 2.3.5).</summary>
	[Fact]
	public void Parse_ControlCharacterInsideRuleLiteral_IsRejectedAtTheCharacter()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `a\u0001b`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0005 5:11");
	}

	/// <summary>An empty rule pattern is valid: it matches every line (section 2.3.5).</summary>
	[Fact]
	public void Parse_EmptyRulePattern_IsValid()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match ``");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal(2, template.RuleCount);
	}

	/// <summary>An empty rule pattern with actions is valid too (section 2.3.5).</summary>
	[Fact]
	public void Parse_EmptyRulePatternWithActions_IsValid()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}`", "  match `` then emit, goto S");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal(2, template.RuleCount);
	}

	/// <summary>The length of a literal for the limits is the number of decoded characters: a doubled backtick counts one (section 2.3.5).</summary>
	[Fact]
	public void Parse_DoubledBacktickInsideLiteral_CountsOneCharacterForTheLimit()
	{
		// Arrange
		string decodedFive = Lines("textextract 1", "field A `" + new string('`', 10) + "`", "state S", "  match `{{A}}`");
		string decodedSix = Lines("textextract 1", "field A `" + new string('`', 12) + "`", "state S", "  match `{{A}}`");
		TemplateOptions options = Limited(TemplateLimits.Default with { MaxPatternChars = 5 });

		// Act
		TextExtractTemplate template = ParseClean(decodedFive, options);
		TemplateParseResult tooLong = TextExtractTemplate.Parse(decodedSix, options);

		// Assert
		Assert.Equal(new string('`', 5), template.Fields[0].Pattern);
		AssertDiagnostics(tooLong, "TX0302 2:9");
	}

	// ---------------------------------------------------------------- 2.3.6 string literals

	/// <summary>Inside a string <c>\"</c> is a double quote and <c>\\</c> a backslash (section 2.3.6).</summary>
	[Fact]
	public void Parse_StringEscapes_AreDecoded()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x` collect placeholder \"a\\\"b\\\\c\"", "state S", "  match `{{OK}}{{A}}`");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal("a\"b\\c", template.Fields[1].Placeholder);
	}

	/// <summary>The placeholder string may be empty, which is not the same as no placeholder (section 2.5.1).</summary>
	[Fact]
	public void Parse_EmptyPlaceholderString_IsAnEmptyPlaceholder()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x` collect placeholder \"\"", "state S", "  match `{{OK}}{{A}}`");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal(string.Empty, template.Fields[1].Placeholder);
		Assert.Null(template.Fields[0].Placeholder);
	}

	/// <summary>A tab, a backtick and a hash inside a string are ordinary characters (section 2.3.6).</summary>
	[Fact]
	public void Parse_TabBacktickAndHashInsideString_AreKept()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x` collect placeholder \"a\t`#b\"", "state S", "  match `{{OK}}{{A}}`");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal("a\t`#b", template.Fields[1].Placeholder);
	}

	/// <summary>Any backslash sequence in a string other than <c>\"</c> and <c>\\</c> is TX0008 at the backslash (section 2.3.6).</summary>
	/// <param name="escaped">The character after the backslash.</param>
	[Theory]
	[InlineData('n')]
	[InlineData('t')]
	[InlineData('r')]
	[InlineData('0')]
	[InlineData('\'')]
	[InlineData('`')]
	[InlineData('u')]
	[InlineData('/')]
	[InlineData(' ')]
	public void Parse_OtherBackslashSequenceInString_IsRejectedAtTheBackslash(char escaped)
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x` collect placeholder \"a\\" + escaped + "b\"", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0008 3:35");
	}

	/// <summary>A string that ends with a backslash before the closing quote is escaped: the quote is part of the string (section 2.3.6).</summary>
	[Fact]
	public void Parse_StringEndingInEscapedQuote_IsUnterminated()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x` collect placeholder \"a\\\"", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0007 3:33");
	}

	/// <summary>A control character other than tab inside a string is TX0005 at the character (section 2.3.6).</summary>
	[Fact]
	public void Parse_ControlCharacterInsideString_IsRejectedAtTheCharacter()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x` collect placeholder \"a\u0001b\"", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0005 3:35");
	}

	/// <summary>A control character met before the end of a string that is never closed is TX0005, not TX0007 (section 6.1.1).</summary>
	[Fact]
	public void Parse_ControlCharacterInsideUnterminatedString_IsReportedBeforeTheMissingQuote()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "field A `x` collect placeholder \"a\u0001b", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0005 3:35");
	}

	/// <summary>The abort message is a string literal with the same escapes (sections 2.3.6 and 2.5.4).</summary>
	[Fact]
	public void Parse_AbortMessageWithEscapes_IsAccepted()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}` then abort \"say \\\"hi\\\" \\\\ bye\"");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal(1, template.RuleCount);
	}

	// ---------------------------------------------------------------- 2.3.7 punctuation

	/// <summary>The comma separates actions and is allowed nowhere else (section 2.3.7).</summary>
	[Fact]
	public void Parse_CommaBetweenActions_IsAccepted()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "state S", "  match `{{OK}}` then emit, goto S");

		// Act
		TextExtractTemplate template = ParseClean(source);

		// Assert
		Assert.Equal(1, template.RuleCount);
	}

	/// <summary>A comma at the start of a line is TX0010 (a line must start with a keyword).</summary>
	[Fact]
	public void Parse_CommaAtTheStartOfALine_IsExpectedKeyword()
	{
		// Arrange
		string source = Lines("textextract 1", "field OK `y`", "  , field A `x`", "state S", "  match `{{OK}}`");

		// Act
		TemplateParseResult result = TextExtractTemplate.Parse(source);

		// Assert
		AssertDiagnostics(result, "TX0010 3:3");
	}
}
