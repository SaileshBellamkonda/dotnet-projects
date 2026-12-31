// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Testing;

namespace GoldBull.Lode.Reading;

/// <summary>
/// Tests of documents, separators, blocks and keys.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GrammarTests
{
	/// <summary>A document without content is an empty map.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-GRAM-001")]
	[InlineData("", "{}")]
	[InlineData("\n\n", "{}")]
	[InlineData("// only a comment", "{}")]
	[InlineData("{}", "{}")]
	public void Read_ShouldReadAnEmptyDocumentAsAnEmptyMap(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>The root may be one value.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-GRAM-002")]
	[InlineData("42", "42")]
	[InlineData("\"a\"", "\"a\"")]
	[InlineData("[1]", "[1]")]
	[InlineData("{a: 1}", "{a: 1}")]
	[InlineData("@Off", "@Off")]
	[InlineData("null", "null")]
	public void Read_ShouldReadASingleValueRoot(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>Nothing follows a root value.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-GRAM-003")]
	[InlineData("42\na: 1", 2, 1)]
	public void Read_ShouldRefuseContentAfterARootValue(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0201", line, column);
	}

	/// <summary>The token after the first one tells an entry from a value.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-GRAM-004")]
	[InlineData("\"k\": 1", "{k: 1}")]
	[InlineData("a.b: 1", "{a: {b: 1}}")]
	[InlineData("a \"x\" { }", "{a: {x: {}}}")]
	[InlineData("a { }", "{a: {}}")]
	public void Read_ShouldDetectAnEntryAfterTheFirstToken(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>Line endings and semicolons separate entries.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-GRAM-005")]
	[InlineData("a: 1\nb: 2", "{a: 1, b: 2}")]
	[InlineData("a: 1;b: 2", "{a: 1, b: 2}")]
	[InlineData("a: 1;\nb: 2;", "{a: 1, b: 2}")]
	[InlineData("a: 1\n;\nb: 2\n\n", "{a: 1, b: 2}")]
	public void Read_ShouldSeparateEntriesByLineEndingsAndSemicolons(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>A semicolon needs an entry before it.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-GRAM-006")]
	[InlineData("a: 1;;b: 2", 1, 6)]
	[InlineData(";a: 1", 1, 1)]
	[InlineData("a: 1\n;\n;b: 2", 3, 1)]
	public void Read_ShouldRefuseAnEmptyEntry(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0204", line, column);
	}

	/// <summary>Two entries or elements need a separator.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-GRAM-007")]
	[InlineData("a: 1 b: 2", 1, 6)]
	[InlineData("a: {x: 1} b: 2", 1, 11)]
	[InlineData("[1 2]", 1, 4)]
	[InlineData("a: [1] b: 2", 1, 8)]
	public void Read_ShouldRefuseAMissingSeparator(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0203", line, column);
	}

	/// <summary>A line ending inside an unfinished entry does not end it.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-GRAM-008")]
	[InlineData("timeout:\n  30s", "{timeout: ticks:300000000}")]
	[InlineData("timeout\n: 30s", "{timeout: ticks:300000000}")]
	[InlineData("service \"billing\"\n{\n  port: 8080\n}", "{service: {billing: {port: 8080}}}")]
	public void Read_ShouldContinueAnIncompleteEntryOnTheNextLine(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>A complete value ends at its line.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-GRAM-009")]
	[InlineData("port: 8080\n  + 1", 2, 3)]
	public void Read_ShouldNotContinueAValueOnTheNextLine(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0201", line, column);
	}

	/// <summary>Semicolons and commas allow a document on one line.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-GRAM-010")]
	[InlineData("name:\"api\";listen:{host:\"0.0.0.0\";port:8080};tags:[\"a\",\"b\"]", "{name: \"api\", listen: {host: \"0.0.0.0\", port: 8080}, tags: [\"a\", \"b\"]}")]
	public void Read_ShouldReadTheCompactForm(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>Commas and line endings separate elements, and a trailing comma is allowed.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-GRAM-011")]
	[InlineData("[1,2,]", "[1, 2]")]
	[InlineData("[\n1\n2\n]", "[1, 2]")]
	[InlineData("[1\n,\n2]", "[1, 2]")]
	[InlineData("[]", "[]")]
	[InlineData("[\n]", "[]")]
	public void Read_ShouldAcceptEveryListSeparator(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>A comma needs an element before it.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-GRAM-012")]
	[InlineData("[1,,2]", 1, 4)]
	[InlineData("[,1]", 1, 2)]
	public void Read_ShouldRefuseAnEmptyElement(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0204", line, column);
	}

	/// <summary>A token that cannot stand at its place is refused.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-GRAM-013")]
	[InlineData("a: }", 1, 4)]
	[InlineData("a 1", 1, 3)]
	[InlineData("{a: 1]", 1, 6)]
	public void Read_ShouldRefuseAnUnexpectedToken(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0201", line, column);
	}

	/// <summary>The end of input has its own code and an empty excerpt.</summary>
	/// <param name="text">The document.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-GRAM-014")]
	[InlineData("a:", 3)]
	[InlineData("a: {", 5)]
	[InlineData("[1,", 4)]
	public void Read_ShouldRefuseAnUnexpectedEndOfInput(string text, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		Assert.Equal(string.Empty, outcome.AssertError("GBLD0202", 1, column).Excerpt);
	}

	/// <summary>A block is a map; each label adds a level.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-GRAM-015")]
	[InlineData("listen { host: \"h\"; port: 1 }\nk \"a\" \"b\" { v: 1 }", "{listen: {host: \"h\", port: 1}, k: {a: {b: {v: 1}}}}")]
	public void Read_ShouldReadBlocksAndLabelledBlocks(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>A label is separated from the key.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-GRAM-016")]
	[InlineData("a\"x\" { }", 1, 2)]
	public void Read_ShouldRefuseALabelWithoutASpace(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0201", line, column);
	}

	/// <summary>A dotted key is a path; a quoted key with a dot is one key.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-GRAM-017")]
	[InlineData("log.level: \"info\"\n\"a.b\": 1", "{log: {level: \"info\"}, a.b: 1}")]
	public void Read_ShouldTellDottedKeysFromQuotedKeys(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>The segments of a dotted key are not spaced.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-GRAM-018")]
	[InlineData("a .b: 1", 1, 2)]
	[InlineData("a. b: 1", 1, 3)]
	public void Read_ShouldRefuseWhitespaceAroundTheDotOfAKey(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0205", line, column);
	}

	/// <summary>Blocks and dotted keys merge into the map that appeared first.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-GRAM-019")]
	[InlineData("service \"a\" {}\nx: 1\nservice \"b\" {}\nlog.level: \"i\"\nlog.file: \"f\"", "{service: {a: {}, b: {}}, x: 1, log: {level: \"i\", file: \"f\"}}")]
	public void Read_ShouldMergeImpliedMapsInFirstAppearanceOrder(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>The second key is reported.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-GRAM-020")]
	[InlineData("a: 1\na: 2", 2, 1)]
	[InlineData("service \"a\" {}\nservice \"a\" {}", 2, 1)]
	[InlineData("{a: 1; a: 2}", 1, 8)]
	[InlineData("a: 1\n\"a\": 2", 2, 1)]
	public void Read_ShouldRefuseADuplicateKey(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0302", line, column);
	}

	/// <summary>The message names the key.</summary>
	[Fact]
	[Trait("Case", "TC-GRAM-020")]
	public void Read_ShouldNameTheDuplicateKey()
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read("a: 1\na: 2");

		// Assert
		Assert.Equal("duplicate key a", outcome.AssertError("GBLD0302", 2, 1).Message);
	}

	/// <summary>A key that has a value takes no further members.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-GRAM-021")]
	[InlineData("log: {level: \"i\"}\nlog.file: \"f\"", 2, 1)]
	[InlineData("log.level: \"i\"\nlog: {file: \"f\"}", 2, 1)]
	[InlineData("a: {}\na \"b\" {}", 2, 1)]
	[InlineData("a.b: 1\na.b.c: 2", 2, 1)]
	public void Read_ShouldRefuseAddingToACompleteKey(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0302", line, column);
	}

	/// <summary>A removed entry is no duplicate.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-GRAM-022")]
	[InlineData("a: 1\n/- a: 2", "{a: 1}")]
	public void Read_ShouldNotCountARemovedEntryAsADuplicate(string text, string expected)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertData(expected);
	}

	/// <summary>Only the first error is reported and no data is returned.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-GRAM-023")]
	[InlineData("a: 1abc\nb: \"x", 1, 4)]
	public void Read_ShouldStopAtTheFirstError(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0112", line, column);
	}

	/// <summary>A binary minus in a parenthesized expression has space on each side.</summary>
	/// <param name="text">The document.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-GRAM-024")]
	[InlineData("a: (x -1)", 7)]
	[InlineData("a: (x -y)", 7)]
	[InlineData("a: ([1]- 1)", 8)]
	[InlineData("a: ([1] -1)", 9)]
	public void Read_ShouldRefuseABinaryMinusWithoutSpace(string text, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text, () => new LodeReaderOptions { Profile = LodeProfile.Full });

		// Assert
		outcome.AssertError("GBLD0208", 1, column);
	}

	/// <summary>An encoding or lexical error inside a parenthesized expression is reported once, and alone.</summary>
	/// <param name="text">The document.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-GRAM-024")]
	[InlineData("a: (x - ^)", 9)]
	[InlineData("a: (x ^)", 7)]
	[InlineData("a: (^)", 5)]
	public void Read_ShouldReportALexicalErrorInAnExpressionOnce(string text, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text, () => new LodeReaderOptions { Profile = LodeProfile.Full });

		// Assert
		outcome.AssertError("GBLD0101", 1, column);
	}

	/// <summary>Until expressions are read, a construct of the full profile is not supported under that profile.</summary>
	/// <param name="text">The document.</param>
	[Theory]
	[Trait("Case", "TC-GRAM-024")]
	[InlineData("retries: (1 + 2)")]
	[InlineData("let a: 1")]
	[InlineData("import \"x\" as y")]
	[InlineData("type T: int")]
	[InlineData("a: t\"x\"")]
	[InlineData("...x")]
	[InlineData("port: other")]
	[InlineData("port: $.other")]
	public void Read_ShouldNotSupportAFullProfileConstructYet(string text)
	{
		// Arrange
		byte[] utf8 = Encoding.UTF8.GetBytes(text);

		// Act
		Exception? exception = Record.Exception(() => new Utf8LodeReader(utf8, new LodeReaderOptions { Profile = LodeProfile.Full }).ReadDocument());

		// Assert
		Assert.IsType<NotSupportedException>(exception);
	}

	/// <summary>Each construct of the full profile is reported at its first token.</summary>
	/// <param name="text">The document.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-GRAM-024")]
	[InlineData("retries: (1 + 2)", 1, 10)]
	[InlineData("let a: 1", 1, 1)]
	[InlineData("import \"x\" as y", 1, 1)]
	[InlineData("type T: int", 1, 1)]
	[InlineData("a: t\"x\"", 1, 4)]
	[InlineData("...x", 1, 1)]
	[InlineData("port: other", 1, 7)]
	[InlineData("port: $.other", 1, 7)]
	[InlineData("$", 1, 1)]
	public void Read_ShouldRefuseFullProfileConstructsInADataDocument(string text, int line, int column)
	{
		// Act
		LodeReadOutcome outcome = LodeInput.Read(text);

		// Assert
		outcome.AssertError("GBLD0301", line, column);
	}
}
