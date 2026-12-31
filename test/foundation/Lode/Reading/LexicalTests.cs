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
public sealed partial class LexicalTests
{
	/// <summary>Ill-formed UTF-8 has no excerpt and is positioned at the first byte of the sequence.</summary>
	/// <param name="hex">The bytes of the document in hexadecimal.</param>
	[Theory]
	[Trait("Case", "TC-LEX-001")]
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
	[InlineData("a: ^", 1, 4)]
	[InlineData("\u00e9: 1", 1, 1)]
	public void Read_ShouldRefuseACharacterThatStartsNoToken(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0101", line, column);
	}
}
