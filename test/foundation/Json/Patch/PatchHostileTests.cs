// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Patch;

/// <summary>
/// Tests a JSON Patch against input built to use up memory, time or the stack.
/// </summary>
/// <remarks>
/// <para>
/// The limits are decisions of this repository: one unit of work for each node copied, compared or moved. A deep tree is
/// built with a loop and never handed to a method that walks it recursively.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PatchHostileTests
{
	private static JsonArray Numbers(int count)
		=> new([.. Enumerable.Range(0, count).Select(number => (JsonNode?)JsonValue.Create(number))]);

	private static JsonNode Nested(int levels)
	{
		JsonNode node = JsonValue.Create(1);
		for (int level = 0; level < levels; level++)
		{
			node = level % 2 == 0 ? new JsonArray(node) : new JsonObject { ["a"] = node };
		}

		return node;
	}

	private static string Repeat(string operation, int count)
		=> "[" + string.Join(',', Enumerable.Repeat(operation, count)) + "]";

	private static JsonPatchException Fails(string patch, JsonNode? document, JsonPatchOptions? options = null)
	{
		JsonPatch parsed = JsonPatch.Parse(patch);
		Exception? thrown = Record.Exception(() => _ = parsed.Apply(document, options));

		Assert.True(thrown is JsonPatchException, thrown?.GetType().Name ?? "nothing was thrown");
		return (JsonPatchException)thrown!;
	}

	private static void Succeeds(string patch, JsonNode? document, JsonPatchOptions? options = null)
		=> Assert.True(JsonPatch.Parse(patch).TryApply(document, out _, out JsonPatchException? error, options), error?.Message);

	[Fact]
	public void Parse_WithTooManyOperations_ShouldFail()
		=> Assert.False(JsonPatch.TryParse(Repeat("""{"op":"remove","path":"/a"}""", 10_001), out _, out _));

	[Theory]
	[InlineData(65)]
	[InlineData(100_000)]
	public void Apply_ToATooDeepDocument_ShouldFail(int levels)
		=> Assert.Equal(-1, Fails("[]", Nested(levels)).OperationIndex);

	[Fact]
	public void Apply_ToADocumentOfTheDeepestAllowed_ShouldSucceed()
		=> Succeeds("[]", Nested(64));

	// A patch must not build a document deeper than it would accept.
	[Theory]
	[InlineData("""{"op":"add","path":"/a/x","value":[[1]]}""")]
	[InlineData("""{"op":"replace","path":"/a/b","value":[[1]]}""")]
	[InlineData("""{"op":"copy","from":"/c","path":"/a/x"}""")]
	[InlineData("""{"op":"move","from":"/c","path":"/a/x"}""")]
	public void Apply_WhenAnOperationMakesTheDocumentTooDeep_ShouldFail(string operation)
	{
		JsonNode document = JsonNode.Parse("""{"a":{"b":1},"c":[[1]]}""")!;

		Assert.Equal(0, Fails($"[{operation}]", document, new() { MaxDocumentDepth = 3 }).OperationIndex);
	}

	[Fact]
	public void Apply_WithAValueDeeperThanTheLimitsOfTheApplication_ShouldFail()
		=> Fails("""[{"op":"add","path":"","value":[[1]]}]""", null, new() { MaxDocumentDepth = 1 });

	// Each copy of the document into itself doubles it; without a limit 22 of them make four million nodes.
	[Fact]
	public void Apply_WithCopiesThatDoubleTheDocument_ShouldStopByWork()
	{
		JsonPatchException thrown = Fails(Repeat("""{"op":"copy","from":"","path":"/-"}""", 22), Numbers(1));

		Assert.InRange(thrown.OperationIndex, 10, 20);
	}

	[Fact]
	public void Apply_ToALargeArray_ShouldChargeItsItems()
	{
		JsonArray document = Numbers(200_000);

		Fails("[]", document, new() { MaxWork = 100_000 });
		Succeeds("[]", document, new() { MaxWork = 250_000 });
	}

	// The charge comes before the copy.
	[Fact]
	public void Apply_BeyondTheWorkLimit_ShouldFailBeforeItAllocates()
	{
		JsonArray document = Numbers(200_000);
		JsonPatchOptions options = new() { MaxWork = 10 };
		Fails("[]", Numbers(20), options);
		JsonPatch patch = JsonPatch.Parse("[]");

		long before = GC.GetAllocatedBytesForCurrentThread();
		bool applied = patch.TryApply(document, out _, out _, options);

		Assert.False(applied);
		Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 100_000);
	}

	[Fact]
	public void Apply_WithOneUnitOfWork_ShouldFail()
		=> Fails("""[{"op":"test","path":"/a","value":1}]""", JsonNode.Parse("""{"a":1}"""), new() { MaxWork = 1 });

	// Copying the document is one thousand units, comparing it another thousand.
	[Fact]
	public void Test_OfLargeEqualValues_ShouldChargeWhatItCompares()
	{
		JsonArray document = Numbers(1_000);
		string patch = $$"""[{"op":"test","path":"","value":{{document.ToJsonString()}}}]""";

		Assert.Equal(0, Fails(patch, document, new() { MaxWork = 1_500 }).OperationIndex);
		Succeeds(patch, document, new() { MaxWork = 2_500 });
	}

	// Inserting or removing at the front of an array moves every later item; appending moves none.
	[Fact]
	public void Apply_WithShiftingOperations_ShouldChargeTheItemsMoved()
	{
		JsonArray document = Numbers(1_000);
		JsonPatchOptions options = new() { MaxWork = 10_000 };

		Fails(Repeat("""{"op":"remove","path":"/0"}""", 100), document, options);
		Fails(Repeat("""{"op":"add","path":"/0","value":1}""", 100), document, options);
		Succeeds(Repeat("""{"op":"add","path":"/-","value":1}""", 100), document, options);
	}

	// An object with a repeated name, and text with half a surrogate pair, cannot be read.
	[Theory]
	[InlineData("""[{"op":"add","path":"/a","value":{"x":[{"d":1,"d":2}]}}]""")]
	[InlineData("""[{"op":"\uD800","path":"/a"}]""")]
	[InlineData("""[{"op":"remove","path":"/\uD800"}]""")]
	[InlineData("""[{"op":"copy","path":"/a","from":"\uD800"}]""")]
	[InlineData("""[{"op":"remove","path":"/a","\uD800":1}]""")]
	public void Parse_WithContentThatCannotBeRead_ShouldFailAsAPatch(string json)
	{
		Exception? thrown = Record.Exception(() => JsonPatch.Parse(json));

		Assert.True(thrown is null or JsonPatchException, thrown?.GetType().Name);
	}

	[Theory]
	[InlineData("""{"x":[{"d":1,"d":2}]}""")]
	[InlineData("""{"\uD800":1}""")]
	[InlineData("""{"s":"\uD800"}""")]
	public void Apply_ToContentThatCannotBeRead_ShouldOnlyFailAsAPatch(string json)
	{
		JsonPatch patch = JsonPatch.Parse("""[{"op":"test","path":"","value":{"s":"x"}}]""");

		Exception? thrown = Record.Exception(() => _ = patch.Apply(JsonNode.Parse(json)));

		Assert.True(thrown is null or JsonPatchException, thrown?.GetType().Name);
	}
}
