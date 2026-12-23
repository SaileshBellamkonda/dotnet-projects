// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Patch;

/// <summary>
/// Tests reading a JSON Patch.
/// </summary>
/// <remarks>
/// <para>
/// The form of a patch is that of RFC 6902 sections 3 and 4. The limits, and the value depth they count (arrays and objects,
/// of the value of one operation), are decisions of this repository.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PatchParseTests
{
	private const string ALL_SIX = """
		[
			{"op":"add","path":"/a","value":{"n":[1]}},
			{"op":"remove","path":"/b"},
			{"op":"replace","path":"/c/0","value":null},
			{"op":"move","from":"/d","path":"/e"},
			{"op":"copy","from":"/f~1g","path":"/h/-"},
			{"op":"test","path":"","value":"x"}
		]
		""";

	// Section 4: each operation, with its members.
	[Fact]
	public void Parse_WithTheSixOperations_ShouldReadThemInOrder()
	{
		IReadOnlyList<JsonPatchOperation> operations = JsonPatch.Parse(JsonNode.Parse(ALL_SIX)).Operations;

		Assert.Equal(
			[JsonPatchOperationKind.Add, JsonPatchOperationKind.Remove, JsonPatchOperationKind.Replace, JsonPatchOperationKind.Move, JsonPatchOperationKind.Copy, JsonPatchOperationKind.Test],
			operations.Select(operation => operation.Kind));
		Assert.Equal(["/a", "/b", "/c/0", "/e", "/h/-", ""], operations.Select(operation => operation.Path.ToString()));
		Assert.Equal([null, null, null, "/d", "/f~1g", null], operations.Select(operation => operation.From?.ToString()));
		Assert.Equal(["""{"n":[1]}""", null, null, null, null, "\"x\""], operations.Select(operation => operation.Value?.ToJsonString()));
	}

	[Fact]
	public void Parse_WithText_ShouldGiveTheSamePatch()
	{
		JsonArray written = JsonPatch.Parse(ALL_SIX).ToJsonArray();

		Assert.True(JsonNode.DeepEquals(JsonNode.Parse(ALL_SIX), written));
		Assert.True(JsonPatch.TryParse(ALL_SIX, out JsonPatch? patch, out JsonPatchException? error));
		Assert.Null(error);
		Assert.Equal(6, patch.Operations.Count);
	}

	// A null value is a value: it is written back, and an operation without one has none.
	[Fact]
	public void ToJsonArray_ShouldWriteTheDefinedMembersOnly()
	{
		JsonPatch patch = JsonPatch.Parse(
			"""[{"op":"add","path":"/a","value":null,"from":"/x","note":1},{"op":"remove","path":"/b","value":2},{"op":"copy","from":"/c","path":"/d","value":3}]""");

		Assert.Equal(
			"""[{"op":"add","path":"/a","value":null},{"op":"remove","path":"/b"},{"op":"copy","from":"/c","path":"/d"}]""",
			patch.ToJsonArray().ToJsonString());
		Assert.All(patch.Operations.Skip(1), operation => Assert.Null(operation.Value));
		Assert.Null(patch.Operations[0].From);
	}

	[Fact]
	public void Parse_WithAnEmptyArray_ShouldGiveNoOperation()
	{
		Assert.Empty(JsonPatch.Parse("[]").Operations);
		Assert.Empty(JsonPatch.Parse("[]").ToJsonArray());
	}

	// Section 3: a patch is an array of objects.
	[Theory]
	[InlineData("null", -1)]
	[InlineData("{}", -1)]
	[InlineData("1", -1)]
	[InlineData("\"add\"", -1)]
	[InlineData("""{"op":"remove","path":"/a"}""", -1)]
	[InlineData("[1]", 0)]
	[InlineData("[null]", 0)]
	[InlineData("[[]]", 0)]
	// Section 4: "op" is one of the six names, and "path" is a JSON Pointer.
	[InlineData("""[{"path":"/a"}]""", 0)]
	[InlineData("""[{"op":null,"path":"/a"}]""", 0)]
	[InlineData("""[{"op":1,"path":"/a"}]""", 0)]
	[InlineData("""[{"op":"spam","path":"/a"}]""", 0)]
	[InlineData("""[{"op":"Remove","path":"/a"}]""", 0)]
	[InlineData("""[{"op":"remove"}]""", 0)]
	[InlineData("""[{"op":"remove","path":null}]""", 0)]
	[InlineData("""[{"op":"remove","path":1}]""", 0)]
	[InlineData("""[{"op":"remove","path":"a"}]""", 0)]
	[InlineData("""[{"op":"remove","path":"/a~"}]""", 0)]
	// Sections 4.1 to 4.6: the members each operation requires.
	[InlineData("""[{"op":"add","path":"/a"}]""", 0)]
	[InlineData("""[{"op":"replace","path":"/a"}]""", 0)]
	[InlineData("""[{"op":"test","path":"/a"}]""", 0)]
	[InlineData("""[{"op":"move","path":"/a"}]""", 0)]
	[InlineData("""[{"op":"copy","path":"/a"}]""", 0)]
	[InlineData("""[{"op":"move","path":"/a","from":1}]""", 0)]
	[InlineData("""[{"op":"copy","path":"/a","from":null}]""", 0)]
	[InlineData("""[{"op":"copy","path":"/a","from":"b"}]""", 0)]
	[InlineData("""[{"op":"remove","path":"/a"},{"op":"add","path":"/b"}]""", 1)]
	// Appendix A.13: a member name that is repeated.
	[InlineData("""[{"op":"add","path":"/baz","value":"qux","op":"remove"}]""", 0)]
	public void Parse_WithAnInvalidPatch_ShouldFailAtTheOperation(string json, int index)
	{
		JsonPatchException thrown = Assert.Throws<JsonPatchException>(() => JsonPatch.Parse(json));

		Assert.Equal(index, thrown.OperationIndex);
		Assert.False(JsonPatch.TryParse(json, out JsonPatch? patch, out JsonPatchException? error));
		Assert.Null(patch);
		Assert.Equal(index, error.OperationIndex);
		Assert.False(JsonPatch.TryParse(JsonNode.Parse(json), out _, out error));
		Assert.Equal(index, error.OperationIndex);
	}

	[Fact]
	public void Parse_WithAMissingMember_ShouldNameThePath()
	{
		JsonPatchException thrown = Assert.Throws<JsonPatchException>(() => JsonPatch.Parse("""[{"op":"add","path":"/a/b"}]"""));

		Assert.Equal("/a/b", thrown.Path);
	}

	// The names of the members are those of the specification, also on an object that ignores case.
	[Fact]
	public void Parse_WithAMemberInAnotherCasing_ShouldNotTakeIt()
	{
		JsonObject operation = new(new JsonNodeOptions { PropertyNameCaseInsensitive = true }) { ["OP"] = "remove", ["path"] = "/a" };

		Assert.Throws<JsonPatchException>(() => JsonPatch.Parse(new JsonArray((JsonNode)operation)));
	}

	[Fact]
	public void Parse_WithTextThatIsNotJson_ShouldThrowAJsonException()
	{
		Assert.ThrowsAny<JsonException>(() => JsonPatch.Parse("[{"));
		Assert.False(JsonPatch.TryParse("[{", out _, out JsonPatchException? error));
		Assert.Equal(-1, error.OperationIndex);
		Assert.IsAssignableFrom<JsonException>(error.InnerException);
	}

	[Fact]
	public void Parse_WithNullText_ShouldThrow()
	{
		Assert.Throws<ArgumentNullException>(() => JsonPatch.Parse((string)null!));
		Assert.Throws<ArgumentNullException>(() => JsonPatch.TryParse((string)null!, out _, out _));
	}

	[Fact]
	public void Options_ByDefault_ShouldHaveTheDocumentedLimits()
	{
		JsonPatchOptions options = new();

		Assert.Equal(10_000, options.MaxOperations);
		Assert.Equal(64, options.MaxDocumentDepth);
		Assert.Equal(1_000_000, options.MaxWork);
		Assert.Equal(-1, new JsonPatchException().OperationIndex);
	}

	[Theory]
	[InlineData(0, 64, 1)]
	[InlineData(1, 0, 1)]
	[InlineData(1, 64, 0)]
	public void Parse_WithALimitBelowOne_ShouldThrow(int operations, int depth, int work)
	{
		JsonPatchOptions options = new() { MaxOperations = operations, MaxDocumentDepth = depth, MaxWork = work };

		Assert.Throws<ArgumentOutOfRangeException>(() => JsonPatch.Parse("[]", options));
		Assert.Throws<ArgumentOutOfRangeException>(() => JsonPatch.Parse(new JsonArray(), options));
		Assert.Throws<ArgumentOutOfRangeException>(() => JsonPatch.TryParse("[]", out _, out _, options));
		Assert.Throws<ArgumentOutOfRangeException>(() => JsonPatch.TryParse(new JsonArray(), out _, out _, options));
	}

	[Fact]
	public void Parse_WithMoreOperationsThanAllowed_ShouldFail()
	{
		string Patch(int count) => "[" + string.Join(',', Enumerable.Repeat("""{"op":"remove","path":"/a"}""", count)) + "]";

		Assert.Equal(10_000, JsonPatch.Parse(Patch(10_000)).Operations.Count);
		Assert.Equal(-1, Assert.Throws<JsonPatchException>(() => JsonPatch.Parse(Patch(10_001))).OperationIndex);
		Assert.Throws<JsonPatchException>(() => JsonPatch.Parse(Patch(3), new() { MaxOperations = 2 }));
	}

	[Theory]
	[InlineData("[1]", true)]
	[InlineData("""{"a":1}""", true)]
	[InlineData("[[1]]", false)]
	[InlineData("""{"a":{}}""", false)]
	public void Parse_WithAValueDepthOfOneAllowed_ShouldCountTheValueOnly(string value, bool allowed)
	{
		JsonPatchOptions options = new() { MaxDocumentDepth = 1 };
		JsonNode patch = JsonNode.Parse($$"""[{"op":"add","path":"/a","value":{{value}}}]""")!;

		Assert.Equal(allowed, JsonPatch.TryParse(patch, out _, out _, options));
		Assert.Equal(allowed, JsonPatch.TryParse(patch.ToJsonString(), out _, out _, options));
	}

	// Built with a loop, so that no parser limit applies before the patch limit does. The tree is never handed to a
	// recursive method.
	[Fact]
	public void Parse_WithAVeryDeepValue_ShouldFailWithoutExhaustingTheStack()
	{
		JsonNode value = JsonValue.Create(1);
		for (int level = 0; level < 100_000; level++)
		{
			value = new JsonArray(value);
		}

		JsonObject operation = new() { ["op"] = "add", ["path"] = "/a", ["value"] = value };

		JsonPatchException thrown = Assert.Throws<JsonPatchException>(() => JsonPatch.Parse(new JsonArray((JsonNode)operation)));

		Assert.Equal(0, thrown.OperationIndex);
	}

	// A limit fails as a patch does, whether the input is a node or text. The second input is cut off behind the point where
	// it is already too deep.
	[Theory]
	[InlineData(65, true)]
	[InlineData(100_000, true)]
	[InlineData(100_000, false)]
	public void Parse_WithTextNestedTooDeeply_ShouldFailAsAPatch(int levels, bool closed)
	{
		string value = new string('[', levels) + (closed ? new string(']', levels) + "}]" : string.Empty);
		string patch = """[{"op":"add","path":"/a","value":""" + value;

		Assert.Equal(-1, Assert.Throws<JsonPatchException>(() => JsonPatch.Parse(patch)).OperationIndex);
		Assert.False(JsonPatch.TryParse(patch, out _, out JsonPatchException? error));
		Assert.Equal(-1, error.OperationIndex);
	}

	// Section 4 gives the value as data: the patch keeps its own copy, and hands out copies.
	[Fact]
	public void Parse_ShouldNotShareTheValueWithTheSourceOrTheReader()
	{
		JsonNode document = JsonNode.Parse("""[{"op":"add","path":"/a","value":{"n":1}}]""")!;
		JsonPatch patch = JsonPatch.Parse(document);

		document[0]!["value"]!["n"] = 2;
		patch.Operations[0].Value!["n"] = 3;
		patch.ToJsonArray()[0]!["value"]!["n"] = 4;

		Assert.Equal("""{"n":1}""", patch.Operations[0].Value!.ToJsonString());
		Assert.NotSame(patch.Operations[0].Value, patch.Operations[0].Value);
	}

	// A patch is shared and immutable, so its list cannot be changed by a caller.
	[Fact]
	public void Operations_ShouldNotExposeAMutableList()
	{
		IReadOnlyList<JsonPatchOperation> operations = JsonPatch.Parse("""[{"op":"remove","path":"/a"}]""").Operations;

		Assert.IsNotType<JsonPatchOperation[]>(operations);
		Assert.IsNotType<List<JsonPatchOperation>>(operations);
		Assert.True(operations is not IList<JsonPatchOperation> list || list.IsReadOnly);
	}
}
