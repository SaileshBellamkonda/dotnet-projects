// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Json.JmesPath;

/// <summary>
/// Tests that hostile expressions and documents are refused without ending the process: deep nesting, long chains and results that
/// grow out of proportion.
/// </summary>
/// <remarks>
/// <para>
/// A stack overflow cannot be caught, so an engine that recurses without a limit ends the whole test run in these tests.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HostileInputTests
{
	private const int VERY_DEEP = 100_000;

	/// <summary>
	/// An engine that accepts any expression length, so that only the other limits are left to refuse an expression.
	/// </summary>
	private static JmesPathEngine Unbounded => new(options: new() { MaxExpressionLength = int.MaxValue });

	private static string Repeat(string text, int count)
		=> string.Concat(Enumerable.Repeat(text, count));

	private static string Nest(string open, string inner, string close, int levels)
		=> Repeat(open, levels) + inner + Repeat(close, levels);

	/// <summary>
	/// Builds arrays inside one another from the innermost one outwards: adding to a node costs its own depth.
	/// </summary>
	private static JsonArray DeepArray(int levels)
	{
		JsonArray root = [];
		for (int level = 1; level < levels; level++)
		{
			root = new JsonArray(root);
		}

		return root;
	}

	private static void AssertLimitExceeded(Action action)
		=> Assert.Equal(JmesPathErrorType.LimitExceeded, Assert.Throws<JmesPathException>(action).ErrorType);

	/// <summary>
	/// Runs an action that may give a result or fail with the exception of the engine, and with nothing else.
	/// </summary>
	private static void AssertNoForeignException(Action action)
	{
		try
		{
			action();
		}
		catch (JmesPathException)
		{
			// A refusal is as good as a result here.
		}
	}

	[Theory]
	[InlineData("!", "a", "")]
	[InlineData("-", "a", "")]
	[InlineData("(", "a", ")")]
	[InlineData("[", "a", "]")]
	[InlineData("{k:", "a", "}")]
	[InlineData("not_null(", "a", ")")]
	[InlineData("a[?", "a", "]")]
	[InlineData("let $v = a in ", "$v", "")]
	[InlineData("map(&", "@", ", @)")]
	public void Parse_OfVeryDeepNesting_ShouldBeRefused(string open, string inner, string close)
	{
		string expression = Nest(open, inner, close, VERY_DEEP);

		AssertLimitExceeded(() => JmesPathExpression.Parse(expression));
		AssertLimitExceeded(() => Unbounded.Parse(expression));
	}

	[Theory]
	[InlineData("a", "|@")]
	[InlineData("a", ".a")]
	public void Evaluate_OfALongFlatChain_ShouldGiveItsResult(string first, string next)
	{
		string expression = first + Repeat(next, 4_000);

		Assert.Equal("null", JmesPathExpression.Parse(expression).EvaluateJson("{}"));
	}

	[Theory]
	[InlineData("a", "||a")]
	[InlineData("a", "&&a")]
	[InlineData("a", "+a")]
	[InlineData("a", "==a")]
	[InlineData("a", "[0]")]
	[InlineData("a", "[]")]
	[InlineData("a", "[*]")]
	[InlineData("a", ".*")]
	[InlineData("a", "[?a]")]
	public void Evaluate_OfALongChainOfOperators_ShouldEndWithAResultOrARefusal(string first, string next)
	{
		ArgumentNullException.ThrowIfNull(first);
		ArgumentNullException.ThrowIfNull(next);
		string expression = first + Repeat(next, (8_000 - first.Length) / next.Length);

		AssertNoForeignException(() => JmesPathExpression.Parse(expression).EvaluateJson("""{"a":1}"""));
	}

	[Theory]
	[InlineData("[", "]")]
	[InlineData("{\"a\":", "}")]
	public void Parse_OfAVeryDeepLiteral_ShouldBeRefused(string open, string close)
	{
		string expression = "`" + Nest(open, "1", close, VERY_DEEP) + "`";

		Assert.Throws<JmesPathException>(() => Unbounded.Parse(expression));
	}

	[Fact]
	public void EvaluateJson_OfAVeryDeepDocument_ShouldBeRefused()
	{
		JmesPathExpression expression = JmesPathExpression.Parse("@");

		Assert.ThrowsAny<JsonException>(() => expression.EvaluateJson(Nest("[", "1", "]", VERY_DEEP)));
	}

	[Fact]
	public void Evaluate_OfAVeryDeepNode_ShouldBeRefused()
	{
		JmesPathExpression expression = JmesPathExpression.Parse("@");
		JsonArray document = DeepArray(VERY_DEEP);

		AssertLimitExceeded(() => expression.Evaluate(document));
	}

	/// <summary>
	/// A lookup by index or by name in a document is linear in the document, so a projection that repeats it is paid for out of the work
	/// limit.
	/// </summary>
	[Theory]
	[InlineData("a[*].[$.a[-1]]")]
	[InlineData("a[*].[$.a[19999]]")]
	[InlineData("a[*].[$.o.k19999]")]
	public void Evaluate_OfALookupRepeatedOverALargeDocument_ShouldBeRefused(string expression)
	{
		string text = LargeDocument().ToJsonString();

		AssertLimitExceeded(() => JmesPathExpression.Parse(expression).EvaluateJson(text));
	}

	/// <summary>
	/// A single lookup of the last item or of a key at the end still costs next to nothing.
	/// </summary>
	[Fact]
	public void Evaluate_OfASingleLookupOverALargeDocument_ShouldGiveItsResult()
	{
		string text = LargeDocument().ToJsonString();

		Assert.Equal("{\"x\":19999}", JmesPathExpression.Parse("a[-1]").EvaluateJson(text));
		Assert.Equal("19999", JmesPathExpression.Parse("o.k19999").EvaluateJson(text));
	}

	private static JsonObject LargeDocument()
		=> new()
		{
			["a"] = new JsonArray([.. Enumerable.Range(0, 20_000).Select(index => (JsonNode?)new JsonObject { ["x"] = index })]),
			["o"] = new JsonObject(Enumerable.Range(0, 20_000).Select(index => KeyValuePair.Create($"k{index}", (JsonNode?)index))),
		};

	[Theory]
	[InlineData("[@, @]", "1", 40)]
	[InlineData("{a: @, b: @}", "1", 40)]
	[InlineData("join('', [@, @])", "\"xxxxxxxx\"", 40)]
	[InlineData("to_string([@, @])", "\"x\"", 40)]
	[InlineData("replace(@, 'x', 'xxxxxxxxxx')", "\"x\"", 12)]
	public void Evaluate_OfAResultThatKeepsGrowing_ShouldBeRefused(string step, string document, int times)
	{
		JmesPathExpression expression = JmesPathExpression.Parse(string.Join(" | ", Enumerable.Repeat(step, times)));

		AssertLimitExceeded(() => expression.EvaluateJson(document));
		AssertLimitExceeded(() => expression.Evaluate(JsonNode.Parse(document)));
	}

	[Theory]
	[InlineData("[*].[$]")]
	[InlineData("[*].[sort($)]")]
	[InlineData("map(&$, @)")]
	public void Evaluate_OfTheWholeDocumentForEachItem_ShouldBeRefused(string expression)
	{
		string document = "[" + string.Join(',', Enumerable.Range(0, 5_000)) + "]";

		AssertLimitExceeded(() => JmesPathExpression.Parse(expression).EvaluateJson(document));
	}

	[Theory]
	[InlineData("pad_left('a', `2000000000`)")]
	[InlineData("pad_right('a', `9223372036854775807`)")]
	[InlineData("pad_left('a', `1e300`)")]
	[InlineData("find_first('a', 'a', `1e300`)")]
	[InlineData("replace('a', 'a', 'b', `1e300`)")]
	[InlineData("split('a,b', ',', `1e300`)")]
	[InlineData("a[99999999999999999999]")]
	[InlineData("a[-99999999999999999999]")]
	[InlineData("a[0:99999999999999999999]")]
	[InlineData("a[::-99999999999999999999]")]
	[InlineData("a[-2147483648:2147483647:-2147483648]")]
	[InlineData("`1e400` * `1e400`")]
	[InlineData("abs(`1e400`)")]
	[InlineData("sum(`[1e400]`)")]
	[InlineData("ceil(`1e999999999`)")]
	[InlineData("`1e999999999` == `1e999999998`")]
	public void Evaluate_OfAnExtremeNumber_ShouldEndWithAResultOrARefusal(string expression)
	{
		AssertNoForeignException(() => JmesPathExpression.Parse(expression).EvaluateJson("""{"a":[1,2,3]}"""));
	}

	// The sizes are such that reading the value stays below the lowered limit (a unit for 64 characters, read twice by pow
	// and sqrt, or a unit for each item), so only what the function itself pays for refuses the call.
	[Theory]
	[InlineData("index_of(s, 'b')")]
	[InlineData("index_of(items, `-1`)")]
	[InlineData("round(n)")]
	[InlineData("round(`1`, places)")]
	[InlineData("pow(n, `1`)")]
	[InlineData("pow(`1`, n)")]
	[InlineData("sqrt(n)")]
	public void Evaluate_OfAFunctionWithLittleWork_ShouldBeRefused(string expression)
	{
		string text = new('a', 60_000);
		string number = "0." + new string('1', 60_000);
		string places = "1." + new string('0', 60_000);
		string document = $$"""{"s":"{{text}}","items":[{{string.Join(',', Enumerable.Range(0, 2_000))}}],"n":{{number}},"places":{{places}}}""";
		JmesPathEngine engine = new(options: new() { MaxWork = 2_500 });

		AssertLimitExceeded(() => engine.Parse(expression).EvaluateJson(document));
	}

	// As above: reading stays below the limit, so only what the function itself pays for refuses the call. type() keeps the
	// result out of the output, which is paid for by its size too.
	[Theory]
	[InlineData("type(unique(texts))")]
	[InlineData("type(unique(numbers))")]
	[InlineData("type(unique(named))")]
	[InlineData("type(chunk(items, `2000`))")]
	[InlineData("type(chunk(`[]`, places))")]
	[InlineData("type(range(`0`, `100000`))")]
	[InlineData("type(range(places, `2`))")]
	[InlineData("type(pick(object, `[]`))")]
	[InlineData("type(pick(`{}`, texts))")]
	[InlineData("type(omit(object, `[]`))")]
	[InlineData("type(flatten_deep(items))")]
	public void Evaluate_OfACollectionFunctionWithLittleWork_ShouldBeRefused(string expression)
	{
		string text = new('a', 60_000);
		string number = "0." + new string('1', 60_000);
		string places = "1." + new string('0', 60_000);
		string items = string.Join(',', Enumerable.Range(0, 2_000));
		string document = $$"""{"texts":["{{text}}"],"numbers":[{{number}}],"named":[{"{{text}}":1}],"object":{"{{text}}":1},"items":[{{items}}],"places":{{places}}}""";
		JmesPathEngine engine = new(options: new() { MaxWork = 2_500 });

		AssertLimitExceeded(() => engine.Parse(expression).EvaluateJson(document));
	}

	// Comparing every item with every other one would take some five thousand million units.
	[Fact]
	public void Unique_OfManyDistinctItems_ShouldTakeWorkInProportionToThem()
	{
		string document = "[" + string.Join(',', Enumerable.Range(0, 100_000)) + "]";
		JmesPathEngine engine = new(options: new() { MaxWork = 2_000_000 });

		Assert.Equal(document, engine.Parse("unique(@)").EvaluateJson(document));
	}

	// The document is given as text: System.Text.Json writes a JsonNode this deep with a call for each level.
	[Fact]
	public void FlattenDeep_OfAVeryDeepArray_ShouldNotExhaustTheStack()
	{
		string document = Nest("[", "1", "]", 50_000);
		JmesPathEngine engine = new(options: new() { MaxDocumentDepth = 100_000 });

		Assert.Equal("[1]", engine.Parse("flatten_deep(@)").EvaluateJson(document));
	}

	[Fact]
	public void FlattenDeep_OfADocumentOneLevelTooDeep_ShouldBeRefused()
	{
		JmesPathExpression expression = JmesPathExpression.Parse("flatten_deep(@)");

		AssertLimitExceeded(() => expression.Evaluate(DeepArray(65)));
	}
}
