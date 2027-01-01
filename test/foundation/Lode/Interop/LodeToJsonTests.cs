// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text.Json;

using GoldBull.Lode.Testing;

namespace GoldBull.Lode.Interop;

/// <summary>
/// Tests of the conversion of Lode to JSON.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LodeToJsonTests
{
	/// <summary>Lode kinds become JSON values.</summary>
	/// <param name="input">The Lode document.</param>
	/// <param name="expected">The exact JSON.</param>
	[Theory]
	[Trait("Case", "TC-JSON-009")]
	[InlineData("[null, true, 12, 19.90, \"s\", b\"Cg==\", [], {}]", "[null,true,12,19.90,\"s\",\"Cg==\",[],{}]")]
	public void TryWrite_ShouldWriteJsonWithoutSpaces(string input, string expected)
	{
		// Arrange
		LodeNode document = LodeInput.Read(input).AssertRead();

		// Act
		string written = CanonicalOutput.Json(document);

		// Assert
		Assert.Equal(expected, written);
	}

	/// <summary>Typed values become strings.</summary>
	/// <param name="input">The Lode document.</param>
	/// <param name="expected">The exact JSON.</param>
	[Theory]
	[Trait("Case", "TC-JSON-010")]
	[InlineData("[2026-12-12T09:30:00+02:00, 2026-12-12T09:30:00.500Z, 2026-12-12, 09:30:00, 09:30:00.500, 1d2h3min4s, 1h30min, 500ms, -1s, @uuid(\"6F1C2C4E-0A3B-4C55-9D52-1D1F0F6C9A11\"), @ip(\"2001:DB8::1\"), @uri(\"a/b\"), @f64(\"nan\"), @f64(\"inf\"), @f64(\"-inf\")]", "[\"2026-12-12T09:30:00+02:00\",\"2026-12-12T09:30:00.5+00:00\",\"2026-12-12\",\"09:30:00\",\"09:30:00.5\",\"1.02:03:04\",\"01:30:00\",\"00:00:00.5000000\",\"-00:00:01\",\"6f1c2c4e-0a3b-4c55-9d52-1d1f0f6c9a11\",\"2001:db8::1\",\"a/b\",\"NaN\",\"Infinity\",\"-Infinity\"]")]
	public void TryWrite_ShouldWriteTypedValuesAsStrings(string input, string expected)
	{
		// Arrange
		LodeNode document = LodeInput.Read(input).AssertRead();

		// Act
		string written = CanonicalOutput.Json(document);

		// Assert
		Assert.Equal(expected, written);
	}

	/// <summary>A JSON parser reads the strings back to the same code points.</summary>
	[Fact]
	[Trait("Case", "TC-JSON-011")]
	public void TryWrite_ShouldEscapeStringsAndNames()
	{
		// Arrange
		const string text = "\"\\\u0001\n\u2028\U0001F600";
		LodeNode document = LodeInput.Attempt<LodeNode>(() => new LodeMap([new(text, new LodeString(text))]));

		// Act
		string written = CanonicalOutput.Json(document);

		// Assert
		using JsonDocument json = JsonDocument.Parse(written);
		JsonProperty member = Assert.Single(json.RootElement.EnumerateObject());
		Assert.Equal((text, text), (member.Name, member.Value.GetString()));
	}

	/// <summary>A tag has no JSON form and nothing is written.</summary>
	/// <param name="input">The Lode document.</param>
	/// <param name="line">The line of the tag.</param>
	/// <param name="column">The column of the tag.</param>
	[Theory]
	[Trait("Case", "TC-JSON-012")]
	[InlineData("a: @Circle({r: 1})", 1, 4)]
	[InlineData("@Off", 1, 1)]
	[InlineData("a: 1\nb: [@Off]", 2, 5)]
	public void Convert_ShouldRefuseATaggedValue(string input, int line, int column)
	{
		// Arrange
		byte[] lode = Encoding.UTF8.GetBytes(input);
		ArrayBufferWriter<byte> output = new();

		// Act
		IReadOnlyList<LodeDiagnostic> diagnostics = LodeInput.Attempt(() => LodeToJson.Convert(lode, output));

		// Assert
		LodeDiagnostic diagnostic = Assert.Single(diagnostics);
		Assert.Equal(("GBLD0308", line, column), (diagnostic.Code, diagnostic.Line, diagnostic.Column));
		Assert.Equal(0, output.WrittenCount);
	}

	/// <summary>A value that a program holds has no position.</summary>
	/// <param name="input">The Lode document that gives the value.</param>
	[Theory]
	[Trait("Case", "TC-JSON-012")]
	[InlineData("@Off")]
	public void TryWrite_ShouldRefuseATaggedValueOfAProgram(string input)
	{
		// Arrange
		LodeNode document = LodeInput.Read(input).AssertRead();
		ArrayBufferWriter<byte> output = new();
		LodeDiagnostic? diagnostic = null;

		// Act
		bool written = LodeInput.Attempt(() => LodeToJson.TryWrite(document, output, out diagnostic));

		// Assert
		Assert.False(written);
		Assert.Equal(("GBLD0308", 0, 0), (diagnostic?.Code, diagnostic?.Line, diagnostic?.Column));
		Assert.Equal(0, output.WrittenCount);
	}

	/// <summary>Only data is written.</summary>
	/// <param name="input">The Lode document.</param>
	/// <param name="expected">The exact JSON.</param>
	[Theory]
	[Trait("Case", "TC-JSON-014")]
	[InlineData("%lode 1\n// c\na: 1", "{\"a\":1}")]
	public void Convert_ShouldLeaveOutCommentsAndDirectives(string input, string expected)
	{
		// Arrange
		byte[] lode = Encoding.UTF8.GetBytes(input);
		ArrayBufferWriter<byte> output = new();

		// Act
		IReadOnlyList<LodeDiagnostic> diagnostics = LodeInput.Attempt(() => LodeToJson.Convert(lode, output));

		// Assert
		Assert.Empty(diagnostics);
		Assert.Equal(expected, Encoding.UTF8.GetString(output.WrittenSpan));
	}

	/// <summary>A document with a construct of the full profile is not converted, since nothing evaluates it.</summary>
	/// <param name="input">The Lode document.</param>
	[Theory]
	[Trait("Case", "TC-JSON-014")]
	[InlineData("a: (1 + 2)")]
	public void Convert_ShouldRefuseAFullProfileConstruct(string input)
	{
		// Arrange
		byte[] lode = Encoding.UTF8.GetBytes(input);
		ArrayBufferWriter<byte> output = new();

		// Act
		IReadOnlyList<LodeDiagnostic> diagnostics = LodeInput.Attempt(
			() => LodeToJson.Convert(lode, output, new LodeReaderOptions { Profile = LodeProfile.Full }));

		// Assert
		Assert.Equal("GBLD0301", Assert.Single(diagnostics).Code);
		Assert.Equal(0, output.WrittenCount);
	}

	/// <summary>A Number without a fraction comes back as an Integer and the typed values as strings.</summary>
	/// <param name="input">The Lode document.</param>
	/// <param name="expected">The notation of the data read back.</param>
	[Theory]
	[Trait("Case", "TC-JSON-015")]
	[InlineData("[@decimal(\"1\"), @f64(\"nan\"), b\"Cg==\", 1h]", "[1, \"NaN\", \"Cg==\", \"01:00:00\"]")]
	public void Read_ShouldNotRestoreKindsThatJsonDoesNotKeep(string input, string expected)
	{
		// Arrange
		LodeNode document = LodeInput.Read(input).AssertRead();

		// Act
		LodeNode again = JsonInput.AssertData(JsonInput.Read(CanonicalOutput.Json(document)));

		// Assert
		Assert.Equal(expected, LodeNotation.Of(again));
	}
}
