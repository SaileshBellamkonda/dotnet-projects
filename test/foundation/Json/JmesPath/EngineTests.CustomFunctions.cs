// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Json.JmesPath;

public sealed partial class EngineTests
{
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
