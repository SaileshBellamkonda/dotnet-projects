// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic;

/// <summary>
/// Tests the limits a rule has to keep to be parsed.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ParsingLimitTests
{
	private const int VERY_DEEP = 20_000;

	/// <summary>
	/// Builds arrays inside one another, so that <paramref name="levels"/> arrays are open at the innermost one.
	/// </summary>
	private static JsonArray NestedArrays(int levels)
	{
		JsonArray root = [];
		JsonArray current = root;
		for (int level = 1; level < levels; level++)
		{
			JsonArray child = [];
			current.Add((JsonNode)child);
			current = child;
		}

		return root;
	}

	private static JsonObject NestedObjects(string name, int levels)
	{
		JsonObject root = [];
		JsonObject current = root;
		for (int level = 1; level < levels; level++)
		{
			JsonObject child = [];
			current[name] = child;
			current = child;
		}

		current[name] = true;
		return root;
	}

	private static JsonArray Items(int count)
		=> new([.. Enumerable.Range(0, count).Select(index => (JsonNode?)JsonValue.Create(index))]);

	[Fact]
	public void Parse_ShouldAcceptTheDepthLimit_AndRefuseOneLevelMore()
	{
		JsonLogicEngine engine = new(options: new() { MaxDepth = 4 });

		Assert.NotNull(engine.Parse(NestedArrays(4)));
		Assert.Throws<JsonLogicException>(() => engine.Parse(NestedArrays(5)));
	}

	[Fact]
	public void Parse_ShouldLimitTheDepthTo64ByDefault()
	{
		Assert.NotNull(JsonLogic.Parse(NestedArrays(64)));
		Assert.Throws<JsonLogicException>(() => JsonLogic.Parse(NestedArrays(65)));
	}

	[Fact]
	public void Parse_ShouldRefuseAVeryDeepRuleWithoutExhaustingTheStack()
	{
		Assert.Throws<JsonLogicException>(() => JsonLogic.Parse(NestedObjects("!", VERY_DEEP)));
	}

	[Fact]
	public void Parse_ShouldRefuseAVeryDeepLiteralObjectWithoutExhaustingTheStack()
	{
		// Two keys make each object a literal and not an operation.
		JsonObject root = [];
		JsonObject current = root;
		for (int level = 0; level < VERY_DEEP; level++)
		{
			JsonObject child = [];
			current["a"] = child;
			current["b"] = 1;
			current = child;
		}

		Assert.Throws<JsonLogicException>(() => JsonLogic.Parse(root));
	}

	[Fact]
	public void Parse_ShouldRefuseTextNestedBeyondTheLimit()
	{
		string json = new string('[', 1_000) + new string(']', 1_000);

		Assert.Throws<JsonLogicException>(() => JsonLogic.Parse(json));
	}

	[Fact]
	public void Parse_ShouldRefuseARuleWithMoreNodesThanTheLimit()
	{
		JsonLogicEngine engine = new(options: new() { MaxNodes = 10 });

		Assert.NotNull(engine.Parse(Items(3)));
		Assert.Throws<JsonLogicException>(() => engine.Parse(Items(100)));
	}

	[Fact]
	public void Parse_ShouldLimitTheNodesByDefault()
	{
		Assert.NotNull(JsonLogic.Parse(Items(1_000)));
		Assert.Throws<JsonLogicException>(() => JsonLogic.Parse(Items(20_000)));
	}

	[Fact]
	public void TryParse_ShouldReportABrokenLimit()
	{
		JsonLogicEngine engine = new(options: new() { MaxDepth = 4 });

		Assert.False(engine.TryParse(NestedArrays(5), out JsonLogicRule? rule, out JsonLogicException? error));
		Assert.Null(rule);
		Assert.NotNull(error);
	}
}

