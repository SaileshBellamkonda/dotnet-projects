// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Lode.Testing;

namespace GoldBull.Lode.Canonical;

/// <summary>
/// Tests of the compact and sorted forms.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CompactWriterTests
{
	/// <summary>The compact form has no spaces and no line ending.</summary>
	/// <param name="input">The Lode document.</param>
	/// <param name="expected">The bytes written, as text.</param>
	[Theory]
	[Trait("Case", "TC-CANON-001")]
	[InlineData("name: \"api\"\nlisten { host: \"0.0.0.0\"; port: 8080 }\ntags: [\"a\", \"b\"]\nshape: @Circle({ r: 2.5 })\noff: @Off", "name:\"api\";listen:{host:\"0.0.0.0\";port:8080};tags:[\"a\",\"b\"];shape:@Circle({r:2.5});off:@Off")]
	public void TryWrite_ShouldWriteOneLineWithoutSpaces(string input, string expected)
	{
		// Arrange
		LodeNode document = LodeInput.Read(input).AssertRead();

		// Act
		string written = CanonicalOutput.Compact(document);

		// Assert
		Assert.Equal(expected, written);
	}

	/// <summary>A root that is no map stands alone, and empty values are short.</summary>
	/// <param name="input">The Lode document.</param>
	/// <param name="expected">The bytes written, as text.</param>
	[Theory]
	[Trait("Case", "TC-CANON-002")]
	[InlineData("{}", "{}")]
	[InlineData("[]", "[]")]
	[InlineData("a: {}", "a:{}")]
	[InlineData("42", "42")]
	[InlineData("@N(null)", "@N(null)")]
	public void TryWrite_ShouldWriteRootsAndEmptyValues(string input, string expected)
	{
		// Arrange
		LodeNode document = LodeInput.Read(input).AssertRead();

		// Act
		string written = CanonicalOutput.Compact(document);

		// Assert
		Assert.Equal(expected, written);
	}

	/// <summary>Scalars have the same text as in the pretty form.</summary>
	/// <param name="input">The Lode document.</param>
	/// <param name="expected">The bytes written, as text.</param>
	[Theory]
	[Trait("Case", "TC-CANON-003")]
	[InlineData("[null, true, 1h30min, 2026-12-12T09:30:00+02:00, @decimal(\"5\"), b\"\"]", "[null,true,1h30min,2026-12-12T09:30:00+02:00,@decimal(\"5\"),b\"\"]")]
	public void TryWrite_ShouldWriteCanonicalScalars(string input, string expected)
	{
		// Arrange
		LodeNode document = LodeInput.Read(input).AssertRead();

		// Act
		string written = CanonicalOutput.Compact(document);

		// Assert
		Assert.Equal(expected, written);
	}

	/// <summary>The sorted option orders the maps of the root, of lists and of payloads.</summary>
	/// <param name="input">The Lode document.</param>
	/// <param name="expected">The bytes written, as text.</param>
	[Theory]
	[Trait("Case", "TC-CANON-004")]
	[InlineData("b:{z:1;a:2};a:[{y:1;x:2}];c:@T({q:1;p:2})", "a:[{x:2;y:1}];b:{a:2;z:1};c:@T({p:2;q:1})")]
	public void TryWrite_ShouldSortTheEntriesOfEveryMap(string input, string expected)
	{
		// Arrange
		LodeNode document = LodeInput.Read(input).AssertRead();

		// Act
		string written = CanonicalOutput.Compact(document, sorted: true);

		// Assert
		Assert.Equal(expected, written);
	}

	/// <summary>Keys sort by code points, not by UTF-16 code units.</summary>
	/// <param name="input">The Lode document.</param>
	/// <param name="expected">The bytes written, as text.</param>
	[Theory]
	[Trait("Case", "TC-CANON-005")]
	[InlineData("\"�\": 1\n\"😀\": 2\na: 3\nB: 4\nab: 5", "B:4;a:3;ab:5;\"�\":1;\"😀\":2")]
	public void TryWrite_ShouldSortByCodePoint(string input, string expected)
	{
		// Arrange
		LodeNode document = LodeInput.Read(input).AssertRead();

		// Act
		string written = CanonicalOutput.Compact(document, sorted: true);

		// Assert
		Assert.Equal(expected, written);
	}

	/// <summary>Order, comments, spelling and layout do not show in the sorted form.</summary>
	/// <param name="first">A document.</param>
	/// <param name="second">An equal document.</param>
	[Theory]
	[Trait("Case", "TC-CANON-006")]
	[InlineData("// one\nb: @hex(\"0A\")\na: 90min", "a: 1h30min; b: b\"Cg==\"")]
	public void TryWrite_ShouldGiveEqualBytesForEqualValues(string first, string second)
	{
		// Act
		string one = CanonicalOutput.Compact(LodeInput.Read(first).AssertRead(), sorted: true);
		string other = CanonicalOutput.Compact(LodeInput.Read(second).AssertRead(), sorted: true);

		// Assert
		Assert.Equal(one, other);
	}

	/// <summary>Every kind reads back from the compact form and is written the same again.</summary>
	[Fact]
	[Trait("Case", "TC-CANON-007")]
	public void TryWrite_ShouldWriteTextThatReadsBackEqual()
	{
		// Arrange
		LodeNode document = LodeInput.Read("m: {all: " + DataModelTests.EVERY_KIND + "}\nl: [" + DataModelTests.EVERY_KIND + "]\nt: @T(" + DataModelTests.EVERY_KIND + ")").AssertRead();

		// Act
		string written = CanonicalOutput.Compact(document);
		LodeNode again = LodeInput.Read(written).AssertRead();

		// Assert
		Assert.Equal(LodeNotation.Of(document), LodeNotation.Of(again));
		Assert.Equal(written, CanonicalOutput.Compact(again));
	}

	/// <summary>The pretty form has the sorted option too.</summary>
	/// <param name="input">The Lode document.</param>
	/// <param name="expected">The bytes written, as text.</param>
	[Theory]
	[Trait("Case", "TC-CANON-008")]
	[InlineData("b:1;a:2", "a: 2\nb: 1\n")]
	public void TryWrite_ShouldSortThePrettyForm(string input, string expected)
	{
		// Arrange
		LodeNode document = LodeInput.Read(input).AssertRead();
		ArrayBufferWriter<byte> output = new();

		// Act
		bool written = LodeInput.Attempt(() => new LodeWriter(output, sorted: true).TryWrite(document, out _));

		// Assert
		Assert.True(written);
		Assert.Equal(expected, Encoding.UTF8.GetString(output.WrittenSpan));
	}

	/// <summary>The compact writer is bounded like the pretty one.</summary>
	/// <param name="shape">How the model is built.</param>
	/// <param name="code">The expected code.</param>
	[Theory]
	[Trait("Case", "TC-CANON-002")]
	[InlineData("shared lists", "GBLD0012")]
	[InlineData("deep lists", "GBLD0011")]
	public void TryWrite_ShouldRefuseAModelBeyondTheLimits(string shape, string code)
	{
		// Arrange
		LodeNode document = LodeInput.Attempt(() => ModelBeyondTheLimits(shape));
		ArrayBufferWriter<byte> output = new();
		LodeDiagnostic? diagnostic = null;

		// Act
		bool written = LodeInput.Attempt(() => new CompactWriter(output, sorted: true).TryWrite(document, out diagnostic));

		// Assert
		Assert.False(written);
		Assert.Equal(0, output.WrittenCount);
		Assert.Equal(code, diagnostic?.Code);
	}

	// A hundred nested lists, or a thousand references to one list of two thousand.
	private static LodeNode ModelBeyondTheLimits(string shape)
	{
		if (shape != "deep lists")
		{
			return new LodeList([.. Enumerable.Repeat(new LodeList([.. Enumerable.Repeat(new LodeList([]), 2000)]), 1000)]);
		}

		LodeNode node = new LodeList([]);
		for (int level = 0; level < 100; level++)
		{
			node = new LodeList([node]);
		}

		return node;
	}
}
