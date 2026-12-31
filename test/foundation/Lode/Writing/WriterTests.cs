// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Numerics;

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

	/// <summary>An IPv6 address is written as RFC 5952 recommends; only an embedded IPv4 address is dotted.</summary>
	/// <param name="address">The address as it may be written.</param>
	/// <param name="expected">The canonical address.</param>
	[Theory]
	[Trait("Case", "TC-WRITE-006")]
	[InlineData("2001:0DB8:0000:0000:0000:0000:0000:ABCD", "2001:db8::abcd")]
	[InlineData("2001:db8:0:1:1:1:1:1", "2001:db8:0:1:1:1:1:1")]
	[InlineData("2001:0:0:1:0:0:0:1", "2001:0:0:1::1")]
	[InlineData("2001:db8:0:0:1:0:0:1", "2001:db8::1:0:0:1")]
	[InlineData("0:0:0:0:0:0:0:0", "::")]
	[InlineData("0:0:0:0:0:0:0:1", "::1")]
	[InlineData("fe80:0:0:0:0:0:0:0", "fe80::")]
	[InlineData("::ffff:a00:1", "::ffff:10.0.0.1")]
	[InlineData("64:ff9b::a00:1", "64:ff9b::a00:1")]
	[InlineData("::a00:1", "::a00:1")]
	[InlineData("fe80::5efe:a00:1", "fe80::5efe:a00:1")]
	[InlineData("::ffff:0:a00:1", "::ffff:0:10.0.0.1")]
	[InlineData("fe80::5efe:0:0", "fe80::5efe:0:0")]
	[InlineData("2001:db8:1:1:0:5efe:0:0", "2001:db8:1:1:0:5efe::")]
	public void TryWrite_ShouldWriteAnAddressAsRfc5952Does(string address, string expected)
	{
		// Arrange
		LodeNode document = LodeInput.Read("@ip(\"" + address + "\")").AssertRead();

		// Act
		string written = LodeOutput.Write(document);

		// Assert
		Assert.Equal("@ip(\"" + expected + "\")\n", written);
	}

	/// <summary>Durations use the largest units.</summary>
	/// <param name="input">The document to read and write.</param>
	/// <param name="expected">The notation of the data, or the expected text.</param>
	[Theory]
	[Trait("Case", "TC-WRITE-007")]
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
		Assert.Equal("string cannot be written: U+" + codeUnit.ToString("X4", CultureInfo.InvariantCulture), diagnostic.Value.Message);
	}

	/// <summary>A value that a reader with the same limits would refuse is not written, however small the model is.</summary>
	/// <param name="shape">How the model is built.</param>
	/// <param name="code">The expected code.</param>
	[Theory]
	[Trait("Case", "TC-WRITE-014")]
	[InlineData("deep lists", "GBLD0011")]
	[InlineData("deep tags", "GBLD0011")]
	[InlineData("shared lists", "GBLD0012")]
	[InlineData("shared strings", "GBLD0010")]
	[InlineData("long string", "GBLD0013")]
	[InlineData("long bytes", "GBLD0013")]
	[InlineData("long key", "GBLD0014")]
	[InlineData("long tag name", "GBLD0014")]
	[InlineData("long integer", "GBLD0015")]
	[InlineData("long number", "GBLD0015")]
	public void TryWrite_ShouldRefuseAModelThatIsBeyondTheLimits(string shape, string code)
	{
		// Arrange
		LodeNode document = LodeInput.Attempt(() => Oversized(shape));
		ArrayBufferWriter<byte> output = new();
		LodeDiagnostic? diagnostic = null;

		// Act
		bool written = LodeInput.Attempt(() => new LodeWriter(output).TryWrite(document, out diagnostic));

		// Assert
		Assert.False(written);
		Assert.Equal(0, output.WrittenCount);
		Assert.Equal(code, diagnostic?.Code);
	}

	/// <summary>The text is not made past the size of a document, however large the value would be escaped.</summary>
	/// <param name="shape">The kind of the large value.</param>
	[Theory]
	[Trait("Case", "TC-WRITE-014")]
	[InlineData("string")]
	[InlineData("key")]
	[InlineData("bytes")]
	public void TryWrite_ShouldStopAtTheDocumentLimitWithoutMakingTheText(string shape)
	{
		// Arrange
		LodeNode document = LodeInput.Attempt(() => Large(shape));
		LodeLimits limits = new() { MaxDocumentBytes = 1000, MaxKeyBytes = 1 << 20 };
		ArrayBufferWriter<byte> output = new();
		LodeDiagnostic? diagnostic = null;
		long allocated = 0;

		// Act
		bool written = LodeInput.Attempt(() =>
		{
			long before = GC.GetAllocatedBytesForCurrentThread();
			bool result = new LodeWriter(output, limits).TryWrite(document, out diagnostic);
			allocated = GC.GetAllocatedBytesForCurrentThread() - before;
			return result;
		});

		// Assert
		Assert.False(written);
		Assert.Equal("GBLD0010", diagnostic?.Code);
		Assert.InRange(allocated, 0, (64 * 1024) - 1);
	}

	/// <summary>A program may raise a limit; no depth of the model then overflows the stack.</summary>
	[Fact]
	[Trait("Case", "TC-WRITE-013")]
	public void TryWrite_ShouldWriteADeepModelWithRaisedLimits()
	{
		// Arrange
		LodeNode document = Nested(3000, inner => new LodeTagged("T", new LodeList([inner])));
		LodeLimits limits = new() { MaxDepth = int.MaxValue, MaxDocumentBytes = int.MaxValue };
		ArrayBufferWriter<byte> output = new();
		bool written = false;
		Thread thread = new(() => written = new LodeWriter(output, limits).TryWrite(document, out _), 128 * 1024);

		// Act
		thread.Start();
		thread.Join();

		// Assert
		Assert.True(written);
		Assert.True(document.Equals(LodeInput.Read(output.WrittenSpan.ToArray(), () => new LodeReaderOptions { Limits = limits }).AssertRead()));
	}

	/// <summary>A model at the limits is written and read back.</summary>
	[Fact]
	[Trait("Case", "TC-WRITE-013")]
	public void TryWrite_ShouldWriteAModelAtTheDepthLimit()
	{
		// Arrange
		LodeNode document = Nested(64, inner => new LodeList([inner]));

		// Act
		LodeNode again = LodeInput.Read(LodeOutput.Write(document)).AssertRead();

		// Assert
		Assert.True(document.Equals(again));
	}

	// Wraps an empty list until the model has the given number of levels of lists or tagged lists.
	private static LodeNode Nested(int levels, Func<LodeNode, LodeNode> wrap)
	{
		LodeNode node = new LodeList([]);
		for (int level = 1; level < levels; level++)
		{
			node = wrap(node);
		}

		return node;
	}

	private static LodeNode Oversized(string shape)
		=> shape switch
		{
			"deep lists" => Nested(100_000, inner => new LodeList([inner])),
			"deep tags" => Nested(100_000, inner => new LodeTagged("T", inner)),
			"shared lists" => new LodeList([.. Enumerable.Repeat(new LodeList([.. Enumerable.Repeat(new LodeList([]), 2000)]), 1000)]),
			"shared strings" => new LodeList([.. Enumerable.Repeat(new LodeString(new string('x', 1 << 20)), 20)]),
			"long string" => new LodeString(new string('x', (4 << 20) + 1)),
			"long bytes" => new LodeBytes(new byte[(4 << 20) + 1]),
			"long key" => new LodeMap([new(new string('k', 1025), new LodeNull())]),
			"long tag name" => new LodeTagged(new string('t', 1025), null),
			"long integer" => new LodeInteger(BigInteger.One << 100_000),
			_ => new LodeNumber(new string('1', 2000) + ".5"),
		};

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

	// A value of one MiB that is written longer than it is.
	private static LodeNode Large(string shape) => shape switch
	{
		"string" => new LodeString(new string('\u0001', 1 << 20)),
		"key" => new LodeMap([new(new string('\u0001', 1 << 20), new LodeNull())]),
		_ => new LodeBytes(new byte[1 << 20]),
	};
}
