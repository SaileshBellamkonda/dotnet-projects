// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Text.Json;

namespace GoldBull.Json.Logic;

public sealed partial class EngineTests
{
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
