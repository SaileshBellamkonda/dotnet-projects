// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Json.JmesPath;

/// <summary>
/// Tests parsing, evaluation guarantees and custom functions of <see cref="JmesPathEngine"/> and <see cref="JmesPathExpression"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EngineTests
{
	private const string DOCUMENT = """{"users":[{"name":"John","age":30},{"name":"Jane","age":25}]}""";

	private static JsonNode? Json(string json)
		=> JsonNode.Parse(json);

	private static string Text(JsonNode? node)
		=> node?.ToJsonString() ?? "null";

	private static JmesPathEngine With(params IJmesPathFunction[] functions)
		=> new(functions);

	private static string Run(JmesPathEngine engine, string expression, string document = DOCUMENT)
		=> engine.Parse(expression).EvaluateJson(document);

	/// <summary>
	/// A function that gives its one argument back.
	/// </summary>
	private static TestFunction Same()
		=> new("same", arguments => arguments[0]) { MinArguments = 1, MaxArguments = 1 };

	/// <summary>
	/// A function that keeps the items of an array for which its expression argument gives <c>true</c>, as <c>sort_by</c> takes one.
	/// </summary>
	private static TestFunction Keep()
		=> new(
			"keep",
			arguments =>
			{
				JsonArray kept = [];
				foreach (JsonNode? item in arguments[0]!.AsArray())
				{
					if (arguments.Apply(1, item?.DeepClone()) is JsonValue value && value.GetValueKind() is JsonValueKind.True)
					{
						kept.Add(item?.DeepClone());
					}
				}

				return kept;
			})
		{
			MinArguments = 2,
			MaxArguments = 2,
		};

	#region Parsing

	[Fact]
	public void Default_ShouldBeOneSharedInstance()
	{
		Assert.Same(JmesPathEngine.Default, JmesPathEngine.Default);
	}

	[Fact]
	public void Parse_WithNull_ShouldThrow()
	{
		Assert.Throws<ArgumentNullException>("expression", () => JmesPathExpression.Parse(null!));
		Assert.Throws<ArgumentNullException>("expression", () => JmesPathEngine.Default.Parse(null!));
		Assert.Throws<ArgumentNullException>("expression", () => JmesPathEngine.Default.TryParse(null!, out _, out _));
	}

	[Fact]
	public void TryParse_WithAValidExpression_ShouldGiveTheExpression()
	{
		bool parsed = JmesPathEngine.Default.TryParse("users[0].name", out JmesPathExpression? result, out JmesPathException? error);

		Assert.True(parsed);
		Assert.Null(error);
		Assert.Equal("\"John\"", result!.EvaluateJson(DOCUMENT));
	}

	[Theory]
	[InlineData("", JmesPathErrorType.Syntax)]
	[InlineData("users[", JmesPathErrorType.Syntax)]
	[InlineData("no_such_function(@)", JmesPathErrorType.UnknownFunction)]
	[InlineData("length(@, @)", JmesPathErrorType.InvalidArity)]
	public void TryParse_WithAnExpressionThatIsNotValid_ShouldGiveTheError(string expression, JmesPathErrorType errorType)
	{
		bool parsed = JmesPathEngine.Default.TryParse(expression, out JmesPathExpression? result, out JmesPathException? error);

		Assert.False(parsed);
		Assert.Null(result);
		Assert.Equal(errorType, error!.ErrorType);
		Assert.Equal(errorType, Assert.Throws<JmesPathException>(() => JmesPathExpression.Parse(expression)).ErrorType);
	}

	[Theory]
	[InlineData("a#", 1)]
	[InlineData("a..b", 2)]
	[InlineData("a b", 2)]
	public void Parse_WithASyntaxError_ShouldSayWhereItIs(string expression, int position)
	{
		JmesPathException error = Assert.Throws<JmesPathException>(() => JmesPathExpression.Parse(expression));

		Assert.Equal(position, error.Position);
	}

	[Theory]
	[InlineData("\0")]
	[InlineData("((((")]
	[InlineData("}}}}")]
	[InlineData("`")]
	[InlineData("'")]
	[InlineData("\"")]
	[InlineData("\\")]
	[InlineData("a[?")]
	[InlineData("let $")]
	[InlineData("&&&&")]
	[InlineData("\u00A7")]
	public void TryParse_WithText_ThatIsNoExpression_ShouldNeverThrow(string expression)
	{
		bool parsed = JmesPathEngine.Default.TryParse(expression, out _, out JmesPathException? error);

		Assert.False(parsed);
		Assert.NotNull(error);
	}

	#endregion

	#region Evaluation

	[Fact]
	public void Expression_ShouldBeUsableForManyDocuments()
	{
		JmesPathExpression expression = JmesPathExpression.Parse("a");

		Assert.Equal("1", expression.EvaluateJson("""{"a":1}"""));
		Assert.Equal("2", expression.EvaluateJson("""{"a":2}"""));
		Assert.Equal("null", expression.EvaluateJson("{}"));
	}

	[Fact]
	public void Expression_ShouldBeUsableFromManyThreadsAtOnce()
	{
		JmesPathExpression expression = JmesPathExpression.Parse("let $old = `26` in users[?age > $old].name");
		string[] results = new string[500];

		Parallel.For(0, results.Length, index => results[index] = expression.EvaluateJson(DOCUMENT));

		Assert.All(results, result => Assert.Equal("""["John"]""", result));
	}

	[Fact]
	public void Evaluate_OfANode_ShouldGiveADetachedCopy_AndLeaveTheDocumentAlone()
	{
		JsonNode document = Json(DOCUMENT)!;

		JsonNode? result = JmesPathExpression.Parse("users[0]").Evaluate(document);

		Assert.Null(result!.Parent);
		Assert.NotSame(document["users"]![0], result);
		result["name"] = "Changed";
		Assert.Equal(DOCUMENT, document.ToJsonString());
	}

	[Fact]
	public void Evaluate_OfTheCurrentNode_ShouldNotReturnTheDocumentItself()
	{
		JsonNode document = Json(DOCUMENT)!;

		JsonNode? result = JmesPathExpression.Parse("@").Evaluate(document);

		Assert.NotSame(document, result);
		Assert.Equal(DOCUMENT, Text(result));
	}

	[Fact]
	public void Evaluate_OfAnElement_ShouldGiveAResultThatOutlivesTheDocument()
	{
		JmesPathExpression expression = JmesPathExpression.Parse("users[*].name");
		JsonNode? result;
		using (JsonDocument document = JsonDocument.Parse(DOCUMENT))
		{
			result = expression.Evaluate(document.RootElement);
		}

		Assert.Equal("""["John","Jane"]""", Text(result));
	}

	[Fact]
	public void Evaluate_WhenNothingMatches_ShouldGiveNull()
	{
		using JsonDocument document = JsonDocument.Parse(DOCUMENT);
		JmesPathExpression expression = JmesPathExpression.Parse("groups");

		Assert.Null(expression.Evaluate(document.RootElement));
		Assert.Null(expression.Evaluate(Json(DOCUMENT)));
	}

	[Fact]
	public void Evaluate_OfANullDocument_ShouldReadTheJsonValueNull()
	{
		Assert.Equal("[null]", Text(JmesPathExpression.Parse("[@]").Evaluate((JsonNode?)null)));
		Assert.Equal("\"null\"", Text(JmesPathExpression.Parse("type(@)").Evaluate((JsonNode?)null)));
	}

	[Fact]
	public void EvaluateJson_WithNull_ShouldThrow()
	{
		Assert.Throws<ArgumentNullException>("json", () => JmesPathExpression.Parse("a").EvaluateJson(null!));
	}

	[Fact]
	public void EvaluateJson_WithTextThatIsNoJson_ShouldThrowForTheDocument()
	{
		JmesPathExpression expression = JmesPathExpression.Parse("a");

		Assert.ThrowsAny<JsonException>(() => expression.EvaluateJson("{"));
	}

	[Fact]
	public void Evaluate_OfADocumentThatIsTooDeep_ShouldBeRefused()
	{
		JmesPathExpression expression = new JmesPathEngine(options: new() { MaxDocumentDepth = 3 }).Parse("@");
		using JsonDocument document = JsonDocument.Parse("[[[[1]]]]");

		Assert.Equal("[[[1]]]", Text(expression.Evaluate(Json("[[[1]]]"))));
		Assert.Equal(JmesPathErrorType.LimitExceeded, Assert.Throws<JmesPathException>(() => expression.Evaluate(Json("[[[[1]]]]"))).ErrorType);
		Assert.Equal(JmesPathErrorType.LimitExceeded, Assert.Throws<JmesPathException>(() => expression.Evaluate(document.RootElement)).ErrorType);
	}

	[Fact]
	public void Evaluate_ShouldCountTheWorkOfEachEvaluationOnItsOwn()
	{
		JmesPathExpression expression = new JmesPathEngine(options: new() { MaxWork = 200 }).Parse("users[*].name");

		for (int run = 0; run < 100; run++)
		{
			Assert.Equal("""["John","Jane"]""", expression.EvaluateJson(DOCUMENT));
		}
	}

	#endregion

	#region Custom functions

	[Theory]
	[InlineData("")]
	[InlineData("length")]
	[InlineData("sort_by")]
	[InlineData("upper")]
	public void Engine_WithAFunctionNameThatCannotBeUsed_ShouldThrow(string name)
	{
		TestFunction function = new(name, _ => null);

		Assert.Throws<ArgumentException>(() => With(function));
	}

	[Fact]
	public void Engine_WithAFunctionNameUsedTwice_ShouldThrow()
	{
		Assert.Throws<ArgumentException>(() => With(Same(), Same()));
	}

	[Fact]
	public void CustomFunction_ShouldBeCalledWithTheValuesOfItsArguments()
	{
		Assert.Equal("30", Run(With(Same()), "same(users[0].age)"));
		Assert.Equal("""["John","Jane"]""", Run(With(Same()), "same(users[*].name)"));
		Assert.Equal("""["John","Jane"]""", Run(With(Same()), "users[*].same(name)"));
		Assert.Equal("null", Run(With(Same()), "same(zz)"));
	}

	[Fact]
	public void CustomFunction_ShouldNotBeKnownToTheDefaultEngine()
	{
		_ = With(Same());

		Assert.False(JmesPathEngine.Default.TryParse("same(@)", out _, out JmesPathException? error));
		Assert.Equal(JmesPathErrorType.UnknownFunction, error.ErrorType);
	}

	[Theory]
	[InlineData("same()")]
	[InlineData("same(@, @)")]
	[InlineData("false && same()")]
	public void CustomFunction_WithAWrongNumberOfArguments_ShouldBeRefusedWhenParsing(string expression)
	{
		JmesPathException error = Assert.Throws<JmesPathException>(() => With(Same()).Parse(expression));

		Assert.Equal(JmesPathErrorType.InvalidArity, error.ErrorType);
	}

	[Fact]
	public void CustomFunction_ShouldRunAnExpressionArgument()
	{
		Assert.Equal("""[{"name":"John","age":30}]""", Run(With(Keep()), "keep(users, &age > `26`)"));
		Assert.Equal("""["Jane"]""", Run(With(Keep()), "keep(users, &age < `26`)[*].name"));
	}

	[Fact]
	public void CustomFunction_ShouldSeeVariablesAndTheRootInAnExpressionArgument()
	{
		const string DOCUMENT_WITH_LIMIT = """{"limit":26,"users":[{"age":30},{"age":25}]}""";

		Assert.Equal("""[{"age":30}]""", Run(With(Keep()), "keep(users, &age > $.limit)", DOCUMENT_WITH_LIMIT));
		Assert.Equal("""[{"age":30}]""", Run(With(Keep()), "let $l = limit in keep(users, &age > $l)", DOCUMENT_WITH_LIMIT));
	}

	[Fact]
	public void CustomFunction_ShouldSeeItsArgumentsAsTheyAre()
	{
		List<string> seen = [];
		TestFunction probe = new(
			"probe",
			arguments =>
			{
				seen.Add($"count {arguments.Count}");
				for (int index = 0; index < arguments.Count; index++)
				{
					seen.Add(arguments.IsExpression(index) ? "expression" : $"value {Text(arguments[index])} parent {arguments[index]?.Parent is not null}");
				}

				return null;
			});

		Run(With(probe), "probe(users[0].name, &age)");

		Assert.Equal(["count 2", "value \"John\" parent False", "expression"], seen);
	}

	[Fact]
	public void CustomFunction_ReadingAnExpressionArgumentAsAValue_ShouldBeRefused()
	{
		TestFunction function = new("read", arguments => arguments[0]);

		JmesPathException error = Assert.Throws<JmesPathException>(() => Run(With(function), "read(&@)"));

		Assert.Equal(JmesPathErrorType.InvalidType, error.ErrorType);
	}

	[Fact]
	public void CustomFunction_RunningAValueArgumentAsAnExpression_ShouldBeRefused()
	{
		TestFunction function = new("apply", arguments => arguments.Apply(0, null));

		JmesPathException error = Assert.Throws<JmesPathException>(() => Run(With(function), "apply(@)"));

		Assert.Equal(JmesPathErrorType.InvalidType, error.ErrorType);
	}

	[Theory]
	[InlineData(-1)]
	[InlineData(1)]
	public void CustomFunction_ReadingAnArgumentThatDoesNotExist_ShouldThrow(int index)
	{
		List<string> thrown = [];
		TestFunction function = new(
			"probe",
			arguments =>
			{
				try
				{
					_ = arguments[index];
				}
				catch (ArgumentOutOfRangeException)
				{
					thrown.Add("value");
				}

				try
				{
					_ = arguments.IsExpression(index);
				}
				catch (ArgumentOutOfRangeException)
				{
					thrown.Add("kind");
				}

				try
				{
					_ = arguments.Apply(index, null);
				}
				catch (ArgumentOutOfRangeException)
				{
					thrown.Add("apply");
				}

				return null;
			});

		Run(With(function), "probe(@)");

		Assert.Equal(["value", "kind", "apply"], thrown);
	}

	[Fact]
	public void CustomFunction_ThatRefusesItsArguments_ShouldPassItsErrorOn()
	{
		TestFunction function = new("refuse", _ => throw new JmesPathException("No.") { ErrorType = JmesPathErrorType.InvalidValue });

		JmesPathException error = Assert.Throws<JmesPathException>(() => Run(With(function), "refuse()"));

		Assert.Equal(JmesPathErrorType.InvalidValue, error.ErrorType);
	}

	[Theory]
	[InlineData("fail()")]
	[InlineData("users[*].fail()")]
	[InlineData("map(&fail(), users)")]
	public void CustomFunction_ThatThrowsAnyOtherException_ShouldHaveItWrapped(string expression)
	{
		InvalidOperationException cause = new("Broken.");
		TestFunction function = new("fail", _ => throw cause);

		JmesPathException error = Assert.Throws<JmesPathException>(() => Run(With(function), expression));

		Assert.Equal(JmesPathErrorType.InvalidValue, error.ErrorType);
		Assert.Same(cause, error.InnerException);
	}

	[Fact]
	public void CustomFunction_ThatIsCancelled_ShouldPassTheCancellationOn()
	{
		OperationCanceledException cancellation = new("Cancelled.");
		TestFunction function = new("cancel", _ => throw cancellation);

		OperationCanceledException thrown = Assert.Throws<OperationCanceledException>(() => Run(With(function), "cancel()"));

		Assert.Same(cancellation, thrown);
	}

	[Fact]
	public void CustomFunction_ReturningTheSameNodeEveryTime_ShouldNotHaveItTaken()
	{
		JsonObject shared = new() { ["a"] = 1 };
		TestFunction function = new("shared", _ => shared);

		string result = Run(With(function), "[shared(), shared()]");

		Assert.Equal("""[{"a":1},{"a":1}]""", result);
		Assert.Null(shared.Parent);
	}

	[Fact]
	public void CustomFunction_ReturningMoreThanTheWorkLimit_ShouldBeRefused()
	{
		TestFunction function = new("many", _ => new JsonArray([.. Enumerable.Range(0, 1_000).Select(item => (JsonNode?)JsonValue.Create(item))]));
		JmesPathEngine engine = new([function], new() { MaxWork = 100 });

		JmesPathException error = Assert.Throws<JmesPathException>(() => Run(engine, "many()"));

		Assert.Equal(JmesPathErrorType.LimitExceeded, error.ErrorType);
	}

	[Fact]
	public void CustomFunction_RunningAnExpressionOverAndOver_ShouldBeStoppedByTheWorkLimit()
	{
		TestFunction function = new(
			"repeat",
			arguments =>
			{
				for (int run = 0; run < 1_000_000; run++)
				{
					arguments.Apply(0, null);
				}

				return null;
			});
		JmesPathEngine engine = new([function], new() { MaxWork = 100 });

		JmesPathException error = Assert.Throws<JmesPathException>(() => Run(engine, "repeat(&@)"));

		Assert.Equal(JmesPathErrorType.LimitExceeded, error.ErrorType);
	}

	#endregion

	/// <summary>
	/// A custom function whose behaviour a test supplies.
	/// </summary>
	/// <param name="name">The function name.</param>
	/// <param name="body">What the function computes.</param>
	internal sealed class TestFunction(string name, TestFunction.Body body) : IJmesPathFunction
	{
		/// <summary>
		/// Computes the value of one call of the function.
		/// </summary>
		/// <param name="arguments">The arguments of the call.</param>
		/// <returns>The value.</returns>
		internal delegate JsonNode? Body(JmesPathArguments arguments);

		public string Name => name;

		public int MinArguments { get; init; }

		public int MaxArguments { get; init; } = int.MaxValue;

		public JsonNode? Evaluate(JmesPathArguments arguments)
			=> body(arguments);
	}
}
