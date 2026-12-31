// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Testing;

namespace GoldBull.Lode.Reading;

/// <summary>
/// Tests of encoding, comments, names, numbers and strings.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LexicalTests
{
	/// <summary>Ill-formed UTF-8 has no excerpt and is positioned at the first byte of the sequence.</summary>
	/// <param name="hex">The bytes of the document in hexadecimal.</param>
	[Theory]
	[Trait("Case", "TC-LEX-001")]
	[Trait("Category", "Pending")]
	[InlineData("613A2022FF22")]
	[InlineData("613A2022EDA08022")]
	public void Read_ShouldRefuseInvalidUtf8AtItsFirstByte(string hex)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(LodeInput.Bytes(hex));

		// Assert
		LodeDiagnostic diagnostic = outcome.AssertError("GBLD0001", 1, 5);
		Assert.Equal((4, string.Empty), (diagnostic.ByteOffset, diagnostic.Excerpt));
	}

	/// <summary>A byte order mark is refused at the start.</summary>
	[Fact]
	[Trait("Case", "TC-LEX-002")]
	[Trait("Category", "Pending")]
	public void Read_ShouldRefuseAByteOrderMark()
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(LodeInput.Bytes("EFBBBF613A2031"));

		// Assert
		Assert.Equal(0, outcome.AssertError("GBLD0002", 1, 1).ByteOffset);
	}

	/// <summary>A noncharacter is refused in a string and in a comment.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LEX-003")]
	[Trait("Category", "Pending")]
	[InlineData("a: \"\uffff\"", 1, 5)]
	[InlineData("a: \"\ufdd0\"", 1, 5)]
	[InlineData("// \U0001fffe", 1, 4)]
	public void Read_ShouldRefuseANoncharacter(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0003", line, column);
	}

	/// <summary>A literal control character is refused anywhere.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LEX-004")]
	[Trait("Category", "Pending")]
	[InlineData("a: \"\u0001\"", 1, 5)]
	[InlineData("a: 1 // \u007f", 1, 9)]
	[InlineData("a: \u000c1", 1, 4)]
	public void Read_ShouldRefuseALiteralControlCharacter(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0004", line, column);
	}

	/// <summary>A carriage return without a line feed is refused.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LEX-005")]
	[Trait("Category", "Pending")]
	[InlineData("a: 1\rb: 2", 1, 5)]
	public void Read_ShouldRefuseACarriageReturnAlone(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0005", line, column);
	}

	/// <summary>CR LF ends a line.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LEX-005")]
	[Trait("Category", "Pending")]
	[InlineData("a: 1\r\nb: 2", "{a: 1, b: 2}")]
	public void Read_ShouldTreatCarriageReturnLineFeedAsOneLineEnding(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>Tabs and spaces are whitespace and the last line needs no ending.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LEX-006")]
	[Trait("Category", "Pending")]
	[InlineData("\ta:\t1\n      b: 2", "{a: 1, b: 2}")]
	[InlineData("a: 1", "{a: 1}")]
	public void Read_ShouldIgnoreIndentationAndAMissingFinalLineEnding(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>Line comments and nested block comments are skipped.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LEX-007")]
	[Trait("Category", "Pending")]
	[InlineData("// c\na: /* x /* y */ z */ 1 // d\n///// e\nb: 2", "{a: 1, b: 2}")]
	public void Read_ShouldSkipLineAndNestedBlockComments(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>A block comment that spans lines ends the entry.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LEX-008")]
	[Trait("Category", "Pending")]
	[InlineData("a: 1 /* x\ny */ b: 2", "{a: 1, b: 2}")]
	public void Read_ShouldSeparateEntriesByACommentOverLines(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>A block comment on one line does not end the entry.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LEX-008")]
	[Trait("Category", "Pending")]
	[InlineData("a: 1 /* x */ b: 2", 1, 14)]
	public void Read_ShouldNotSeparateEntriesByACommentOnOneLine(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0203", line, column);
	}

	/// <summary>An open block comment is positioned at its start.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LEX-009")]
	[Trait("Category", "Pending")]
	[InlineData("a: 1 /* x", 1, 6)]
	[InlineData("/* a /* b */", 1, 1)]
	public void Read_ShouldRefuseAnUnterminatedBlockComment(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0107", line, column);
	}

	/// <summary>A documentation comment does not change the data.</summary>
	[Fact]
	[Trait("Case", "TC-LEX-010")]
	[Trait("Category", "Pending")]
	public void Read_ShouldIgnoreADocumentationComment()
	{
		// Act
		LodeReadOutcome commented = LodeInput.Read("/// text\na: 1");
		LodeReadOutcome plain = LodeInput.Read("a: 1");

		// Assert
		commented.AssertData("{a: 1}");
		Assert.Equal(plain.AssertRead(), commented.AssertRead());
	}

	/// <summary>An entry after the removal mark is not part of the data.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LEX-011")]
	[Trait("Category", "Pending")]
	[InlineData("a: 1\n/- b: 2\nc: 3", "{a: 1, c: 3}")]
	[InlineData("/- x { y: 1 }\nc: 3", "{c: 3}")]
	public void Read_ShouldLeaveOutARemovedEntry(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>A removed entry still has to be valid.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LEX-011")]
	[Trait("Category", "Pending")]
	[InlineData("a: 1\n/- b: ]", 2, 7)]
	public void Read_ShouldRefuseARemovedEntryThatIsNotValid(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0201", line, column);
	}

	/// <summary>Identifiers may hold hyphens and digits; other keys are quoted.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LEX-012")]
	[Trait("Category", "Pending")]
	[InlineData("build-id: 1\n_x9: 2\na-: 3\n\"content type\": 4", "{build-id: 1, _x9: 2, a-: 3, content type: 4}")]
	public void Read_ShouldAcceptIdentifiersWithHyphensAndQuotedKeys(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>Reserved words are keys like any other.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LEX-013")]
	[Trait("Category", "Pending")]
	[InlineData("true: 1\nnull: 2\ntype: \"queue\"\nwhere: \"eu\"\nlet: 3\nimport: 4", "{true: 1, null: 2, type: \"queue\", where: \"eu\", let: 3, import: 4}")]
	public void Read_ShouldAcceptReservedWordsAsKeys(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>A character that starts no token is refused.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LEX-014")]
	[Trait("Category", "Pending")]
	[InlineData("a: ^", 1, 4)]
	[InlineData("\u00e9: 1", 1, 1)]
	public void Read_ShouldRefuseACharacterThatStartsNoToken(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0101", line, column);
	}

	/// <summary>Every escape of a quoted string yields its code points.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LEX-015")]
	[Trait("Category", "Pending")]
	[InlineData("a: \"\\\"\\\\\\/\\b\\f\\n\\r\\t\"", "{a: \"\"\\/\u0008\u000c\n\r\t\"}")]
	[InlineData("b: \"\\u0041\\u{1F600}\\uD83D\\uDE00\"", "{b: \"A\U0001f600\U0001f600\"}")]
	public void Read_ShouldDecodeTheEscapesOfAQuotedString(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>An escape that the language does not have is refused.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LEX-016")]
	[Trait("Category", "Pending")]
	[InlineData("a: \"\\q\"", 1, 5)]
	[InlineData("a: \"\\u12\"", 1, 5)]
	[InlineData("a: \"\\u{110000}\"", 1, 5)]
	[InlineData("a: \"\\u{}\"", 1, 5)]
	public void Read_ShouldRefuseAnInvalidEscape(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0104", line, column);
	}

	/// <summary>An escape may not yield a surrogate or a noncharacter.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LEX-017")]
	[Trait("Category", "Pending")]
	[InlineData("a: \"\\uD800\"", 1, 5)]
	[InlineData("a: \"\\uDC00\"", 1, 5)]
	[InlineData("a: \"\\uD800x\"", 1, 5)]
	[InlineData("a: \"\\uFFFF\"", 1, 5)]
	[InlineData("a: \"\\u{D800}\"", 1, 5)]
	public void Read_ShouldRefuseAnEscapeThatYieldsNoScalarValue(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0105", line, column);
	}

	/// <summary>A quoted string holds no literal tab and ends on its line.</summary>
	/// <param name="text">The document.</param>
	/// <param name="code">The expected code.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LEX-018")]
	[Trait("Category", "Pending")]
	[InlineData("a: \"x\ty\"", "GBLD0103", 1, 6)]
	[InlineData("a: \"x", "GBLD0102", 1, 4)]
	[InlineData("a: \"x\nb: 1", "GBLD0102", 1, 4)]
	public void Read_ShouldRefuseATabAndAMissingQuote(string text, string code, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError(code, line, column);
	}

	/// <summary>A raw string has no escapes and normalizes line endings.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LEX-019")]
	[Trait("Category", "Pending")]
	[InlineData("a: r#\"^\\d+\"q\"\"#", "{a: \"^\\d+\"q\"\"}")]
	[InlineData("b: r##\"x\"#y\"##", "{b: \"x\"#y\"}")]
	[InlineData("c: r#\"1\r\n2\"#", "{c: \"1\n2\"}")]
	public void Read_ShouldTakeARawStringAsItIsWritten(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>A raw string needs its closing quote and number signs.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LEX-020")]
	[Trait("Category", "Pending")]
	[InlineData("a: r#\"x\"", 1, 4)]
	[InlineData("a: r##\"x\"#", 1, 4)]
	public void Read_ShouldRefuseAnUnterminatedRawString(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0106", line, column);
	}

	/// <summary>The indentation of the closing line is removed from every line.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LEX-021")]
	[Trait("Category", "Pending")]
	[InlineData("motd: \"\"\"\n    Hello,\n      world\n\n    \"\"\"", "{motd: \"Hello,\n  world\n\"}")]
	public void Read_ShouldRemoveTheMarginOfAMultilineString(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>Escapes apply and CR LF becomes LF.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LEX-022")]
	[Trait("Category", "Pending")]
	[InlineData("a: \"\"\"\r\n  x\\ty\r\n  \"\"\\\"\r\n  \"\"\";b: 1", "{a: \"x\ty\n\"\"\", b: 1}")]
	public void Read_ShouldApplyEscapesAndNormalizeLineEndingsOfAMultilineString(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>The opening delimiter ends its line.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LEX-023")]
	[Trait("Category", "Pending")]
	[InlineData("a: \"\"\"x\"\"\"", 1, 7)]
	public void Read_ShouldRefuseTextAfterTheOpeningDelimiter(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0108", line, column);
	}

	/// <summary>Every line starts with the margin.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LEX-024")]
	[Trait("Category", "Pending")]
	[InlineData("a: \"\"\"\n    x\n  y\n    \"\"\"", 3, 1)]
	public void Read_ShouldRefuseALineWithoutTheMargin(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0109", line, column);
	}

	/// <summary>The closing delimiter stands on a line of its own.</summary>
	/// <param name="text">The document.</param>
	/// <param name="code">The expected code.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LEX-025")]
	[Trait("Category", "Pending")]
	[InlineData("a: \"\"\"\nx", "GBLD0110", 1, 4)]
	[InlineData("a: \"\"\"\n  x\"\"\"\n  \"\"\"", "GBLD0111", 2, 4)]
	public void Read_ShouldRefuseAMultilineStringThatIsNotClosed(string text, string code, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError(code, line, column);
	}

	/// <summary>A raw string is no key and no label.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LEX-026")]
	[Trait("Category", "Pending")]
	[InlineData("r#\"k\"#: 1", 1, 1)]
	[InlineData("a r#\"x\"# { }", 1, 3)]
	public void Read_ShouldRefuseARawStringAsKeyOrLabel(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0206", line, column);
	}

	/// <summary>A prefix glued to the quote makes a literal; with a space it is a key and a label.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LEX-027")]
	[Trait("Category", "Pending")]
	[InlineData("a: b\"AA==\"", "{a: bytes:00}")]
	[InlineData("b \"x\" { }", "{b: {x: {}}}")]
	public void Read_ShouldReadAPrefixAsBytesOnlyWhenGluedToTheQuote(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>Signs, separators, hexadecimal and binary forms are Integers of any size.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LEX-028")]
	[Trait("Category", "Pending")]
	[InlineData("[42, -7, +5, 1_000, 0xFF, 0b1010, -0, 123456789012345678901234567890]", "[42, -7, 5, 1000, 255, 10, 0, 123456789012345678901234567890]")]
	public void Read_ShouldReadEveryIntegerForm(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>A Number keeps its digits in normalized text.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LEX-029")]
	[Trait("Category", "Pending")]
	[InlineData("[19.90, 1E+3, +6.02e23, -0.0, 1_0.5_0]", "[n:19.90, n:1e3, n:6.02e23, n:-0.0, n:10.50]")]
	public void Read_ShouldKeepTheDigitsOfANumber(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>A token that starts like a number and is none is refused.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LEX-030")]
	[Trait("Category", "Pending")]
	[InlineData("a: 1abc", 1, 4)]
	[InlineData("a: 007", 1, 4)]
	[InlineData("a: 1__0", 1, 4)]
	[InlineData("a: 1_", 1, 4)]
	[InlineData("a: 0X1F", 1, 4)]
	[InlineData("a: 5-", 1, 4)]
	public void Read_ShouldRefuseAnInvalidNumber(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0112", line, column);
	}

	/// <summary>Dates and times are one token each.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LEX-031")]
	[Trait("Category", "Pending")]
	[InlineData("[2026-12-12, 10:00:00]", "[date:2026-12-12, time:10:00:00.0000000]")]
	public void Read_ShouldTakeTheLongestToken(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>nullx is one identifier and not the value null.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-LEX-031")]
	[Trait("Category", "Pending")]
	[InlineData("a: nullx", 1, 4)]
	public void Read_ShouldNotSplitAnIdentifierAtAReservedWord(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0201", line, column);
	}
}
