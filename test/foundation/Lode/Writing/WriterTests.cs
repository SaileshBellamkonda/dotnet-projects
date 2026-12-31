// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Lode.Testing;

namespace GoldBull.Lode.Writing;

/// <summary>
/// Tests of the pretty writer.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WriterTests
{
	/// <summary>One entry per line, nested by two spaces.</summary>
	/// <param name="input">The document to read and write.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-WRITE-001")]
	[Trait("Category", "Pending")]
	[InlineData("name:\"api\";listen:{host:\"0.0.0.0\";port:8080};tags:[\"a\",\"b\"]", "name: \"api\"\nlisten: {\n  host: \"0.0.0.0\"\n  port: 8080\n}\ntags: [\n  \"a\"\n  \"b\"\n]\n")]
	public void TryWrite_ShouldWriteEntriesAndNesting(string input, string expected)
	{
		// Arrange
		LodeNode document = LodeInput.Read(input).AssertRead();

		// Act
		string written = LodeOutput.Write(document);

		// Assert
		Assert.Equal(expected, written);
	}

	/// <summary>Empty values are short and a root that is no map stands alone.</summary>
	/// <param name="input">The document to read and write.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-WRITE-002")]
	[Trait("Category", "Pending")]
	[InlineData("a:{};b:[]", "a: {}\nb: []\n")]
	[InlineData("{}", "{}\n")]
	[InlineData("[1]", "[\n  1\n]\n")]
	[InlineData("42", "42\n")]
	public void TryWrite_ShouldWriteEmptyValuesAndRoots(string input, string expected)
	{
		// Arrange
		LodeNode document = LodeInput.Read(input).AssertRead();

		// Act
		string written = LodeOutput.Write(document);

		// Assert
		Assert.Equal(expected, written);
	}

	/// <summary>A payload stands in parentheses glued to the tag.</summary>
	/// <param name="input">The document to read and write.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-WRITE-003")]
	[Trait("Category", "Pending")]
	[InlineData("shape:@Circle({r:2.5});off:@Off;n:@N(null);l:@L([1])", "shape: @Circle({\n  r: 2.5\n})\noff: @Off\nn: @N(null)\nl: @L([\n  1\n])\n")]
	public void TryWrite_ShouldWriteTags(string input, string expected)
	{
		// Arrange
		LodeNode document = LodeInput.Read(input).AssertRead();

		// Act
		string written = LodeOutput.Write(document);

		// Assert
		Assert.Equal(expected, written);
	}

	/// <summary>Keys are bare only when they are identifiers.</summary>
	/// <param name="input">The document to read and write.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-WRITE-004")]
	[Trait("Category", "Pending")]
	[InlineData("true: 1\n\"a.b\": 2\n\"content type\": 3\n\"\": 4", "true: 1\n\"a.b\": 2\n\"content type\": 3\n\"\": 4\n")]
	public void TryWrite_ShouldQuoteKeysThatAreNoIdentifiers(string input, string expected)
	{
		// Arrange
		LodeNode document = LodeInput.Read(input).AssertRead();

		// Act
		string written = LodeOutput.Write(document);

		// Assert
		Assert.Equal(expected, written);
	}

	/// <summary>A value that has a literal is written as one.</summary>
	/// <param name="input">The document to read and write.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-WRITE-005")]
	[Trait("Category", "Pending")]
	[InlineData("[@duration(\"90min\"), @datetime(\"2026-12-12T09:30:00.500-00:00\"), @date(\"2026-12-12\"), @time(\"09:30:00.000\"), @decimal(\"1E+3\"), @decimal(\"1\"), @hex(\"0A\")]", "[\n  1h30min\n  2026-12-12T09:30:00.5Z\n  2026-12-12\n  09:30:00\n  1e3\n  @decimal(\"1\")\n  b\"Cg==\"\n]\n")]
	public void TryWrite_ShouldPreferALiteralToATag(string input, string expected)
	{
		// Arrange
		LodeNode document = LodeInput.Read(input).AssertRead();

		// Act
		string written = LodeOutput.Write(document);

		// Assert
		Assert.Equal(expected, written);
	}

	/// <summary>Non-finite floats, identifiers, addresses and URIs keep a tag.</summary>
	/// <param name="input">The document to read and write.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-WRITE-006")]
	[Trait("Category", "Pending")]
	[InlineData("[@f64(\"-inf\"), @uuid(\"6F1C2C4E-0A3B-4C55-9D52-1D1F0F6C9A11\"), @ip(\"2001:DB8:0:0:0:0:0:1\"), @uri(\"HTTP://a\")]", "[\n  @f64(\"-inf\")\n  @uuid(\"6f1c2c4e-0a3b-4c55-9d52-1d1f0f6c9a11\")\n  @ip(\"2001:db8::1\")\n  @uri(\"HTTP://a\")\n]\n")]
	public void TryWrite_ShouldWriteValuesWithoutALiteralAsTags(string input, string expected)
	{
		// Arrange
		LodeNode document = LodeInput.Read(input).AssertRead();

		// Act
		string written = LodeOutput.Write(document);

		// Assert
		Assert.Equal(expected, written);
	}

	/// <summary>Durations use the largest units.</summary>
	/// <param name="input">The document to read and write.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-WRITE-007")]
	[Trait("Category", "Pending")]
	[InlineData("[90min, 0s, 1500ms, -25h, 0.0001ms, 1.5ms]", "[\n  1h30min\n  0s\n  1s500ms\n  -1d1h\n  0.0001ms\n  1.5ms\n]\n")]
	public void TryWrite_ShouldWriteCanonicalDurations(string input, string expected)
	{
		// Arrange
		LodeNode document = LodeInput.Read(input).AssertRead();

		// Act
		string written = LodeOutput.Write(document);

		// Assert
		Assert.Equal(expected, written);
	}

	/// <summary>Integers are decimal and Numbers keep their digits.</summary>
	/// <param name="input">The document to read and write.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-WRITE-008")]
	[Trait("Category", "Pending")]
	[InlineData("[+5, -0, 0xFF, 1_000, 19.90, 1E+03, -0.0, 1e00]", "[\n  5\n  0\n  255\n  1000\n  19.90\n  1e3\n  -0.0\n  1e0\n]\n")]
	public void TryWrite_ShouldWriteCanonicalIntegersAndNumbers(string input, string expected)
	{
		// Arrange
		LodeNode document = LodeInput.Read(input).AssertRead();

		// Act
		string written = LodeOutput.Write(document);

		// Assert
		Assert.Equal(expected, written);
	}

	/// <summary>Only what has to be escaped is escaped.</summary>
	[Fact]
	[Trait("Case", "TC-WRITE-009")]
	[Trait("Category", "Pending")]
	public void TryWrite_ShouldEscapeStrings()
	{
		// Arrange
		LodeNode document = LodeInput.Attempt<LodeNode>(() => new LodeString("\"\\/\b\f\n\r\t\u0001\u007f\u202e\u00e9\U0001f600"));

		// Act
		string written = LodeOutput.Write(document);

		// Assert
		Assert.Equal("\"\\\"\\\\/\\b\\f\\n\\r\\t\\u0001\\u007f\\u202e\u00e9\U0001f600\"\n", written);
	}

	/// <summary>The pretty form has one spelling for each value.</summary>
	/// <param name="input">The document to read and write.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-WRITE-010")]
	[Trait("Category", "Pending")]
	[InlineData("%lode 1\n// c\na.b: r#\"x\"#\nk \"l\" { }", "a: {\n  b: \"x\"\n}\nk: {\n  l: {}\n}\n")]
	public void TryWrite_ShouldWriteNoCommentsShorthandsOrDirectives(string input, string expected)
	{
		// Arrange
		LodeNode document = LodeInput.Read(input).AssertRead();

		// Act
		string written = LodeOutput.Write(document);

		// Assert
		Assert.Equal(expected, written);
	}

	/// <summary>Entries are not sorted.</summary>
	/// <param name="input">The document to read and write.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-WRITE-011")]
	[Trait("Category", "Pending")]
	[InlineData("b: 1\na: 2", "b: 1\na: 2\n")]
	public void TryWrite_ShouldKeepTheOrderOfEntries(string input, string expected)
	{
		// Arrange
		LodeNode document = LodeInput.Read(input).AssertRead();

		// Act
		string written = LodeOutput.Write(document);

		// Assert
		Assert.Equal(expected, written);
	}

	/// <summary>Every kind survives a round trip in a map, a list and a tag payload.</summary>
	[Fact]
	[Trait("Case", "TC-WRITE-012")]
	[Trait("Category", "Pending")]
	public void TryWrite_ShouldWriteTextThatReadsBackEqual()
	{
		// Arrange
		LodeNode document = LodeInput.Read("m: {all: " + DataModelTests.EVERY_KIND + "}\nl: [" + DataModelTests.EVERY_KIND + "]\nt: @T(" + DataModelTests.EVERY_KIND + ")").AssertRead();

		// Act
		LodeNode again = LodeInput.Read(LodeOutput.Write(document)).AssertRead();

		// Assert
		Assert.Equal(LodeNotation.Of(document), LodeNotation.Of(again));
		Assert.True(document.Equals(again));
	}

	/// <summary>The writer works with any buffer writer.</summary>
	[Fact]
	[Trait("Case", "TC-WRITE-013")]
	[Trait("Category", "Pending")]
	public void TryWrite_ShouldWriteALargeStringThroughSmallSpans()
	{
		// Arrange
		string text = new('x', 100 * 1024);
		LodeNode document = LodeInput.Attempt<LodeNode>(() => new LodeString(text));
		SmallSpanBufferWriter output = new();

		// Act
		bool written = LodeInput.Attempt(() => new LodeWriter(output).TryWrite(document, out _));

		// Assert
		Assert.True(written);
		Assert.Equal("\"" + text + "\"\n", Encoding.UTF8.GetString(output.Written));
		Assert.Equal(LodeNotation.Of(document), LodeNotation.Of(LodeInput.Read(output.Written.ToArray()).AssertRead()));
	}

	/// <summary>A noncharacter or lone surrogate has no text, and nothing is written.</summary>
	/// <param name="place">Where the unwritable string stands.</param>
	/// <param name="codeUnit">The code unit that has no text.</param>
	[Theory]
	[Trait("Case", "TC-WRITE-014")]
	[Trait("Category", "Pending")]
	[InlineData("string", 0xFFFF)]
	[InlineData("key", 0xFFFF)]
	[InlineData("tag argument", 0xFFFF)]
	[InlineData("string", 0xFDD0)]
	[InlineData("key", 0xFDD0)]
	[InlineData("tag argument", 0xFDD0)]
	[InlineData("string", 0xD800)]
	[InlineData("key", 0xD800)]
	[InlineData("tag argument", 0xD800)]
	public void TryWrite_ShouldRefuseAStringThatHasNoText(string place, int codeUnit)
	{
		// Arrange
		string bad = ((char)codeUnit).ToString();
		LodeNode document = LodeInput.Attempt(() => Unwritable(place, bad));
		ArrayBufferWriter<byte> output = new();
		LodeDiagnostic? diagnostic = null;

		// Act
		bool written = LodeInput.Attempt(() => new LodeWriter(output).TryWrite(document, out diagnostic));

		// Assert
		Assert.False(written);
		Assert.Equal(0, output.WrittenCount);
		Assert.NotNull(diagnostic);
		Assert.Equal(("GBLD0310", 0, 0, -1), (diagnostic.Value.Code, diagnostic.Value.Line, diagnostic.Value.Column, diagnostic.Value.ByteOffset));
	}

	private static LodeMap Unwritable(string place, string bad)
	{
		KeyValuePair<string, LodeNode> valid = new("a", new LodeInteger(1));
		KeyValuePair<string, LodeNode> invalid = place switch
		{
			"key" => new(bad, new LodeInteger(2)),
			"string" => new("b", new LodeString(bad)),
			_ => new("b", new LodeTagged("T", new LodeString(bad))),
		};
		return new LodeMap([valid, invalid]);
	}
}
