// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Testing;

namespace GoldBull.Lode.Reading;

public sealed partial class LexicalTests
{
	/// <summary>Every escape of a quoted string yields its code points.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-LEX-015")]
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
	[InlineData("a: \"\"\"\r\n  x\\ty\r\n  \"\"\\\"\r\n  \"\"\";b: 1", "{a: \"x\ty\n\"\"\"\", b: 1}")]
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
	[InlineData("a: nullx", 1, 4)]
	[InlineData("a: nullable", 1, 4)]
	[InlineData("a: trueish", 1, 4)]
	[InlineData("a: false-1", 1, 4)]
	public void Read_ShouldNotSplitAnIdentifierAtAReservedWord(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0301", line, column);
	}
}
