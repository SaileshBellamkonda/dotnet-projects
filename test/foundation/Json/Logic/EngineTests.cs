// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text.Json;

using GoldBull.Json.Logic.Internal;

namespace GoldBull.Json.Logic;

/// <summary>
/// Tests parsing, rule analysis, evaluation guarantees and custom operators of <see cref="JsonLogicEngine"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class EngineTests
{
	private const string OVERFLOW = """{ "*": [79228162514264337593543950335, 2] }""";

	private static readonly string[] _builtInNames =
	[
		"var", "missing", "missing_some", "if", "?:", "==", "===", "!=", "!==", "!", "!!", "or", "and", ">", ">=", "<", "<=",
		"max", "min", "+", "-", "*", "/", "%", "map", "reduce", "filter", "all", "none", "some", "merge", "in", "cat", "substr", "log",
		"~=", "regex", "toUpperCase", "includeLines", "excludeLines", "extract", "extractAll", "replace",
		"add", "subtract", "multiply", "divide", "mod", "eq", "ne", "lt", "lessThan", "le", "lessThanOrEqual", "gt", "greaterThan",
		"ge", "greaterThanOrEqual", "not", "&&", "||",
	];

	private static JsonNode? Json(string json)
		=> JsonNode.Parse(json);

	private static string Text(JsonNode? node)
		=> node?.ToJsonString() ?? "null";

	private static TestOperator Twice()
		=> new("twice", arguments => (JsonNode)(arguments[0]!.GetValue<decimal>() * 2))
		{
			Aliases = ["double"],
			MinArguments = 1,
			MaxArguments = 1,
		};

	#region Operator names

	[Fact]
	public void Default_ShouldBeOneSharedInstance()
	{
		Assert.Same(JsonLogicEngine.Default, JsonLogicEngine.Default);
	}

	[Fact]
	public void IsOperator_ShouldKnowEveryBuiltInOperatorAndAlias()
	{
		Assert.All(_builtInNames, name => Assert.True(JsonLogicEngine.Default.IsOperator(name), name));
	}

	[Theory]
	[InlineData("nope")]
	[InlineData("")]
	[InlineData("Var")]
	[InlineData("lessthan")]
	public void IsOperator_ShouldNotKnowOtherNames(string name)
	{
		Assert.False(JsonLogicEngine.Default.IsOperator(name));
	}

	[Fact]
	public void IsOperator_WithNull_ShouldThrow()
	{
		Assert.Throws<ArgumentNullException>("name", () => JsonLogicEngine.Default.IsOperator(null!));
	}

	#endregion

	#region Parsing

	[Fact]
	public void Parse_WithNullText_ShouldThrow()
	{
		Assert.Throws<ArgumentNullException>("json", () => JsonLogic.Parse((string)null!));
		Assert.Throws<ArgumentNullException>("json", () => JsonLogicEngine.Default.Parse((string)null!));
	}

	[Theory]
	[InlineData("")]
	[InlineData("not json")]
	[InlineData("""{ "var": """)]
	public void Parse_WithTextThatIsNotJson_ShouldThrowJsonException(string json)
	{
		Assert.ThrowsAny<JsonException>(() => JsonLogic.Parse(json));
	}

	[Fact]
	public void Parse_WithTextThatIsNotARule_ShouldThrowJsonLogicException()
	{
		Assert.Throws<JsonLogicException>(() => JsonLogic.Parse("""{ "nope": 1 }"""));
	}

	[Fact]
	public void Parse_ShouldGiveTheSameRuleFromTextAndFromNodes()
	{
		const string json = """{ "+": [{ "var": "a" }, 1] }""";

		Assert.Equal("3", Text(JsonLogic.Parse(json).Evaluate(Json("""{ "a": 2 }"""))));
		Assert.Equal("3", Text(JsonLogic.Parse(Json(json)).Evaluate(Json("""{ "a": 2 }"""))));
	}

	[Fact]
	public void Parse_WithTheNullRule_ShouldGiveARuleThatReturnsNull()
	{
		Assert.Null(JsonLogic.Parse((JsonNode?)null).Evaluate(Json("""{ "a": 1 }""")));
	}

	[Fact]
	public void TryParse_WithAValidRule_ShouldReturnTheRule()
	{
		Assert.True(JsonLogicEngine.Default.TryParse(Json("""{ "+": [1, 2] }"""), out JsonLogicRule? rule, out JsonLogicException? error));
		Assert.NotNull(rule);
		Assert.Null(error);
		Assert.Equal("3", Text(rule.Evaluate()));
	}

	[Fact]
	public void TryParse_WithAnInvalidRule_ShouldReturnTheError()
	{
		Assert.False(JsonLogicEngine.Default.TryParse(Json("""{ "nope": 1 }"""), out JsonLogicRule? rule, out JsonLogicException? error));
		Assert.Null(rule);
		Assert.NotNull(error);
		Assert.Equal("nope", error.Operator);
	}

	[Fact]
	public void TryParse_WithTheNullRule_ShouldSucceed()
	{
		Assert.True(JsonLogicEngine.Default.TryParse(null, out JsonLogicRule? rule, out _));
		Assert.NotNull(rule);
	}

	[Fact]
	public void Parse_WithAnUnknownOperator_ShouldNameTheOperatorAndItsPlace()
	{
		JsonLogicException error = Assert.Throws<JsonLogicException>(() => JsonLogic.Parse("""{ "if": [true, { "nope": 1 }] }"""));

		Assert.Equal("nope", error.Operator);
		Assert.Equal("/if/1", error.Path);
	}

	[Fact]
	public void Parse_WithAWrongNumberOfArguments_ShouldNameTheOperatorAndItsPlace()
	{
		JsonLogicException error = Assert.Throws<JsonLogicException>(() => JsonLogic.Parse("""{ "and": [true, { "*": [] }] }"""));

		Assert.Equal("*", error.Operator);
		Assert.Equal("/and/1", error.Path);
	}

	[Fact]
	public void Evaluate_WithAFailingOperator_ShouldNameTheOperatorAndItsPlace()
	{
		JsonLogicRule rule = JsonLogic.Parse("""{ "if": [true, { "*": [{ "var": "big" }, 2] }] }""");

		JsonLogicException error = Assert.Throws<JsonLogicException>(() => rule.Evaluate(Json("""{ "big": 79228162514264337593543950335 }""")));

		Assert.Equal("*", error.Operator);
		Assert.Equal("/if/1", error.Path);
	}

	#endregion

	#region Evaluation

	[Fact]
	public void Apply_ShouldParseAndEvaluate()
	{
		Assert.Equal("3", Text(JsonLogic.Apply(Json("""{ "+": [{ "var": "a" }, 1] }"""), Json("""{ "a": 2 }"""))));
		Assert.Equal("3", Text(JsonLogicEngine.Default.Apply(Json("""{ "+": [{ "var": "a" }, 1] }"""), Json("""{ "a": 2 }"""))));
	}

	[Fact]
	public void Apply_WithAnInvalidRule_ShouldThrowJsonLogicException()
	{
		Assert.Throws<JsonLogicException>(() => JsonLogic.Apply(Json("""{ "nope": 1 }""")));
	}

	[Theory]
	[InlineData("[]", false)]
	[InlineData("{}", true)]
	[InlineData("0", false)]
	[InlineData("\"a\"", true)]
	[InlineData("null", false)]
	public void IsMatch_ShouldTestTheResultForTruthiness(string rule, bool expected)
	{
		Assert.Equal(expected, JsonLogic.Parse(rule).IsMatch());
	}

	[Fact]
	public void Rule_ShouldKeepNoReferenceToTheNodeItWasParsedFrom()
	{
		JsonObject node = new() { ["+"] = new JsonArray(1, 2) };
		JsonLogicRule rule = JsonLogic.Parse(node);

		node["+"]![0] = 100;

		Assert.Equal("3", Text(rule.Evaluate()));
	}

	[Fact]
	public void Evaluate_ShouldNotChangeTheData()
	{
		JsonNode? data = Json("""{ "items": [1, 2], "o": { "a": 1 } }""");
		string before = Text(data);

		JsonLogic.Apply(Json("""{ "merge": [{ "map": [{ "var": "items" }, { "var": "" }] }, [{ "var": "o" }]] }"""), data);

		Assert.Equal(before, Text(data));
	}

	[Fact]
	public void Evaluate_ShouldReturnACopyOfTheDataItReads()
	{
		JsonNode data = Json("""{ "o": { "a": 1 } }""")!;

		JsonNode? result = JsonLogic.Parse("""{ "var": "o" }""").Evaluate(data);

		Assert.NotNull(result);
		Assert.Null(result.Parent);
		Assert.NotSame(data["o"], result);
		result["a"] = 2;
		Assert.Equal("""{"o":{"a":1}}""", Text(data));
	}

	[Fact]
	public void Evaluate_ShouldReturnANewNodeForALiteralEveryTime()
	{
		JsonLogicRule rule = JsonLogic.Parse("[1, 2]");

		JsonArray first = Assert.IsType<JsonArray>(rule.Evaluate());
		first[0] = 100;

		Assert.Equal("[1,2]", Text(rule.Evaluate()));
	}

	[Fact]
	public void Evaluate_ShouldReadDataBuiltInCode()
	{
		JsonObject data = new()
		{
			["int"] = JsonValue.Create(1),
			["long"] = JsonValue.Create(2L),
			["double"] = JsonValue.Create(1.5),
			["decimal"] = JsonValue.Create(0.5m),
			["flag"] = JsonValue.Create(true),
			["text"] = JsonValue.Create("a"),
			["list"] = new JsonArray(1, 2),
		};
		JsonLogicRule rule = JsonLogic.Parse("""
			[
				{ "+": [{ "var": "int" }, { "var": "long" }, { "var": "double" }, { "var": "decimal" }] },
				{ "!!": [{ "var": "flag" }] },
				{ "cat": [{ "var": "text" }, "b"] },
				{ "in": [2, { "var": "list" }] }
			]
			""");

		Assert.True(JsonNode.DeepEquals(Json("""[5, true, "ab", true]"""), rule.Evaluate(data)));
	}

	[Fact]
	public void Parse_ShouldReadARuleBuiltInCode()
	{
		JsonObject node = new() { ["+"] = new JsonArray(JsonValue.Create(1L), JsonValue.Create(2.5m)) };

		Assert.Equal(3.5m, JsonLogic.Apply(node)!.GetValue<decimal>());
	}

	[Fact]
	public void Rule_ShouldEvaluateTheSameFromManyThreads()
	{
		JsonLogicRule rule = JsonLogic.Parse("""{ "+": [{ "var": "a" }, { "reduce": [{ "var": "b" }, { "+": [{ "var": "current" }, { "var": "accumulator" }] }, 0] }] }""");

		Parallel.For(0, 1_000, index =>
		{
			JsonObject data = new() { ["a"] = index, ["b"] = new JsonArray(1, 2, 3) };

			Assert.Equal(index + 6, rule.Evaluate(data)!.GetValue<decimal>());
		});
	}

	[Fact]
	public void Engine_ShouldParseTheSameFromManyThreads()
	{
		JsonLogicEngine engine = new([Twice()]);

		Parallel.For(0, 1_000, index =>
		{
			string json = string.Create(CultureInfo.InvariantCulture, $$"""{ "twice": [{{index}}] }""");

			Assert.Equal(index * 2, engine.Parse(json).Evaluate()!.GetValue<decimal>());
		});
	}

	#endregion

	#region Rule analysis

	[Fact]
	public void Operators_ShouldListEachCanonicalNameOnce()
	{
		JsonLogicRule rule = JsonLogic.Parse("""{ "and": [{ "eq": [{ "var": "a" }, 1] }, { "==": [{ "var": "b" }, 1] }, { "not": [{ "missing": ["c"] }] }] }""");

		Assert.Equal(["!", "==", "and", "missing", "var"], rule.Operators.Order(StringComparer.Ordinal));
	}

	[Fact]
	public void Operators_ShouldNotCountWhatALiteralObjectHolds()
	{
		JsonLogicRule rule = JsonLogic.Parse("""{ "a": { "var": "x" }, "b": 2 }""");

		Assert.Empty(rule.Operators);
		Assert.Empty(rule.Variables);
	}

	[Fact]
	public void Variables_ShouldListEveryReadInDocumentOrder()
	{
		JsonLogicRule rule = JsonLogic.Parse("""{ "and": [{ "var": "b" }, { "==": [{ "var": "a.c" }, { "var": "b" }] }] }""");

		Assert.Equal([new("b", false), new("a.c", false), new JsonLogicVariable("b", false)], rule.Variables);
	}

	[Theory]
	[InlineData("map")]
	[InlineData("filter")]
	[InlineData("all")]
	[InlineData("some")]
	[InlineData("none")]
	public void Variables_ShouldMarkTheReadsInsideAnElementOperator(string name)
	{
		JsonLogicRule rule = JsonLogic.Parse($$"""{ "{{name}}": [{ "var": "items" }, { "var": "x" }] }""");

		Assert.Equal([new("items", false), new JsonLogicVariable("x", true)], rule.Variables);
	}

	[Fact]
	public void Variables_ShouldTreatOnlyTheReducerOfReduceAsAnElementContext()
	{
		JsonLogicRule rule = JsonLogic.Parse("""{ "reduce": [{ "var": "items" }, { "var": "current" }, { "var": "start" }] }""");

		Assert.Equal([new("items", false), new("current", true), new JsonLogicVariable("start", false)], rule.Variables);
	}

	[Fact]
	public void Variables_ShouldHaveNoPathWhenTheRuleComputesIt()
	{
		JsonLogicRule rule = JsonLogic.Parse("""{ "var": { "var": "which" } }""");

		Assert.Equal([new(null, false), new JsonLogicVariable("which", false)], rule.Variables);
		Assert.False(rule.ReadsDataDynamically);
	}

	[Fact]
	public void Variables_ShouldListTheReadsOfADefault()
	{
		JsonLogicRule rule = JsonLogic.Parse("""{ "var": ["a", { "var": "b" }] }""");

		Assert.Equal([new("a", false), new JsonLogicVariable("b", false)], rule.Variables);
	}

	[Fact]
	public void Variables_ShouldReportAnEmptyPathForTheWholeData()
	{
		Assert.Equal([new JsonLogicVariable(string.Empty, false)], JsonLogic.Parse("""{ "var": "" }""").Variables);
	}

	[Fact]
	public void ReadsDataDynamically_ShouldBeFalseForBuiltInOperators()
	{
		Assert.False(JsonLogic.Parse("""{ "map": [{ "var": "items" }, { "var": "x" }] }""").ReadsDataDynamically);
	}

	private static JsonLogicEngine Extended()
		=> new(options: new() { EnableExtensions = true });

	// val and exists take one segment for each argument, so their path is the segments joined with dots.
	[Fact]
	public void Variables_ShouldListTheConstantPathsOfValAndExists()
	{
		JsonLogicRule rule = Extended().Parse(
			"""{ "and": [{ "val": ["a", "b", 0] }, { "exists": "c" }, { "val": [] }, { "missing": ["m"] }, { "missing_some": [1, ["n"]] }] }""");

		Assert.Equal([new("a.b.0", false), new("c", false), new JsonLogicVariable(string.Empty, false)], rule.Variables);
		Assert.Equal(["and", "exists", "missing", "missing_some", "val"], rule.Operators.Order(StringComparer.Ordinal));
	}

	// A joined path cannot say these: a segment that holds a dot or nothing, and one that is not a written text or number.
	[Theory]
	[InlineData("""{ "val": "a.b" }""")]
	[InlineData("""{ "exists": ["a", "b.c"] }""")]
	[InlineData("""{ "val": ["a", ""] }""")]
	[InlineData("""{ "val": [null] }""")]
	[InlineData("""{ "exists": [true] }""")]
	[InlineData("""{ "val": ["a", { "cat": ["b"] }] }""")]
	public void Variables_ShouldHaveNoPathWhenTheSegmentsDoNotJoin(string json)
	{
		JsonLogicRule rule = Extended().Parse(json);

		Assert.Equal([new JsonLogicVariable(null, false)], rule.Variables);
		Assert.False(rule.ReadsDataDynamically);
	}

	[Fact]
	public void Variables_ShouldMarkTheValReadsInsideAnElementOperator()
	{
		JsonLogicRule rule = Extended().Parse("""{ "map": [{ "val": "items" }, { "val": "x" }] }""");

		Assert.Equal([new("items", false), new JsonLogicVariable("x", true)], rule.Variables);
	}

	// The last of several arms reads the failure, not the data.
	[Fact]
	public void Variables_ShouldTreatOnlyTheLastArmOfTryAsAnElementContext()
	{
		JsonLogicRule rule = Extended().Parse("""{ "try": [{ "val": "a" }, { "var": "b" }, { "val": "type" }] }""");

		Assert.Equal([new("a", false), new("b", false), new JsonLogicVariable("type", true)], rule.Variables);
	}

	[Fact]
	public void Variables_ShouldTreatASingleArmOfTryAsTheRule()
	{
		JsonLogicRule rule = Extended().Parse("""{ "try": [{ "val": "a" }] }""");

		Assert.Equal([new JsonLogicVariable("a", false)], rule.Variables);
	}

	// The engine has no sort operator yet, so the nodes are built by hand.
	[Fact]
	public void Variables_ShouldTreatTheKeyRuleOfSortAsAnElementContext()
	{
		LogicOperator sort = new("sort", 1, 3, (_, _) => default, IsExtension: true);
		OperationNode Read(string name)
			=> new(ExtensionOperators.Table["val"], "val", [new LiteralNode(LogicValue.From(name))], string.Empty);

		OperationNode rule = new(sort, "sort", [Read("items"), Read("ascending"), Read("key")], string.Empty);

		Assert.Equal([new("items", false), new("ascending", false), new JsonLogicVariable("key", true)], RuleAnalysis.Of(rule).Variables);
	}

	// Without the switch these names are free, and a custom operator that has one says nothing about the data.
	[Fact]
	public void Variables_ShouldNotTakeACustomOperatorForAnExtension()
	{
		TestOperator val = new("val", _ => null);
		TestOperator attempt = new("try", _ => null);
		JsonLogicEngine engine = new([val, attempt]);

		JsonLogicRule rule = engine.Parse("""{ "try": [{ "val": "a" }, { "var": "b" }] }""");

		Assert.Equal([new JsonLogicVariable("b", false)], rule.Variables);
	}

	#endregion
}