/// <summary>
/// Tests the limits an evaluation has to keep.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LimitTests
{
	private static JsonNode? Json(string json)
		=> JsonNode.Parse(json);

	private static JsonObject ManyItems(int count)
		=> new() { ["items"] = new JsonArray([.. Enumerable.Range(0, count).Select(index => (JsonNode?)JsonValue.Create(index))]) };

	/// <summary>
	/// A rule that doubles its accumulator once for each of 40 items, which no bounded engine can finish.
	/// </summary>
	private static string Doubling(string name, string seed)
	{
		string items = string.Join(',', Enumerable.Repeat('1', 40));
		return $$"""{ "reduce": [[{{items}}], { "{{name}}": [{ "var": "accumulator" }, { "var": "accumulator" }] }, {{seed}}] }""";
	}

	private static JsonLogicEngine Small(params IJsonLogicOperator[] operators)
		=> new(operators, new() { MaxWork = 100 });

	[Fact]
	public void Evaluate_ShouldRefuseMoreWorkThanTheLimit()
	{
		JsonLogicRule rule = Small().Parse("""{ "map": [{ "var": "items" }, { "var": "" }] }""");

		Assert.Throws<JsonLogicException>(() => rule.Evaluate(ManyItems(10_000)));
	}

	[Theory]
	[InlineData("map")]
	[InlineData("filter")]
	[InlineData("some")]
	[InlineData("none")]
	public void Evaluate_ShouldPayForEveryItemOfAnElementOperatorWithoutARule(string name)
	{
		JsonLogicRule rule = Small().Parse($$"""{ "{{name}}": [{ "var": "items" }] }""");

		Assert.Throws<JsonLogicException>(() => rule.Evaluate(ManyItems(10_000)));
	}

	[Fact]
	public void IsMatch_ShouldRefuseMoreWorkThanTheLimit()
	{
		JsonLogicRule rule = Small().Parse("""{ "all": [{ "var": "items" }, true] }""");

		Assert.Throws<JsonLogicException>(() => rule.IsMatch(ManyItems(10_000)));
	}

	[Fact]
	public void Evaluate_ShouldGiveEveryEvaluationItsOwnBudget()
	{
		JsonLogicRule rule = Small().Parse("""{ "map": [{ "var": "items" }, { "var": "" }] }""");
		JsonObject data = ManyItems(5);

		for (int run = 0; run < 100; run++)
		{
			Assert.NotNull(rule.Evaluate(data));
		}
	}

	[Theory]
	[InlineData("cat", "\"x\"")]
	[InlineData("merge", "[1]")]
	public void Evaluate_ShouldRefuseAValueThatKeepsDoubling(string name, string seed)
	{
		JsonLogicRule rule = JsonLogic.Parse(Doubling(name, seed));

		Assert.Throws<JsonLogicException>(() => rule.Evaluate());
	}

	[Fact]
	public void CustomOperator_ShouldPayForEveryArgumentItReads()
	{
		TestOperator greedy = new("greedy", arguments =>
		{
			for (int read = 0; read < 10_000; read++)
			{
				_ = arguments[0];
			}

			return null;
		});
		JsonLogicRule rule = Small(greedy).Parse("""{ "greedy": [{ "var": "a" }] }""");

		Assert.Throws<JsonLogicException>(() => rule.Evaluate(Json("""{ "a": 1 }""")));
	}

	[Fact]
	public void CustomOperator_ShouldPayForEveryEvaluationAgainstOtherData()
	{
		TestOperator greedy = new("greedy", arguments =>
		{
			for (int read = 0; read < 10_000; read++)
			{
				_ = arguments.Evaluate(0, null);
			}

			return null;
		})
		{
			ReadsData = true,
		};
		JsonLogicRule rule = Small(greedy).Parse("""{ "greedy": [{ "var": "a" }] }""");

		Assert.Throws<JsonLogicException>(() => rule.Evaluate());
	}

	[Fact]
	public void CustomOperator_ShouldKeepToTheParsingLimits()
	{
		JsonLogicEngine engine = new([new TestOperator("any", _ => null)], new() { MaxNodes = 10 });
		string arguments = string.Join(',', Enumerable.Repeat('1', 100));

		Assert.Throws<JsonLogicException>(() => engine.Parse($$"""{ "any": [{{arguments}}] }"""));
	}

	[Fact]
	public void Rule_ShouldStillWorkAfterARefusedEvaluation()
	{
		JsonLogicRule rule = Small().Parse("""{ "map": [{ "var": "items" }, { "var": "" }] }""");

		Assert.Throws<JsonLogicException>(() => rule.Evaluate(ManyItems(10_000)));
		Assert.NotNull(rule.Evaluate(ManyItems(5)));
	}
}
