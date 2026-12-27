// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.JmesPath.Internal;

namespace GoldBull.Json.JmesPath;

/// <summary>
/// Reading a <see cref="JsonNode"/> under a depth limit above 1000, where it is no longer left to write itself.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeepNodeTests
{
	// The largest limit under which a node writes itself.
	private const int RECURSIVE_LIMIT = 1000;

	private static JsonNode Nested(int depth, bool objects)
	{
		JsonNode node = JsonValue.Create(1);
		for (int level = 0; level < depth; level++)
		{
			node = objects ? new JsonObject { ["a"] = node } : new JsonArray(node);
		}

		return node;
	}

	private static JsonObject Mixed()
		=> new()
		{
			["text"] = "a<b>&'é\ud83d\ude00\"\\\n",
			["numbers"] = new JsonArray(1, -0.5, 1.10m, long.MaxValue, JsonNode.Parse("1e400")),
			["flags"] = new JsonArray(true, false, null),
			["empty"] = new JsonArray(new JsonObject(), new JsonArray()),
			["parsed"] = JsonNode.Parse("""{"b":[1.00,{"c":null}],"é":"é"}"""),
			["typed"] = JsonValue.Create(Guid.Empty),
			["null"] = null,
			["é name"] = new JsonObject { ["inner"] = new JsonArray(new JsonObject { ["x"] = 1, ["y"] = 2 }, 3) },
		};

	[Fact]
	public void Read_ShouldGiveTheSameTextWhicheverWayTheNodeIsWritten()
	{
		string recursive = ValueJson.Read(Mixed(), RECURSIVE_LIMIT).GetRawText();

		string stacked = ValueJson.Read(Mixed(), RECURSIVE_LIMIT + 1).GetRawText();

		Assert.Equal(recursive, stacked);
	}

	// A parsed object that repeats a name writes itself as it is, and the last member wins. It cannot be read member by
	// member, so above the largest limit under which it writes itself it is refused.
	[Fact]
	public void Evaluate_OfAParsedObjectWithARepeatedName_ShouldDependOnTheLimit()
	{
		static JsonNode Repeated() => JsonNode.Parse("""{"a":1,"a":2}""")!;
		JmesPathExpression small = new JmesPathEngine(options: new() { MaxDocumentDepth = RECURSIVE_LIMIT }).Parse("a");
		JmesPathExpression large = new JmesPathEngine(options: new() { MaxDocumentDepth = RECURSIVE_LIMIT + 1 }).Parse("a");

		Assert.Equal("2", small.Evaluate(Repeated())!.ToJsonString());
		JmesPathException exception = Assert.Throws<JmesPathException>(() => large.Evaluate(Repeated()));
		Assert.Equal(JmesPathErrorType.InvalidValue, exception.ErrorType);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Read_OfADocumentAsDeepAsALargeLimit_ShouldSucceed(bool objects)
	{
		JsonElement element = ValueJson.Read(Nested(1_500, objects), 1_500);

		Assert.Equal(objects ? JsonValueKind.Object : JsonValueKind.Array, element.ValueKind);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void Evaluate_OfADocumentDeeperThanALargeLimit_ShouldFailWithLimitExceeded(bool objects)
	{
		JmesPathExpression expression = new JmesPathEngine(options: new() { MaxDocumentDepth = 2_000 }).Parse("@");

		JmesPathException exception = Assert.Throws<JmesPathException>(() => expression.Evaluate(Nested(3_000, objects)));

		Assert.Equal(JmesPathErrorType.LimitExceeded, exception.ErrorType);
	}

	[Fact]
	public void Read_OfAValueThatIsNotJsonUnderALargeLimit_ShouldFailWithInvalidValue()
	{
		JsonArray node = new(JsonValue.Create(double.NaN));

		JmesPathException exception = Assert.Throws<JmesPathException>(() => ValueJson.Read(node, RECURSIVE_LIMIT + 1));

		Assert.Equal(JmesPathErrorType.InvalidValue, exception.ErrorType);
	}

	// Parsed text that nothing has read writes itself without recursion under a small limit; a large one reads it first.
	[Theory]
	[InlineData("[", "]")]
	[InlineData("{\"a\":", "}")]
	public void Evaluate_OfAParsedDocumentNothingHasRead_ShouldNotExhaustTheStack(string opening, string closing)
	{
		// Reading such a node takes time that grows with the square of the depth, so the depth here is moderate.
		const int DEPTH = 10_000;
		string json = string.Concat(Enumerable.Repeat(opening, DEPTH)) + "1" + string.Concat(Enumerable.Repeat(closing, DEPTH));
		JsonNode node = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { MaxDepth = DEPTH + 1 })!;
		JmesPathExpression expression = new JmesPathEngine(options: new() { MaxDocumentDepth = int.MaxValue }).Parse("`1`");

		JsonNode? result = expression.Evaluate(node);

		Assert.Equal("1", result!.ToJsonString());
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void CustomFunctionResult_DeeperThanTheStack_ShouldFailWithLimitExceeded(bool objects)
	{
		// What a thread holds depends on the size of its stack and of the compiled frames, so the evaluation gets a
		// small stack of its own: no frame is small enough for this depth to fit into it.
		const int DEPTH = 10_000;
		const int STACK_SIZE = 256 * 1024;
		JmesPathEngine engine = new([new DeepFunction(Nested(DEPTH, objects))], new() { MaxDocumentDepth = int.MaxValue });
		JmesPathExpression expression = engine.Parse("deep()");

		Exception? thrown = null;
		Thread thread = new(() => thrown = Record.Exception(() => expression.Evaluate((JsonNode?)null)), STACK_SIZE);
		thread.Start();
		thread.Join();

		JmesPathException exception = Assert.IsType<JmesPathException>(thrown);
		Assert.Equal(JmesPathErrorType.LimitExceeded, exception.ErrorType);
	}

	private sealed class DeepFunction(JsonNode result) : IJmesPathFunction
	{
		public string Name => "deep";

		public int MinArguments => 0;

		public int MaxArguments => 0;

		public JsonNode? Evaluate(JmesPathArguments arguments) => result;
	}
}
