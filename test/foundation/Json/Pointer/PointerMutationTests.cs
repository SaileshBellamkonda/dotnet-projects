// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.Pointer.Internal;

namespace GoldBull.Json.Pointer;

/// <summary>
/// Tests changing a document through a JSON Pointer.
/// </summary>
/// <remarks>
/// <para>
/// What <c>TrySet</c> and <c>TryRemove</c> do is a decision of this repository. The insert primitive follows the
/// <c>add</c> operation of RFC 6902 section 4.1.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PointerMutationTests
{
	private const string DOCUMENT = """{"a":1,"list":[10,11],"o":{},"nothing":null}""";

	[Theory]
	[InlineData("/a", """{"a":true,"list":[10,11],"o":{},"nothing":null}""")]
	[InlineData("/b", """{"a":1,"list":[10,11],"o":{},"nothing":null,"b":true}""")]
	[InlineData("/o/b", """{"a":1,"list":[10,11],"o":{"b":true},"nothing":null}""")]
	[InlineData("/nothing", """{"a":1,"list":[10,11],"o":{},"nothing":true}""")]
	[InlineData("/list/0", """{"a":1,"list":[true,11],"o":{},"nothing":null}""")]
	[InlineData("/list/1", """{"a":1,"list":[10,true],"o":{},"nothing":null}""")]
	[InlineData("/list/2", """{"a":1,"list":[10,11,true],"o":{},"nothing":null}""")]
	[InlineData("/list/-", """{"a":1,"list":[10,11,true],"o":{},"nothing":null}""")]
	[InlineData("/o/-", """{"a":1,"list":[10,11],"o":{"-":true},"nothing":null}""")]
	public void TrySet_WithAnExistingParent_ShouldChangeTheDocumentInPlace(string text, string expected)
	{
		JsonNode document = JsonNode.Parse(DOCUMENT)!;

		Assert.True(JsonPointer.Parse(text).TrySet(document, JsonValue.Create(true)));
		Assert.Equal(expected, document.ToJsonString());
	}

	[Fact]
	public void TrySet_WithNull_ShouldSetAJsonNull()
	{
		JsonNode document = JsonNode.Parse("[1]")!;

		Assert.True(JsonPointer.Parse("/0").TrySet(document, null));
		Assert.True(JsonPointer.Parse("/-").TrySet(document, null));
		Assert.Equal("[null,null]", document.ToJsonString());
	}

	[Theory]
	[InlineData("")]
	[InlineData("/x/y")]
	[InlineData("/a/b")]
	[InlineData("/nothing/b")]
	[InlineData("/list/3")]
	[InlineData("/list/01")]
	[InlineData("/list/+1")]
	[InlineData("/list/x")]
	[InlineData("/list/")]
	[InlineData("/list/2/a")]
	[InlineData("/list/-/a")]
	public void TrySet_WithoutAPlaceForTheValue_ShouldReturnFalseAndChangeNothing(string text)
	{
		JsonNode document = JsonNode.Parse(DOCUMENT)!;

		Assert.False(JsonPointer.Parse(text).TrySet(document, JsonValue.Create(true)));
		Assert.Equal(DOCUMENT, document.ToJsonString());
	}

	[Fact]
	public void TrySet_WithAScalarDocument_ShouldReturnFalse()
		=> Assert.False(JsonPointer.Parse("/a").TrySet(JsonValue.Create(1), JsonValue.Create(true)));

	// System.Text.Json lets a node have one parent only, so a node that has one is copied.
	[Fact]
	public void TrySet_WithTheSameValueTwice_ShouldCopyIt()
	{
		JsonObject document = [];
		JsonObject value = new() { ["n"] = 1 };

		Assert.True(JsonPointer.Parse("/first").TrySet(document, value));
		Assert.True(JsonPointer.Parse("/second").TrySet(document, value));
		Assert.True(JsonPointer.Parse("/second").TrySet(document, value));

		Assert.Same(value, document["first"]);
		Assert.NotSame(value, document["second"]);
		Assert.Equal("""{"first":{"n":1},"second":{"n":1}}""", document.ToJsonString());
	}

	[Fact]
	public void TrySet_WithANodeOfAnotherTree_ShouldLeaveThatTreeAlone()
	{
		JsonArray other = [new JsonObject()];
		JsonObject document = [];

		Assert.True(JsonPointer.Parse("/a").TrySet(document, other[0]));

		Assert.Same(other, other[0]!.Parent);
		Assert.Equal("""{"a":{}}""", document.ToJsonString());
	}

	// A node cannot be put inside itself, so what contains the target is copied too.
	[Fact]
	public void TrySet_WithAValueThatContainsTheTarget_ShouldCopyIt()
	{
		JsonObject document = new() { ["a"] = new JsonObject() };

		Assert.True(JsonPointer.Parse("/a/self").TrySet(document, document));
		Assert.Equal("""{"a":{"self":{"a":{}}}}""", document.ToJsonString());

		JsonObject outer = new() { ["inner"] = new JsonObject() };

		Assert.True(JsonPointer.Parse("/up").TrySet(outer["inner"]!, outer));
		Assert.Equal("""{"inner":{"up":{"inner":{}}}}""", outer.ToJsonString());
	}

	[Fact]
	public void TrySet_WithACaseInsensitiveValueThatHasAParent_ShouldKeepTheOption()
	{
		JsonObject value = new(new JsonNodeOptions { PropertyNameCaseInsensitive = true }) { ["name"] = new JsonArray(1, null) };
		JsonArray holder = [(JsonNode)value];
		JsonObject document = [];

		Assert.True(JsonPointer.Parse("/copy").TrySet(document, holder[0]));

		JsonObject copy = document["copy"]!.AsObject();
		Assert.NotSame(value, copy);
		Assert.True(copy.ContainsKey("NAME"));
		Assert.Equal("""{"copy":{"name":[1,null]}}""", document.ToJsonString());
	}

	[Fact]
	public void TrySet_WithAParentedValueThatRepeatsAName_ShouldCopyItAsItIs()
	{
		JsonNode source = JsonNode.Parse("""{"v":{"o":{"a":1,"a":2},"n":3}}""")!;
		JsonObject document = [];

		Assert.True(JsonPointer.Parse("/copy").TrySet(document, source["v"]));

		Assert.Equal("""{"copy":{"o":{"a":1,"a":2},"n":3}}""", document.ToJsonString());
	}

	// RFC 6901 section 4: names are compared code point by code point, whatever the object was built with. It cannot hold
	// "name" and "NAME" at once, so nothing is written under the second.
	[Fact]
	public void Members_OfACaseInsensitiveObject_ShouldOnlyMatchTheExactName()
	{
		JsonObject document = new(new JsonNodeOptions { PropertyNameCaseInsensitive = true }) { ["name"] = new JsonObject { ["x"] = 1 } };
		const string UNCHANGED = """{"name":{"x":1}}""";

		foreach (string text in new[] { "/NAME", "/Name/x" })
		{
			JsonPointer pointer = JsonPointer.Parse(text);
			Assert.False(pointer.TryGet(document, out JsonNode? value));
			Assert.Null(value);
			Assert.Throws<JsonPointerException>(() => pointer.Get(document));
			Assert.False(pointer.TryRemove(document));
		}

		Assert.False(PointerResolver.TryGetParent(document, JsonPointer.Parse("/NAME/x"), out _));
		Assert.False(JsonPointer.Parse("/NAME").TrySet(document, JsonValue.Create(true)));
		Assert.False(PointerResolver.TryInsert(document, JsonPointer.Parse("/NAME"), JsonValue.Create(true)));
		Assert.False(JsonPointer.Parse("/NAME/x").TrySet(document, JsonValue.Create(true)));
		Assert.Equal(UNCHANGED, document.ToJsonString());
	}

	[Fact]
	public void Members_OfACaseInsensitiveObject_ShouldWorkWithTheExactName()
	{
		JsonObject document = new(new JsonNodeOptions { PropertyNameCaseInsensitive = true }) { ["name"] = 1 };
		JsonPointer pointer = JsonPointer.Parse("/name");

		Assert.Equal(1, pointer.Get(document)!.GetValue<int>());
		Assert.True(pointer.TrySet(document, JsonValue.Create(2)));
		Assert.True(PointerResolver.TryInsert(document, pointer, JsonValue.Create(3)));
		Assert.True(JsonPointer.Parse("/other").TrySet(document, JsonValue.Create(4)));
		Assert.Equal("""{"name":3,"other":4}""", document.ToJsonString());
		Assert.True(pointer.TryRemove(document));
		Assert.Equal("""{"other":4}""", document.ToJsonString());
	}

	[Theory]
	[InlineData("/a", """{"list":[10,11],"o":{},"nothing":null}""")]
	[InlineData("/nothing", """{"a":1,"list":[10,11],"o":{}}""")]
	[InlineData("/list/0", """{"a":1,"list":[11],"o":{},"nothing":null}""")]
	[InlineData("/list/1", """{"a":1,"list":[10],"o":{},"nothing":null}""")]
	public void TryRemove_WithAnExistingValue_ShouldRemoveIt(string text, string expected)
	{
		JsonNode document = JsonNode.Parse(DOCUMENT)!;

		Assert.True(JsonPointer.Parse(text).TryRemove(document));
		Assert.Equal(expected, document.ToJsonString());
	}

	[Theory]
	[InlineData("")]
	[InlineData("/missing")]
	[InlineData("/x/y")]
	[InlineData("/a/b")]
	[InlineData("/nothing/b")]
	[InlineData("/list/2")]
	[InlineData("/list/-")]
	[InlineData("/list/00")]
	[InlineData("/list/-1")]
	public void TryRemove_WithNothingThere_ShouldReturnFalseAndChangeNothing(string text)
	{
		JsonNode document = JsonNode.Parse(DOCUMENT)!;

		Assert.False(JsonPointer.Parse(text).TryRemove(document));
		Assert.Equal(DOCUMENT, document.ToJsonString());
	}

	// Repository decision: an object that repeats a name cannot be read, so it is not changed either.
	[Fact]
	public void Mutation_OfAnObjectWithARepeatedName_ShouldReturnFalse()
	{
		JsonNode document = JsonNode.Parse("""{"a":1,"a":2}""")!;
		JsonPointer pointer = JsonPointer.Parse("/a");

		Assert.False(pointer.TrySet(document, JsonValue.Create(true)));
		Assert.False(pointer.TryRemove(document));
		Assert.False(PointerResolver.TryInsert(document, pointer, JsonValue.Create(true)));
	}

	[Fact]
	public void TrySetAndTryRemove_WithANullDocument_ShouldThrow()
	{
		Assert.Throws<ArgumentNullException>(() => JsonPointer.Parse("/a").TrySet(null!, null));
		Assert.Throws<ArgumentNullException>(() => JsonPointer.Parse("/a").TryRemove(null!));
	}

	[Theory]
	[InlineData("/list/0", """{"a":1,"list":[true,10,11],"o":{},"nothing":null}""")]
	[InlineData("/list/1", """{"a":1,"list":[10,true,11],"o":{},"nothing":null}""")]
	[InlineData("/list/2", """{"a":1,"list":[10,11,true],"o":{},"nothing":null}""")]
	[InlineData("/list/-", """{"a":1,"list":[10,11,true],"o":{},"nothing":null}""")]
	[InlineData("/a", """{"a":true,"list":[10,11],"o":{},"nothing":null}""")]
	[InlineData("/o/b", """{"a":1,"list":[10,11],"o":{"b":true},"nothing":null}""")]
	public void TryInsert_WithAnExistingParent_ShouldAddAsJsonPatchDoes(string text, string expected)
	{
		JsonNode document = JsonNode.Parse(DOCUMENT)!;

		Assert.True(PointerResolver.TryInsert(document, JsonPointer.Parse(text), JsonValue.Create(true)));
		Assert.Equal(expected, document.ToJsonString());
	}

	[Theory]
	[InlineData("")]
	[InlineData("/x/y")]
	[InlineData("/a/b")]
	[InlineData("/list/3")]
	[InlineData("/list/01")]
	public void TryInsert_WithoutAPlaceForTheValue_ShouldReturnFalseAndChangeNothing(string text)
	{
		JsonNode document = JsonNode.Parse(DOCUMENT)!;

		Assert.False(PointerResolver.TryInsert(document, JsonPointer.Parse(text), JsonValue.Create(true)));
		Assert.Equal(DOCUMENT, document.ToJsonString());
	}

	[Fact]
	public void TryInsert_WithAValueThatHasAParent_ShouldCopyIt()
	{
		JsonArray document = [new JsonObject()];

		Assert.True(PointerResolver.TryInsert(document, JsonPointer.Parse("/0"), document[0]));
		Assert.True(PointerResolver.TryInsert(document, JsonPointer.Parse("/-"), document));
		Assert.Equal("[{},{},[{},{}]]", document.ToJsonString());
	}

	[Theory]
	[InlineData("/a", "")]
	[InlineData("/missing", "")]
	[InlineData("/list/9", "/list")]
	[InlineData("/o/b", "/o")]
	public void TryGetParent_WithAContainer_ShouldReturnIt(string text, string parentText)
	{
		JsonNode document = JsonNode.Parse(DOCUMENT)!;

		Assert.True(PointerResolver.TryGetParent(document, JsonPointer.Parse(text), out JsonNode? parent));
		Assert.Same(JsonPointer.Parse(parentText).Get(document), parent);
	}

	[Theory]
	[InlineData("")]
	[InlineData("/x/y")]
	[InlineData("/a/b")]
	[InlineData("/nothing/b")]
	public void TryGetParent_WithoutAContainer_ShouldReturnFalse(string text)
	{
		JsonNode document = JsonNode.Parse(DOCUMENT)!;

		Assert.False(PointerResolver.TryGetParent(document, JsonPointer.Parse(text), out JsonNode? parent));
		Assert.Null(parent);
	}
}
