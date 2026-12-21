// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Pointer;

/// <summary>
/// Tests reading the value a JSON Pointer refers to.
/// </summary>
/// <remarks>
/// <para>
/// The document and the pointer table are the example of RFC 6901 section 5; the rules on tokens are those of section 4.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PointerResolveTests
{
	private const string EXAMPLE = """
		{"foo":["bar","baz"],"":0,"a/b":1,"c%d":2,"e^f":3,"g|h":4,"i\\j":5,"k\"l":6," ":7,"m~n":8}
		""";

	[Theory]
	[InlineData("", EXAMPLE)]
	[InlineData("/foo", """["bar","baz"]""")]
	[InlineData("/foo/0", "\"bar\"")]
	[InlineData("/foo/1", "\"baz\"")]
	[InlineData("/", "0")]
	[InlineData("/a~1b", "1")]
	[InlineData("/c%d", "2")]
	[InlineData("/e^f", "3")]
	[InlineData("/g|h", "4")]
	[InlineData("/i\\j", "5")]
	[InlineData("/k\"l", "6")]
	[InlineData("/ ", "7")]
	[InlineData("/m~0n", "8")]
	public void TryGet_WithTheExampleDocument_ShouldFindTheValue(string text, string expected)
	{
		JsonNode? document = JsonNode.Parse(EXAMPLE);

		bool found = JsonPointer.Parse(text).TryGet(document, out JsonNode? value);

		Assert.True(found);
		Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), value));
	}

	[Fact]
	public void TryGet_AndGet_ShouldReturnTheNodeOfTheDocument()
	{
		JsonObject document = new() { ["a"] = new JsonArray(new JsonObject()) };

		Assert.True(JsonPointer.Parse("/a/0").TryGet(document, out JsonNode? value));
		Assert.Same(document["a"]![0], value);
		Assert.Same(document["a"]![0], JsonPointer.Parse("/a/0").Get(document));
		Assert.Same(document, JsonPointer.Root.Get(document));
	}

	// A JSON null is a value: found, with a null node.
	[Theory]
	[InlineData("""{"a":null}""", "/a")]
	[InlineData("[null]", "/0")]
	public void TryGet_WithJsonNull_ShouldBeFound(string json, string text)
	{
		JsonPointer pointer = JsonPointer.Parse(text);

		Assert.True(pointer.TryGet(JsonNode.Parse(json), out JsonNode? value));
		Assert.Null(value);
		Assert.Null(pointer.Get(JsonNode.Parse(json)));
	}

	// Section 4: an index is "0" or digits without a leading zero; "-" is the element after the last one.
	[Theory]
	[InlineData("/list/2")]
	[InlineData("/list/-")]
	[InlineData("/list/01")]
	[InlineData("/list/00")]
	[InlineData("/list/+1")]
	[InlineData("/list/-1")]
	[InlineData("/list/1.0")]
	[InlineData("/list/1e0")]
	[InlineData("/list/ 1")]
	[InlineData("/list/1 ")]
	[InlineData("/list/a")]
	[InlineData("/list/")]
	[InlineData("/list/\u0661")] // An Arabic-Indic digit is not a digit of the index syntax.
	[InlineData("/list/99999999999999999999")]
	[InlineData("/missing")]
	[InlineData("/LIST")] // Section 4: names are compared code point by code point.
	[InlineData("/missing/deeper")]
	[InlineData("/number/0")]
	[InlineData("/text/length")]
	[InlineData("/flag/0")]
	[InlineData("/nothing/a")]
	public void TryGet_WithoutAMatch_ShouldReturnFalseAndGetShouldThrow(string text)
	{
		JsonNode? document = JsonNode.Parse("""{"list":[10,11],"number":5,"text":"ab","flag":true,"nothing":null}""");
		JsonPointer pointer = JsonPointer.Parse(text);

		Assert.False(pointer.TryGet(document, out JsonNode? value));
		Assert.Null(value);
		Assert.Throws<JsonPointerException>(() => pointer.Get(document));
	}

	[Theory]
	[InlineData("/0")]
	[InlineData("/01")]
	[InlineData("/-")]
	public void TryGet_WithAnIndexLikeNameOfAnObject_ShouldMatchTheName(string text)
	{
		JsonNode? document = JsonNode.Parse("""{"0":true,"01":true,"-":true}""");

		Assert.True(JsonPointer.Parse(text).TryGet(document, out JsonNode? value));
		Assert.True(value!.GetValue<bool>());
	}

	[Fact]
	public void TryGet_WithANullDocument_ShouldOnlyMatchTheRoot()
	{
		Assert.True(JsonPointer.Root.TryGet(null, out JsonNode? value));
		Assert.Null(value);
		Assert.Null(JsonPointer.Root.Get(null));
		Assert.False(JsonPointer.Parse("/a").TryGet(null, out _));
		Assert.Throws<JsonPointerException>(() => JsonPointer.Parse("/a").Get(null));
	}

	// Repository decision: an object that repeats a name has no single value for any of its members, and System.Text.Json
	// refuses to read it, so there is no match.
	[Fact]
	public void TryGet_ThroughAnObjectWithARepeatedName_ShouldNotMatch()
	{
		JsonNode? document = JsonNode.Parse("""{"o":{"a":1,"a":2}}""");
		JsonPointer pointer = JsonPointer.Parse("/o/a");

		Assert.False(pointer.TryGet(document, out _));
		Assert.Throws<JsonPointerException>(() => pointer.Get(document));
	}
}
