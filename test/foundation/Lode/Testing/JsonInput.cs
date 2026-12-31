// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Nodes;

namespace GoldBull.Lode.Testing;

/// <summary>
/// Reads JSON for the tests and compares it by value.
/// </summary>
internal static class JsonInput
{
	/// <summary>Converts JSON given as text.</summary>
	/// <param name="json">The JSON text.</param>
	/// <returns>What the conversion returned.</returns>
	public static LodeReadResult Read(string json)
		=> Read(Encoding.UTF8.GetBytes(json));

	/// <summary>Converts JSON given as bytes.</summary>
	/// <param name="utf8">The bytes.</param>
	/// <returns>What the conversion returned.</returns>
	public static LodeReadResult Read(byte[] utf8)
		=> LodeInput.Attempt(() => JsonToLode.Read(utf8));

	/// <summary>Asserts a conversion without diagnostics and returns its data.</summary>
	/// <param name="result">The result.</param>
	/// <returns>The data.</returns>
	public static LodeNode AssertData(LodeReadResult result)
	{
		Assert.Empty(result.Diagnostics);
		return Assert.IsType<LodeNode>(result.Document, exactMatch: false);
	}

	/// <summary>Asserts a failed conversion with exactly one diagnostic.</summary>
	/// <param name="result">The result.</param>
	/// <param name="code">The expected code.</param>
	/// <param name="line">The expected line.</param>
	/// <param name="column">The expected column.</param>
	public static void AssertError(LodeReadResult result, string code, int line, int column)
	{
		Assert.Null(result.Document);
		LodeDiagnostic diagnostic = Assert.Single(result.Diagnostics);
		Assert.Equal((code, line, column), (diagnostic.Code, diagnostic.Line, diagnostic.Column));
	}

	/// <summary>Says whether two JSON texts hold the same value.</summary>
	/// <param name="first">A JSON text.</param>
	/// <param name="second">Another JSON text.</param>
	/// <returns><see langword="true"/> for equal values.</returns>
	public static bool SameValue(string first, string second)
		=> JsonNode.DeepEquals(JsonNode.Parse(first, documentOptions: new JsonDocumentOptions()), JsonNode.Parse(second));
}
