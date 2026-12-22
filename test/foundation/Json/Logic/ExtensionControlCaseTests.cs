// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic;

/// <summary>
/// Runs the cases for <c>try</c> and <c>throw</c>, and checks what a case file cannot: arm order, messages and limits.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ExtensionControlCaseTests
{
	/// <summary>
	/// Gets the cases this class runs.
	/// </summary>
	public static TheoryData<string, string> Cases => JsonLogicCases.Rows("ExtensionControl");

	[Theory]
	[MemberData(nameof(Cases))]
	public void Case_BehavesAsTheCaseFileSays(string file, string description)
		=> JsonLogicCases.Verify(file, description);

	private static JsonLogicEngine Engine(int maxWork = 1_000_000, int maxDepth = 64, params IJsonLogicOperator[] operators)
		=> new(operators, new() { EnableExtensions = true, MaxWork = maxWork, MaxDepth = maxDepth, MaxNodes = 100_000 });

	private static JsonObject Operation(string name, params JsonNode?[] arguments)
		=> new() { [name] = new JsonArray(arguments) };

	[Theory]
	[InlineData("""{"try":[1,{"tick":[]}]}""", 0)]
	[InlineData("""{"try":[{"throw":"x"},2,{"tick":[]}]}""", 0)]
	[InlineData("""{"try":[{"throw":"x"},{"tick":[]},{"tick":[]}]}""", 1)]
	public void Try_ShouldNotEvaluateTheArmsAfterTheFirstThatDoesNotFail(string rule, int expected)
	{
		int ticks = 0;
		JsonLogicEngine engine = Engine(operators: new TestOperator("tick", _ => ++ticks));

		_ = engine.Parse(rule).Evaluate();

		Assert.Equal(expected, ticks);
	}

	[Fact]
	public void Try_ShouldGiveTheMessageOfAnEngineFailureAsType()
	{
		const string OVERFLOW = """{"*":[10000000000000000000000000000,100]}""";
		JsonLogicRule unguarded = Engine().Parse(OVERFLOW);
		JsonLogicException failure = Assert.Throws<JsonLogicException>(() => unguarded.Evaluate());

		JsonNode? type = Engine().Parse($$"""{"try":[{{OVERFLOW}},{"val":"type"}]}""").Evaluate();

		Assert.Equal(failure.Message, type!.GetValue<string>());
	}

	[Theory]
	[InlineData("""{"throw":"boom"}""", "boom")]
	[InlineData("""{"try":[{"throw":"a"},{"throw":"b"}]}""", "b")]
	public void Throw_WhenNothingCatchesIt_ShouldCarryTheText(string rule, string message)
	{
		JsonLogicRule parsed = Engine().Parse(rule);

		JsonLogicException exception = Assert.Throws<JsonLogicException>(() => parsed.Evaluate());

		Assert.Equal(message, exception.Message);
		Assert.Equal("throw", exception.Operator);
	}

	#region Limits, which try never catches

	[Fact]
	public void Try_ShouldNotCatchTheWorkLimit()
	{
		JsonLogicRule rule = Engine(maxWork: 100).Parse("""{"try":[{"map":[{"var":"a"},{"val":[]}]},"fallback"]}""");
		JsonObject data = new() { ["a"] = new JsonArray([.. Enumerable.Range(0, 200).Select(number => (JsonNode)number)]) };

		JsonLogicException exception = Assert.Throws<JsonLogicException>(() => rule.Evaluate(data));

		// A spent budget fails every later arm too, so the place tells whether the first failure got through.
		Assert.StartsWith("/try/0", exception.Path, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("""{"try":[{"toUpperCase":{"var":"long"}},"fallback"]}""")]
	[InlineData("""{"try":[{"throw":{"var":"long"}},"fallback"]}""")]
	[InlineData("""{"try":[{"replace":[{"var":"short"},"a",{"var":"short"}]},"fallback"]}""")]
	public void Try_ShouldNotCatchATextLimit(string json)
	{
		JsonLogicRule rule = Engine(maxWork: 10_000_000).Parse(json);
		JsonObject data = new()
		{
			["long"] = new string('a', JsonLogicTextTransforms.MAX_TEXT_LENGTH + 1),
			["short"] = new string('a', 2_000),
		};

		JsonLogicException exception = Assert.Throws<JsonLogicException>(() => rule.Evaluate(data));

		Assert.Contains("limit", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void Try_ShouldNotCatchTheTimeLimitOfARegularExpression()
	{
		JsonLogicRule rule = Engine().Parse("""{"try":[{"~=":[{"var":"input"},"^(a|aa)+$"]},"fallback"]}""");
		JsonObject data = new() { ["input"] = new string('a', 60) + "!" };

		JsonLogicException exception = Assert.Throws<JsonLogicException>(() => rule.Evaluate(data));

		Assert.Contains("did not finish", exception.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void Try_ShouldNotCatchAStackThatRunsOut()
	{
		const int DEPTH = 2_000;
		JsonNode deep = true;
		for (int level = 0; level < DEPTH; level++)
		{
			deep = new JsonObject { ["!"] = deep };
		}

		JsonLogicEngine engine = Engine(maxDepth: DEPTH * 2);
		JsonNode guarded = Operation("try", deep, "fallback");

		// The rule is parsed with room to spare and evaluated on a thread that has too little for it.
		JsonLogicRule rule = OnThread(16 * 1024 * 1024, () => engine.Parse(guarded));
		JsonLogicException exception = Assert.Throws<JsonLogicException>(() => OnThread(256 * 1024, () => rule.Evaluate()));

		Assert.IsType<InsufficientExecutionStackException>(exception.InnerException);
	}

	// What a custom operator or the log delegate throws is wrapped, and these two still say that a limit was reached.
	[Theory]
	[InlineData(typeof(OutOfMemoryException))]
	[InlineData(typeof(RegexMatchTimeoutException))]
	public void Try_ShouldNotCatchALimitThatACustomOperatorThrows(Type type)
	{
		TestOperator boom = new("boom", _ => throw (Exception)Activator.CreateInstance(type)!);
		JsonLogicRule rule = Engine(operators: boom).Parse("""{"try":[{"boom":[]},"fallback"]}""");

		JsonLogicException exception = Assert.Throws<JsonLogicException>(() => rule.Evaluate());

		Assert.IsType(type, exception.InnerException);
	}

	[Theory]
	[InlineData(typeof(OutOfMemoryException))]
	[InlineData(typeof(RegexMatchTimeoutException))]
	public void Try_ShouldNotCatchALimitThatTheLogDelegateThrows(Type type)
	{
		JsonLogicEngine engine = new(options: new() { EnableExtensions = true, Log = _ => throw (Exception)Activator.CreateInstance(type)! });
		JsonLogicRule rule = engine.Parse("""{"try":[{"log":1},"fallback"]}""");

		JsonLogicException exception = Assert.Throws<JsonLogicException>(() => rule.Evaluate());

		Assert.IsType(type, exception.InnerException);
	}

	private static T OnThread<T>(int stackSize, Func<T> body)
	{
		T result = default!;
		ExceptionDispatchInfo? failure = null;
		Thread thread = new(
			() =>
			{
				try
				{
					result = body();
				}
				catch (JsonLogicException exception)
				{
					failure = ExceptionDispatchInfo.Capture(exception);
				}
			},
			stackSize);
		thread.Start();
		thread.Join();
		failure?.Throw();
		return result;
	}

	#endregion
}
