// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text.Json;

namespace GoldBull.Json.Logic;

/// <summary>
/// Tests parsing, rule analysis, evaluation guarantees and custom operators of <see cref="JsonLogicEngine"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EngineTests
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

	#endregion

	#region Custom operators

	[Theory]
	[InlineData("twice")]
	[InlineData("double")]
	public void CustomOperator_ShouldBeEvaluatedUnderItsNameAndAliases(string name)
	{
		JsonLogicEngine engine = new([Twice()]);

		Assert.True(engine.IsOperator(name));
		Assert.Equal("4", Text(engine.Apply(Json($$"""{ "{{name}}": [2] }"""))));
	}

	[Fact]
	public void CustomOperator_ShouldBeReportedUnderItsName_WhenWrittenAsAnAlias()
	{
		Assert.Equal(["twice"], new JsonLogicEngine([Twice()]).Parse("""{ "double": [2] }""").Operators);
	}

	[Fact]
	public void CustomOperator_ShouldNotBeKnownToTheDefaultEngine()
	{
		_ = new JsonLogicEngine([Twice()]);

		Assert.False(JsonLogicEngine.Default.IsOperator("twice"));
		Assert.Throws<JsonLogicException>(() => JsonLogic.Parse("""{ "twice": [2] }"""));
	}

	[Fact]
	public void CustomOperator_ShouldTakeASingleArgumentWithoutAnArray()
	{
		Assert.Equal("4", Text(new JsonLogicEngine([Twice()]).Apply(Json("""{ "twice": 2 }"""))));
	}

	[Theory]
	[InlineData("""{ "twice": [] }""")]
	[InlineData("""{ "twice": [1, 2] }""")]
	public void CustomOperator_ShouldHaveItsArityCheckedAtParse(string rule)
	{
		JsonLogicEngine engine = new([Twice()]);

		JsonLogicException error = Assert.Throws<JsonLogicException>(() => engine.Parse(rule));

		Assert.Equal("twice", error.Operator);
	}

	[Fact]
	public void CustomOperator_ShouldEvaluateOnlyTheArgumentsItReads()
	{
		TestOperator first = new("first", arguments => arguments[0]);

		Assert.Equal("1", Text(new JsonLogicEngine([first]).Apply(Json($$"""{ "first": [1, {{OVERFLOW}}] }"""))));
	}

	[Fact]
	public void CustomOperator_ShouldReadArgumentsAgainstTheCurrentData()
	{
		JsonLogicEngine engine = new([Twice()]);

		JsonNode? result = engine.Apply(
			Json("""{ "map": [{ "var": "items" }, { "twice": [{ "var": "n" }] }] }"""),
			Json("""{ "items": [{ "n": 1 }, { "n": 2 }] }"""));

		Assert.Equal("[2,4]", Text(result));
	}

	[Fact]
	public void CustomOperator_ShouldCountItsArgumentsAndCheckTheirPositions()
	{
		TestOperator probe = new("probe", arguments =>
		{
			try
			{
				_ = arguments[arguments.Count];
				return "no error";
			}
			catch (ArgumentOutOfRangeException)
			{
				return arguments.Count;
			}
		});

		Assert.Equal("2", Text(new JsonLogicEngine([probe]).Apply(Json("""{ "probe": [1, 2] }"""))));
	}

	[Fact]
	public void CustomOperator_ShouldNotSeeTheDataUnlessItSaysItReadsIt()
	{
		TestOperator probe = new("probe", arguments =>
		{
			JsonArray refused = [];
			try
			{
				_ = arguments.Data;
			}
			catch (JsonLogicException)
			{
				refused.Add((JsonNode)"data");
			}

			try
			{
				_ = arguments.Evaluate(0, null);
			}
			catch (JsonLogicException)
			{
				refused.Add((JsonNode)"evaluate");
			}

			return refused;
		});

		Assert.Equal("""["data","evaluate"]""", Text(new JsonLogicEngine([probe]).Apply(Json("""{ "probe": [1] }"""))));
	}

	[Fact]
	public void CustomOperator_ThatReadsData_ShouldGetACopyOfTheCurrentData()
	{
		TestOperator current = new("current", arguments => arguments.Data) { ReadsData = true };
		JsonNode data = Json("""{ "items": [{ "n": 1 }] }""")!;

		JsonNode? result = new JsonLogicEngine([current]).Apply(Json("""{ "map": [{ "var": "items" }, { "current": [] }] }"""), data);

		Assert.Equal("""[{"n":1}]""", Text(result));
		result![0]!["n"] = 2;
		Assert.Equal("""{"items":[{"n":1}]}""", Text(data));
	}

	[Fact]
	public void CustomOperator_ThatReadsData_ShouldEvaluateAnArgumentAgainstOtherData()
	{
		TestOperator with = new("with", arguments => arguments.Evaluate(1, arguments[0])) { ReadsData = true };

		JsonNode? result = new JsonLogicEngine([with]).Apply(
			Json("""{ "with": [{ "var": "other" }, { "var": "a" }] }"""),
			Json("""{ "a": 1, "other": { "a": 5 } }"""));

		Assert.Equal("5", Text(result));
	}

	[Fact]
	public void CustomOperator_ThatReadsData_ShouldMakeTheRuleReadDataDynamically()
	{
		TestOperator current = new("current", arguments => arguments.Data) { ReadsData = true };
		JsonLogicEngine engine = new([current, Twice()]);

		Assert.True(engine.Parse("""{ "!!": [{ "current": [] }] }""").ReadsDataDynamically);
		Assert.False(engine.Parse("""{ "twice": [1] }""").ReadsDataDynamically);
	}

	[Fact]
	public void CustomOperator_ThatThrows_ShouldRaiseJsonLogicExceptionWithTheCause()
	{
		InvalidOperationException cause = new("broken");
		TestOperator broken = new("broken", _ => throw cause);

		JsonLogicException error = Assert.Throws<JsonLogicException>(() => new JsonLogicEngine([broken]).Apply(Json("""{ "broken": [] }""")));

		Assert.Equal("broken", error.Operator);
		Assert.Same(cause, error.InnerException);
	}

	[Fact]
	public void CustomOperator_ThatRaisesJsonLogicException_ShouldKeepItsMessage()
	{
		TestOperator refuses = new("refuses", _ => throw new JsonLogicException("not this value"));

		JsonLogicException error = Assert.Throws<JsonLogicException>(() => new JsonLogicEngine([refuses]).Apply(Json("""{ "refuses": [] }""")));

		Assert.Equal("not this value", error.Message);
	}

	[Fact]
	public void CustomOperator_ThatIsCancelled_ShouldRaiseTheCancellation()
	{
		TestOperator cancelled = new("cancelled", _ => throw new OperationCanceledException());

		Assert.Throws<OperationCanceledException>(() => new JsonLogicEngine([cancelled]).Apply(Json("""{ "cancelled": [] }""")));
	}

	[Theory]
	[InlineData("same", "", "same", "")]
	[InlineData("one", "", "two", "one")]
	[InlineData("one", "one", "two", "")]
	[InlineData("var", "", "two", "")]
	[InlineData("add", "", "two", "")]
	[InlineData("one", "==", "two", "")]
	public void Engine_ShouldRefuseANameThatIsTaken(string first, string firstAlias, string second, string secondAlias)
	{
		static TestOperator Named(string name, string alias)
			=> new(name, _ => null) { Aliases = alias.Length == 0 ? [] : [alias] };

		Assert.Throws<ArgumentException>(() => new JsonLogicEngine([Named(first, firstAlias), Named(second, secondAlias)]));
	}

	[Fact]
	public void Engine_ShouldRefuseAnEmptyNameOrAlias()
	{
		Assert.Throws<ArgumentException>(() => new JsonLogicEngine([new TestOperator(string.Empty, _ => null)]));
		Assert.Throws<ArgumentException>(() => new JsonLogicEngine([new TestOperator("named", _ => null) { Aliases = [string.Empty] }]));
	}

	[Fact]
	public void Engine_ShouldNotSeeLaterChangesToTheOperatorList()
	{
		List<IJsonLogicOperator> operators = [Twice()];
		JsonLogicEngine engine = new(operators);

		operators.Clear();

		Assert.True(engine.IsOperator("twice"));
	}

	#endregion

	#region Log

	/// <summary>
	/// Gets the cases of the log operator.
	/// </summary>
	public static TheoryData<string, string> LogCases => JsonLogicCases.Rows("Log");

	[Theory]
	[MemberData(nameof(LogCases))]
	public void Log_ShouldBehaveAsTheCaseFileSays(string file, string description)
		=> JsonLogicCases.Verify(file, description);

	[Fact]
	public void Log_ShouldReceiveTheValueTheRulePasses()
	{
		List<string> written = [];
		JsonLogicEngine engine = new(options: new() { Log = value => written.Add(Text(value)) });

		JsonNode? result = engine.Apply(Json("""{ "log": { "var": "a" } }"""), Json("""{ "a": "x" }"""));

		Assert.Equal("\"x\"", Text(result));
		Assert.Equal(["\"x\""], written);
	}

	[Fact]
	public void Log_ShouldBeSilentWithoutADelegate()
	{
		Assert.Equal("1", Text(new JsonLogicEngine().Apply(Json("""{ "log": 1 }"""))));
	}

	[Fact]
	public void Log_WithoutADelegate_ShouldNotConvertTheValue()
	{
		JsonLogicEngine engine = new(options: new() { MaxWork = 100 });
		JsonObject data = new() { ["items"] = new JsonArray([.. Enumerable.Range(0, 10_000).Select(index => (JsonNode?)JsonValue.Create(index))]) };

		Assert.Equal("true", Text(engine.Apply(Json("""{ "!!": [{ "log": { "var": "items" } }] }"""), data)));
	}

	[Fact]
	public void Log_WhenTheDelegateThrows_ShouldWrapTheExceptionLikeACustomOperator()
	{
		JsonLogicEngine engine = new(options: new() { Log = _ => throw new IOException("the sink is gone") });

		JsonLogicException exception = Assert.Throws<JsonLogicException>(() => engine.Apply(Json("""{ "log": 1 }""")));

		Assert.IsType<IOException>(exception.InnerException);
	}

	[Fact]
	public void Log_WhenTheDelegateThrowsAJsonLogicException_ShouldKeepItsMessage()
	{
		JsonLogicEngine engine = new(options: new() { Log = _ => throw new JsonLogicException("no") });

		JsonLogicException exception = Assert.Throws<JsonLogicException>(() => engine.Apply(Json("""{ "log": 1 }""")));

		Assert.Equal("no", exception.Message);
		Assert.Null(exception.InnerException);
	}

	[Fact]
	public void Log_WhenTheDelegateIsCancelled_ShouldNotWrapTheCancellation()
	{
		JsonLogicEngine engine = new(options: new() { Log = _ => throw new OperationCanceledException() });

		_ = Assert.Throws<OperationCanceledException>(() => engine.Apply(Json("""{ "log": 1 }""")));
	}

	#endregion
}
