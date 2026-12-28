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
public sealed partial class EngineTests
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

	// Under one limit of 200 units each of these evaluations fits on its own, so only their sum can pass it
	[Fact]
	public void EvaluationSession_CountsTheWorkOfAllEvaluationsTogether()
	{
		JmesPathExpression expression = new JmesPathEngine(options: new() { MaxWork = 200 }).Parse("users[*].name");
		using JsonDocument document = JsonDocument.Parse("""{"users":[{"name":"a"},{"name":"b"},{"name":"c"},{"name":"d"},{"name":"e"}]}""");
		JmesPathEvaluationSession session = new(document.RootElement);

		Assert.NotNull(session.Evaluate(expression));
		JmesPathException failure = Assert.Throws<JmesPathException>(() =>
		{
			for (int count = 0; count < 100; count++)
			{
				_ = session.Evaluate(expression);
			}
		});

		Assert.Equal(JmesPathErrorType.LimitExceeded, failure.ErrorType);
		Assert.Throws<JmesPathException>(() => session.Evaluate(expression));
		Assert.NotNull(expression.Evaluate(document.RootElement));
	}
}
