// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.JmesPath.Internal;

namespace GoldBull.Json.JmesPath;

/// <summary>
/// Tests the tokens that the lexer reads from a JMESPath expression.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LexerTests
{
	private const int LENGTH = 8_192;

	/// <summary>
	/// Writes the tokens without the end token, as the kind and, when there is one, the text.
	/// </summary>
	private static string Tokens(string expression)
		=> string.Join(
			' ',
			Lexer.Tokenize(expression, LENGTH)
				.SkipLast(1)
				.Select(token => token.Text.Length == 0 ? token.Kind.ToString() : $"{token.Kind}:{token.Text}"));

	/// <summary>
	/// Gets the one token of an expression that holds one token.
	/// </summary>
	private static Token Single(string expression)
	{
		List<Token> tokens = Lexer.Tokenize(expression, LENGTH);
		Assert.Equal(2, tokens.Count);
		return tokens[0];
	}

	private static JmesPathException Refused(string expression)
		=> Assert.Throws<JmesPathException>(() => Lexer.Tokenize(expression, LENGTH));

	[Fact]
	public void Tokenize_OfAnEmptyExpression_ShouldGiveOnlyTheEnd()
	{
		Token end = Assert.Single(Lexer.Tokenize(string.Empty, LENGTH));

		Assert.Equal(TokenKind.End, end.Kind);
		Assert.Equal(0, end.Position);
	}

	[Theory]
	[InlineData(".", "Dot")]
	[InlineData(",", "Comma")]
	[InlineData(":", "Colon")]
	[InlineData("*", "Star")]
	[InlineData("@", "Current")]
	[InlineData("&", "Ampersand")]
	[InlineData("&&", "And")]
	[InlineData("|", "Pipe")]
	[InlineData("||", "Or")]
	[InlineData("!", "Not")]
	[InlineData("!=", "NotEqual")]
	[InlineData("=", "Assign")]
	[InlineData("==", "Equal")]
	[InlineData("<", "Less")]
	[InlineData("<=", "LessOrEqual")]
	[InlineData(">", "Greater")]
	[InlineData(">=", "GreaterOrEqual")]
	[InlineData("+", "Plus")]
	[InlineData("-", "Minus")]
	[InlineData("\u2212", "Minus")]
	[InlineData("\u00D7", "Multiply")]
	[InlineData("/", "Divide")]
	[InlineData("\u00F7", "Divide")]
	[InlineData("//", "IntegerDivide")]
	[InlineData("%", "Modulo")]
	[InlineData("[", "LeftBracket")]
	[InlineData("]", "RightBracket")]
	[InlineData("[?", "Filter")]
	[InlineData("[]", "Flatten")]
	[InlineData("{", "LeftBrace")]
	[InlineData("}", "RightBrace")]
	[InlineData("(", "LeftParen")]
	[InlineData(")", "RightParen")]
	[InlineData("$", "Root")]
	public void Tokenize_OfPunctuation_ShouldGiveItsKind(string expression, string expected)
	{
		Assert.Equal(expected, Tokens(expression));
	}

	[Theory]
	[InlineData("[ ]", "LeftBracket RightBracket")]
	[InlineData("===", "Equal Assign")]
	[InlineData("<>", "Less Greater")]
	[InlineData("&&&", "And Ampersand")]
	[InlineData("|||", "Or Pipe")]
	[InlineData("/ /", "Divide Divide")]
	[InlineData("**", "Star Star")]
	[InlineData("[*]", "LeftBracket Star RightBracket")]
	public void Tokenize_OfOperatorsSideBySide_ShouldPreferTheLongest(string expression, string expected)
	{
		Assert.Equal(expected, Tokens(expression));
	}

	[Theory]
	[InlineData("a", "Identifier:a")]
	[InlineData("_x1", "Identifier:_x1")]
	[InlineData("Az_09", "Identifier:Az_09")]
	[InlineData("1abc", "Number:1 Identifier:abc")]
	[InlineData("a.b_c", "Identifier:a Dot Identifier:b_c")]
	[InlineData("$x", "Variable:x")]
	[InlineData("$_a1", "Variable:_a1")]
	[InlineData("$1", "Root Number:1")]
	[InlineData("$$", "Root Root")]
	[InlineData("$x-y", "Variable:x Minus Identifier:y")]
	[InlineData("let $x=k in$x", "Identifier:let Variable:x Assign Identifier:k Identifier:in Variable:x")]
	public void Tokenize_OfNames_ShouldReadThem(string expression, string expected)
	{
		Assert.Equal(expected, Tokens(expression));
	}

	[Theory]
	[InlineData("\"foo bar\"", "foo bar")]
	[InlineData("\"a\\\"b\"", "a\"b")]
	[InlineData("\"\\u00e9\"", "\u00E9")]
	[InlineData("\"a.b\"", "a.b")]
	public void Tokenize_OfAQuotedIdentifier_ShouldDecodeItAsAJsonString(string expression, string expected)
	{
		Token token = Single(expression);

		Assert.Equal(TokenKind.QuotedIdentifier, token.Kind);
		Assert.Equal(expected, token.Text);
	}

	[Theory]
	[InlineData("'a b'", "a b")]
	[InlineData("'a\\'b'", "a'b")]
	[InlineData("'a\\\\b'", "a\\b")]
	[InlineData("'a\\nb'", "a\\nb")]
	[InlineData("'`a`'", "`a`")]
	[InlineData("'\"q\"'", "\"q\"")]
	[InlineData("'\U0001D11E'", "\U0001D11E")]
	public void Tokenize_OfARawString_ShouldEscapeOnlyTheQuoteAndTheBackslash(string expression, string expected)
	{
		Token token = Single(expression);

		Assert.Equal(TokenKind.RawString, token.Kind);
		Assert.Equal(expected, token.Text);
	}

	[Theory]
	[InlineData("`1`", "1")]
	[InlineData("` 1 `", " 1 ")]
	[InlineData("`\"a\\`b\"`", "\"a`b\"")]
	[InlineData("`\"a\\\\\"`", "\"a\\\\\"")]
	[InlineData("`\"\\u0041\"`", "\"\\u0041\"")]
	[InlineData("`foo`", "foo")]
	[InlineData("``", "")]
	public void Tokenize_OfALiteral_ShouldUnescapeOnlyTheBacktick(string expression, string expected)
	{
		Token token = Single(expression);

		Assert.Equal(TokenKind.Literal, token.Kind);
		Assert.Equal(expected, token.Text);
	}

	[Theory]
	[InlineData("0", "Number:0")]
	[InlineData("-5", "Number:-5")]
	[InlineData("007", "Number:007")]
	[InlineData("99999999999999999999", "Number:99999999999999999999")]
	[InlineData("- 5", "Minus Number:5")]
	[InlineData("\u22125", "Minus Number:5")]
	[InlineData("--5", "Minus Number:-5")]
	[InlineData("a-b", "Identifier:a Minus Identifier:b")]
	[InlineData("a--b", "Identifier:a Minus Minus Identifier:b")]
	public void Tokenize_OfNumbers_ShouldKeepTheSignThatTouchesTheDigits(string expression, string expected)
	{
		Assert.Equal(expected, Tokens(expression));
	}

	[Fact]
	public void Tokenize_ShouldSkipTheFourWhiteSpaceCharacters_AndKeepPositions()
	{
		List<Token> tokens = Lexer.Tokenize(" a\t.\r\nb ", LENGTH);

		Assert.Equal([1, 3, 6, 8], tokens.Select(token => token.Position));
	}

	[Theory]
	[InlineData("a#", 1)]
	[InlineData("a ;", 2)]
	[InlineData("a ? b : c", 2)]
	[InlineData("a[ ? b]", 3)]
	[InlineData("a ^ b", 2)]
	[InlineData("a ~ b", 2)]
	[InlineData("a \u2013 b", 2)]
	[InlineData("\u00A7", 0)]
	[InlineData("\u00E9", 0)]
	[InlineData("\\", 0)]
	[InlineData("\0", 0)]
	[InlineData("a\fb", 1)]
	[InlineData("a\u00A0", 1)]
	[InlineData("a \"abc", 2)]
	[InlineData("a 'abc", 2)]
	[InlineData("a 'a\\'", 2)]
	[InlineData("a `1", 2)]
	[InlineData("a `1\\`", 2)]
	[InlineData("a \"\\q\"", 2)]
	[InlineData("a \"\\ud800\"", 2)]
	[InlineData("a \"b\nc\"", 2)]
	[InlineData("a \"\"", 2)]
	public void Tokenize_OfTextThatIsNoToken_ShouldSayWhereItIs(string expression, int position)
	{
		JmesPathException error = Refused(expression);

		Assert.Equal(JmesPathErrorType.Syntax, error.ErrorType);
		Assert.Equal(position, error.Position);
	}

	[Fact]
	public void Tokenize_OfAnExpressionAtTheLimit_ShouldBeAccepted()
	{
		Assert.Equal(2, Lexer.Tokenize("abc", 3).Count);
	}

	[Fact]
	public void Tokenize_OfAnOverlongExpression_ShouldBeRefused()
	{
		JmesPathException error = Assert.Throws<JmesPathException>(() => Lexer.Tokenize("abcd", 3));

		Assert.Equal(JmesPathErrorType.LimitExceeded, error.ErrorType);
		Assert.Null(error.Position);
	}
}
