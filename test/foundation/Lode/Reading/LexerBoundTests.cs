// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Testing;

namespace GoldBull.Lode.Reading;

/// <summary>
/// Tests of the limits and the diagnostics of the lexer.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LexerBoundTests
{
	/// <summary>After the first error the lexer returns only errors and adds no diagnostic.</summary>
	[Fact]
	[Trait("Case", "TC-DIAG-002")]
	public void Next_ShouldKeepReturningErrorAfterTheFirstError()
	{
		// Arrange
		DiagnosticBag diagnostics = new(10, source: null);
		Lexer lexer = new("^ a ^"u8, new LodeLimits(), diagnostics);

		// Act
		TokenKind first = lexer.Next().Kind;
		TokenKind second = lexer.Next().Kind;
		TokenKind third = lexer.Next().Kind;

		// Assert
		Assert.Equal((TokenKind.Error, TokenKind.Error, TokenKind.Error), (first, second, third));
		Assert.Single(diagnostics.ToList());
	}

	/// <summary>The length is that of the value in UTF-8 bytes.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LIMIT-009")]
	[InlineData("\"abcde\"", "!GBLD0013@1:1")]
	[InlineData("\"\u00e9\u00e9\u00e9\"", "!GBLD0013@1:1")]
	[InlineData("x\"0102030405\"", "!GBLD0013@1:1")]
	[InlineData("b\"AAAAAAA=\"", "!GBLD0013@1:1")]
	[InlineData("r#\"abcde\"#", "!GBLD0013@1:1")]
	[InlineData("\"\\u{1F600}x\"", "!GBLD0013@1:1")]
	[InlineData("\"\"\"\n abcde\n \"\"\"", "!GBLD0013@1:1")]
	[InlineData("\"\"\"\nab\ncd\n\"\"\"", "!GBLD0013@1:1")]
	[InlineData("\"abcd\" x\"01020304\"", "str:abcd _bytes:01020304")]
	public void Next_ShouldRefuseAStringOrBytesValueThatIsTooLong(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text, () => new LodeLimits { MaxStringBytes = 4 });

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>Every character of the literal counts.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LIMIT-012")]
	[InlineData("12345", "!GBLD0015@1:1")]
	[InlineData("-1234", "!GBLD0015@1:1")]
	[InlineData("1_000", "!GBLD0015@1:1")]
	[InlineData("1.234", "!GBLD0015@1:1")]
	[InlineData("1h30min", "!GBLD0015@1:1")]
	[InlineData("1234", "int:1234")]
	[InlineData("2026-12-12", "date:2026-12-12")]
	public void Next_ShouldRefuseANumberOrDurationThatIsTooLong(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text, () => new LodeLimits { MaxNumberChars = 4 });

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>Comment nesting is bounded by the depth limit.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-LIMIT-015")]
	[InlineData("/* /* */ */ 1", "_int:1")]
	[InlineData("a: {} /* /* /* */ */ */", "id:a : _{ } !GBLD0011@1:13")]
	public void Next_ShouldRefuseCommentsNestedBeyondTheLimit(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text, () => new LodeLimits { MaxDepth = 2 });

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>A million openers stop at the limit.</summary>
	[Fact]
	[Trait("Case", "TC-LIMIT-006")]
	public void Next_ShouldStopDeepCommentNestingEarly()
	{
		// Arrange
		string text = string.Concat(Enumerable.Repeat("/*", 1_000_000));

		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal("!GBLD0011@1:129", tokens);
	}

	/// <summary>The length is checked before anything is allocated for the value.</summary>
	[Fact]
	[Trait("Case", "TC-LIMIT-010")]
	public void Next_ShouldRefuseAHugeStringBeforeBuildingIt()
	{
		// Arrange
		byte[] utf8 = Encoding.UTF8.GetBytes("\"" + new string('x', 5 * 1024 * 1024) + "\"");
		LodeLimits limits = new();
		DiagnosticBag diagnostics = new(limits.MaxDiagnostics, source: null);
		Lexer lexer = new(utf8, limits, diagnostics);
		long before = GC.GetAllocatedBytesForCurrentThread();

		// Act
		Token token = lexer.Next();
		long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

		// Assert
		Assert.Equal(TokenKind.Error, token.Kind);
		Assert.True(allocated < 1024 * 1024, "allocated " + allocated.ToString(CultureInfo.InvariantCulture));
	}

	/// <summary>A character outside the basic plane counts twice and a tab once.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The tokens.</param>
	[Theory]
	[Trait("Case", "TC-DIAG-003")]
	[InlineData("\"\U0001f600\" ^", "str:\U0001f600 !GBLD0101@1:6")]
	[InlineData("a:\t\t^", "id:a : !GBLD0101@1:5")]
	public void Next_ShouldCountColumnsInUtf16CodeUnits(string text, string expected)
	{
		// Act
		string tokens = LexerNotation.Of(text);

		// Assert
		Assert.Equal(expected, tokens);
	}

	/// <summary>A diagnostic carries its position, excerpt and source.</summary>
	[Fact]
	[Trait("Case", "TC-DIAG-002")]
	public void Next_ShouldFillEveryMemberOfADiagnostic()
	{
		// Arrange
		DiagnosticBag diagnostics = new(10, "doc.lode");
		Lexer lexer = new(Encoding.UTF8.GetBytes("a: 1\r\n  ^ x\r\nb"), new LodeLimits(), diagnostics);

		// Act
		while (lexer.Next().Kind is not (TokenKind.EndOfInput or TokenKind.Error))
		{
		}

		IReadOnlyList<LodeDiagnostic> found = diagnostics.ToList();

		// Assert
		LodeDiagnostic diagnostic = Assert.Single(found);
		Assert.Equal(("GBLD0101", "unexpected character ^", 2, 3, 8), (diagnostic.Code, diagnostic.Message, diagnostic.Line, diagnostic.Column, diagnostic.ByteOffset));
		Assert.Equal(("^ x", "doc.lode"), (diagnostic.Excerpt, diagnostic.Source));
	}

	/// <summary>The excerpt is bounded and splits no surrogate pair.</summary>
	[Fact]
	[Trait("Case", "TC-DIAG-005")]
	public void Next_ShouldCutTheExcerptAtEightyCodeUnits()
	{
		// Arrange
		DiagnosticBag diagnostics = new(10, "doc.lode");
		Lexer lexer = new(Encoding.UTF8.GetBytes("a: ^" + new string('x', 78) + "\U0001f600y"), new LodeLimits(), diagnostics);

		// Act
		while (lexer.Next().Kind is not (TokenKind.EndOfInput or TokenKind.Error))
		{
		}

		IReadOnlyList<LodeDiagnostic> found = diagnostics.ToList();

		// Assert
		Assert.Equal("^" + new string('x', 78), Assert.Single(found).Excerpt);
	}

	/// <summary>An excerpt cannot reorder or move the text around it.</summary>
	[Fact]
	[Trait("Case", "TC-DIAG-006")]
	public void Next_ShouldCleanTheExcerpt()
	{
		// Arrange
		DiagnosticBag diagnostics = new(10, "doc.lode");
		Lexer lexer = new(Encoding.UTF8.GetBytes("a: ^\t\u202e\u2028"), new LodeLimits(), diagnostics);

		// Act
		while (lexer.Next().Kind is not (TokenKind.EndOfInput or TokenKind.Error))
		{
		}

		IReadOnlyList<LodeDiagnostic> found = diagnostics.ToList();

		// Assert
		Assert.Equal("^???", Assert.Single(found).Excerpt);
	}

	/// <summary>Bidi controls in comments and strings warn.</summary>
	[Fact]
	[Trait("Case", "TC-DIAG-008")]
	public void Next_ShouldWarnAboutBidiControlCharacters()
	{
		// Arrange
		DiagnosticBag diagnostics = new(10, "doc.lode");
		Lexer lexer = new(Encoding.UTF8.GetBytes("// \u202ex\na: \"\u2066y\""), new LodeLimits(), diagnostics);

		// Act
		while (lexer.Next().Kind is not (TokenKind.EndOfInput or TokenKind.Error))
		{
		}

		IReadOnlyList<LodeDiagnostic> found = diagnostics.ToList();

		// Assert
		Assert.Equal([("GBLD0601", 1, 4), ("GBLD0601", 2, 5)], [.. found.Select(d => (d.Code, d.Line, d.Column))]);
	}
}
