// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Testing;

namespace GoldBull.Lode.Interop;

/// <summary>
/// Tests of the conversion of JSON to Lode.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JsonToLodeTests
{
	/// <summary>Each JSON value has one kind; a string stays a string and a map keeps its order.</summary>
	/// <param name="json">The JSON text.</param>
	/// <param name="expected">The notation of the data.</param>
	[Theory]
	[Trait("Case", "TC-JSON-001")]
	[InlineData("{\"n\":null,\"b\":true,\"i\":8080,\"d\":19.90,\"e\":1.5E+3,\"s\":\"30s\",\"a\":[1,null],\"o\":{\"z\":1,\"a\":2}}", "{n: null, b: true, i: 8080, d: n:19.90, e: n:1.5e3, s: \"30s\", a: [1, null], o: {z: 1, a: 2}}")]
	public void Read_ShouldGiveTheKindOfEveryJsonValue(string json, string expected)
	{
		// Act
		LodeReadResult result = JsonInput.Read(json);

		// Assert
		Assert.Equal(expected, LodeNotation.Of(JsonInput.AssertData(result)));
	}

	/// <summary>A minus zero integer becomes zero and no digit is lost.</summary>
	/// <param name="json">The JSON text.</param>
	/// <param name="expected">The notation of the data.</param>
	[Theory]
	[Trait("Case", "TC-JSON-002")]
	[InlineData("[-0, 123456789012345678901234567890, 0.1000000000000000000000001]", "[0, 123456789012345678901234567890, n:0.1000000000000000000000001]")]
	public void Read_ShouldKeepEveryDigit(string json, string expected)
	{
		// Act
		LodeReadResult result = JsonInput.Read(json);

		// Assert
		Assert.Equal(expected, LodeNotation.Of(JsonInput.AssertData(result)));
	}

	/// <summary>Any value may be the root.</summary>
	/// <param name="json">The JSON text.</param>
	/// <param name="expected">The notation of the data.</param>
	[Theory]
	[Trait("Case", "TC-JSON-003")]
	[InlineData("\"\\ud83d\\ude00\"", "\"😀\"")]
	[InlineData(" [ ] ", "[]")]
	[InlineData("42", "42")]
	public void Read_ShouldReadAnyRootAndEscapedPairs(string json, string expected)
	{
		// Act
		LodeReadResult result = JsonInput.Read(json);

		// Assert
		Assert.Equal(expected, LodeNotation.Of(JsonInput.AssertData(result)));
	}

	/// <summary>Encoding problems have the codes of a Lode document.</summary>
	/// <param name="hex">The bytes in hexadecimal.</param>
	/// <param name="code">The expected code.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-JSON-004")]
	[InlineData("22FF22", "GBLD0001", 2)]
	[InlineData("EFBBBF7B7D", "GBLD0002", 1)]
	[InlineData("22EFBFBF22", "GBLD0003", 2)]
	public void Read_ShouldRefuseAnEncodingProblem(string hex, string code, int column)
	{
		// Act
		LodeReadResult result = JsonInput.Read(LodeInput.Bytes(hex));

		// Assert
		JsonInput.AssertError(result, code, 1, column);
	}

	/// <summary>An escape of an unpaired surrogate or a noncharacter is refused.</summary>
	/// <param name="json">The JSON text.</param>
	/// <param name="code">The expected code.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-JSON-005")]
	[InlineData("\"\\ud800\"", "GBLD0105", 2)]
	[InlineData("\"\\uffff\"", "GBLD0105", 2)]
	[InlineData("\"\\udc00\"", "GBLD0105", 2)]
	[InlineData("\"a\\ud800\\u0041\"", "GBLD0105", 3)]
	public void Read_ShouldRefuseAnEscapeWithoutAScalarValue(string json, string code, int column)
	{
		// Act
		LodeReadResult result = JsonInput.Read(json);

		// Assert
		JsonInput.AssertError(result, code, 1, column);
	}

	/// <summary>Names are compared after their escapes.</summary>
	/// <param name="json">The JSON text.</param>
	/// <param name="code">The expected code.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-JSON-006")]
	[InlineData("{\"a\":1,\"a\":2}", "GBLD0302", 8)]
	[InlineData("{\"a\":1,\"\\u0061\":2}", "GBLD0302", 8)]
	public void Read_ShouldRefuseADuplicateName(string json, string code, int column)
	{
		// Act
		LodeReadResult result = JsonInput.Read(json);

		// Assert
		JsonInput.AssertError(result, code, 1, column);
	}

	/// <summary>The position is the first character at which the input stops being JSON.</summary>
	/// <param name="json">The JSON text.</param>
	/// <param name="code">The expected code.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-JSON-007")]
	[InlineData("{a:1}", "GBLD0309", 2)]
	[InlineData("[1,]", "GBLD0309", 4)]
	[InlineData("01", "GBLD0309", 2)]
	[InlineData("NaN", "GBLD0309", 1)]
	[InlineData("'x'", "GBLD0309", 1)]
	[InlineData("{} {}", "GBLD0309", 4)]
	[InlineData("// c", "GBLD0309", 1)]
	[InlineData("", "GBLD0309", 1)]
	[InlineData("\"\t\"", "GBLD0309", 2)]
	[InlineData("nul!", "GBLD0309", 4)]
	[InlineData("1.", "GBLD0309", 3)]
	[InlineData("\"a", "GBLD0309", 3)]
	[InlineData("\"\\q\"", "GBLD0309", 3)]
	[InlineData("{\"a\" 1}", "GBLD0309", 6)]
	[InlineData("[1}", "GBLD0309", 3)]
	[InlineData("-x", "GBLD0309", 2)]
	[InlineData("1e+", "GBLD0309", 4)]
	public void Read_ShouldRefuseWhatIsNotJson(string json, string code, int column)
	{
		// Act
		LodeReadResult result = JsonInput.Read(json);

		// Assert
		JsonInput.AssertError(result, code, 1, column);
	}

	/// <summary>The limits of reading apply to JSON, with no stack overflow.</summary>
	/// <param name="shape">Which input is read.</param>
	/// <param name="code">The expected code.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	[Theory]
	[Trait("Case", "TC-JSON-008")]
	[InlineData("deep", "GBLD0011", 1, 65)]
	[InlineData("large", "GBLD0010", 0, 0)]
	[InlineData("many", "GBLD0012", 1, 6)]
	[InlineData("string", "GBLD0013", 1, 1)]
	[InlineData("name", "GBLD0014", 1, 2)]
	[InlineData("number", "GBLD0015", 1, 1)]
	public void Read_ShouldApplyTheLimits(string shape, string code, int line, int column)
	{
		// Arrange
		byte[] utf8 = Encoding.UTF8.GetBytes(Oversized(shape));
		LodeLimits? limits = shape is "deep" or "large" ? null : new LodeLimits { MaxNodes = 3, MaxStringBytes = 4, MaxKeyBytes = 4, MaxNumberChars = 4 };

		// Act
		LodeReadResult result = LodeInput.Attempt(() => JsonToLode.Read(utf8, limits));

		// Assert
		JsonInput.AssertError(result, code, line, column);
	}

	/// <summary>I-JSON comes back as equal JSON and the data survives the compact form.</summary>
	/// <param name="json">The JSON text.</param>
	[Theory]
	[Trait("Case", "TC-JSON-013")]
	[InlineData("{\"n\":null,\"b\":true,\"i\":8080,\"d\":19.90,\"e\":1.5E+3,\"s\":\"30s\",\"a\":[1,null],\"o\":{\"z\":1,\"a\":2}}")]
	[InlineData("[-0,123456789012345678901234567890,0.1000000000000000000000001]")]
	[InlineData("\"\\ud83d\\ude00\"")]
	[InlineData(" [ ] ")]
	[InlineData("42")]
	public void Read_ShouldSurviveARoundTrip(string json)
	{
		// Act
		LodeNode data = JsonInput.AssertData(JsonInput.Read(json));
		string written = CanonicalOutput.Json(data);
		LodeNode again = LodeInput.Read(CanonicalOutput.Compact(data)).AssertRead();

		// Assert
		Assert.True(JsonInput.SameValue(json, written), written);
		Assert.Equal(LodeNotation.Of(data), LodeNotation.Of(again));
	}

	// The JSON text that goes past the limit that the shape names.
	private static string Oversized(string shape) => shape switch
	{
		"deep" => new string('[', 1_000_000),
		"large" => new string(' ', 17 * 1024 * 1024) + "1",
		"many" => "[1,2,3]",
		"string" => "\"abcde\"",
		"name" => "{\"abcde\":1}",
		_ => "12345",
	};
}
