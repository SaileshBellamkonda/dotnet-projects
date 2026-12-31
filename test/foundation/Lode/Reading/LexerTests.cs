// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Testing;

namespace GoldBull.Lode.Reading;

/// <summary>
/// Tests of punctuation, comments, names and strings in the lexer.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class LexerTests
{
	/// <summary>An ill-formed sequence is refused at its first byte.</summary>
	/// <param name="hex">The bytes of the document in hexadecimal.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LEX-001")]
	[InlineData("613A2022FF22", "id:a : !GBLD0001@1:5")]
	[InlineData("613A2022EDA08022", "id:a : !GBLD0001@1:5")]
	[InlineData("612020C3", "id:a !GBLD0001@1:4")]
	public void Next_ShouldRefuseInvalidUtf8(string hex, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(Convert.FromHexString(hex));

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>A byte order mark is refused at the start.</summary>
	/// <param name="hex">The bytes of the document in hexadecimal.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LEX-002")]
	[InlineData("EFBBBF613A2031", "!GBLD0002@1:1")]
	public void Next_ShouldRefuseAByteOrderMark(string hex, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(Convert.FromHexString(hex));

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>A noncharacter is refused anywhere.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LEX-003")]
	[InlineData("a: \"\uffff\"", "id:a : !GBLD0003@1:5")]
	[InlineData("a: \"\ufdd0\"", "id:a : !GBLD0003@1:5")]
	[InlineData("// \U0001fffe", "!GBLD0003@1:4")]
	[InlineData("\ufffe", "!GBLD0003@1:1")]
	public void Next_ShouldRefuseANoncharacter(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>A literal control character is refused anywhere.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LEX-004")]
	[InlineData("a: \"\u0001\"", "id:a : !GBLD0004@1:5")]
	[InlineData("a: 1 // \u007f", "id:a : _int:1 !GBLD0004@1:9")]
	[InlineData("a: \u000c1", "id:a : !GBLD0004@1:4")]
	[InlineData("a\u0000", "id:a !GBLD0004@1:2")]
	public void Next_ShouldRefuseALiteralControlCharacter(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>CR LF ends a line and a CR alone is refused.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LEX-005")]
	[InlineData("a: 1\rb", "id:a : _int:1 !GBLD0005@1:5")]
	[InlineData("a: 1\r\nb", "id:a : _int:1 |id:b")]
	[InlineData("\"x\r\"", "!GBLD0005@1:3")]
	[InlineData("/*\r*/", "!GBLD0005@1:3")]
	[InlineData("r#\"\r\"#", "!GBLD0005@1:4")]
	public void Next_ShouldTakeCarriageReturnOnlyWithLineFeed(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>Whitespace separates tokens and is otherwise ignored.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LEX-006")]
	[InlineData("\ta:\t1\n      b", "_id:a : _int:1 |id:b")]
	public void Next_ShouldIgnoreTabsAndSpaces(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>Line comments and nested block comments are skipped.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LEX-007")]
	[InlineData("// c\na /* x /* y */ z */ 1 // d\n///// e\nb", "|id:a _int:1 |id:b")]
	[InlineData("//", "")]
	public void Next_ShouldSkipComments(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>Only a comment that holds a line ending breaks the line.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LEX-008")]
	[InlineData("1 /* x\ny */ 2", "int:1 |int:2")]
	[InlineData("1 /* x */ 2", "int:1 _int:2")]
	[InlineData("1 /* /*\n*/ */ 2", "int:1 |int:2")]
	public void Next_ShouldCountACommentOverLinesAsALineEnding(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>An open block comment is positioned at its start.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LEX-009")]
	[InlineData("a: 1 /* x", "id:a : _int:1 !GBLD0107@1:6")]
	[InlineData("/* a /* b */", "!GBLD0107@1:1")]
	public void Next_ShouldRefuseAnUnterminatedBlockComment(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>The removal mark is one token.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LEX-011")]
	[InlineData("/- b: 2", "/- _id:b : _int:2")]
	[InlineData("a /-1", "id:a _/- int:1")]
	public void Next_ShouldReadTheRemovalMarkAsOneToken(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>Identifiers may hold hyphens and digits.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LEX-012")]
	[InlineData("build-id _x9 a- a.b @T", "id:build-id _id:_x9 _id:a- _id:a . id:b _@ id:T")]
	public void Next_ShouldReadIdentifiersWithHyphensAndDigits(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>The dollar sign that starts a reference is a token.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LEX-012")]
	[InlineData("$.a", "$ . id:a")]
	public void Next_ShouldReadADollarAsAToken(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>A character that starts no token is refused.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LEX-014")]
	[InlineData("a: ^", "id:a : !GBLD0101@1:4")]
	[InlineData("\u00e9: 1", "!GBLD0101@1:1")]
	[InlineData("r#x", "id:r !GBLD0101@1:2")]
	[InlineData("a\ufeff", "id:a !GBLD0101@1:2")]
	public void Next_ShouldRefuseACharacterThatStartsNoToken(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>The removal mark is one token wherever it stands, also where a minus follows a division.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LEX-011")]
	[InlineData("(6 /-2)", "( int:6 _/- int:2 )")]
	[InlineData("(a/-b)", "( id:a /- id:b )")]
	public void Next_ShouldTakeTheRemovalMarkInAnExpression(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>U+FEFF after the start is ordinary text in a string or a comment.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LEX-002")]
	[InlineData("\"a\ufeff\"", "str:a\ufeff")]
	[InlineData("// \ufeff\n/* \ufeff */ a", "|id:a")]
	[InlineData("a \ufeff", "id:a !GBLD0101@1:3")]
	public void Next_ShouldTakeALaterByteOrderMarkAsText(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>The largest scalar values an escape can yield are the last ones before the noncharacters.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LEX-017")]
	[InlineData("\"\\u{10FFFD}\"", "str:\U0010fffd")]
	[InlineData("\"\\u{10FFFF}\"", "!GBLD0105@1:2")]
	public void Next_ShouldReadTheLargestScalarValue(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>A multi-byte sequence that is cut short is invalid inside a string and a comment too.</summary>
	/// <param name="hex">The bytes of the document in hexadecimal.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LEX-001")]
	[InlineData("22E28222", "!GBLD0001@1:2")]
	[InlineData("22F09F92", "!GBLD0001@1:2")]
	[InlineData("2F2F20E2820A", "!GBLD0001@1:4")]
	[InlineData("2F2A20F09F922A2F", "!GBLD0001@1:4")]
	public void Next_ShouldRefuseATruncatedSequence(string hex, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(Convert.FromHexString(hex));

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>A documentation comment is kept with the token that follows it.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The text of the comment, or null.</param>
	[Theory]
	[Trait("Case", "TC-LEX-010")]
	[InlineData("/// one\na", "one")]
	[InlineData("/// one\r\n  ///two\r\n// plain\r\n\r\na", "one\ntwo")]
	[InlineData("//// not\n// plain\na", null)]
	[InlineData("a", null)]
	public void GetDocumentation_ShouldReturnTheDocumentationBeforeAToken(string text, string? expected)
	{
		// Arrange
		byte[] utf8 = Encoding.UTF8.GetBytes(text);
		Lexer lexer = new(utf8, new LodeLimits(), new DiagnosticBag(10, null));

		// Act
		string? documentation = lexer.GetDocumentation(lexer.Next());

		// Assert
		Assert.Equal(expected, documentation);
	}
}
