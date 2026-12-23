// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.JmesPath.Internal;

namespace GoldBull.Json.JmesPath;

/// <summary>
/// Tests what <see cref="JmesPathExpression.Analysis"/> reports about an expression.
/// </summary>
/// <remarks>
/// <para>
/// The three members and their rules are a decision of this repository. The node counts are derived by hand from the node
/// types of the syntax tree: one for every node, including each <c>@</c> the parser supplies; none for parentheses, hash
/// keys, variable names and slice bounds.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ExpressionAnalysisTests
{
	private static readonly JmesPathEngine Engine = new([new EngineTests.TestFunction("custom", _ => JsonValue.Create(1))]);

	private static JmesPathAnalysis Analyze(string expression)
		=> Engine.Parse(expression).Analysis;

	// Nothing reads the document.
	[Theory]
	[InlineData("'raw'")]
	[InlineData("`[1,2]`")]
	[InlineData("[`1`, 'a']")]
	[InlineData("{a: `1`, b: 'x'}")]
	[InlineData("abs(`-1`)")]
	[InlineData("length('abc')")]
	[InlineData("map(&abs(@), `[1,-2]`)")]
	[InlineData("sort_by(`[{\"a\":2},{\"a\":1}]`, &a)")]
	[InlineData("let $x = `1` in [$x, $x]")]
	[InlineData("`{\"a\":1}`.a")]
	[InlineData("`[{\"a\":1}]`[*].a")]
	[InlineData("`[1,2]`[0]")]
	[InlineData("`[1,2]`[1:]")]
	[InlineData("`[[1],[2]]`[]")]
	[InlineData("`{\"a\":1}`.*")]
	[InlineData("`[1,2]`[?@ > `1`]")]
	[InlineData("`[1,2]`[*] | [0]")]
	[InlineData("`[3,1]` | sort(@)")]
	[InlineData("!`true` || -`1` > `0` && 'a' == 'b'")]
	[InlineData("`1` + `2` * `3`")]
	// A binding does not see the ones before it, so $x is not bound here: the evaluation fails, on every document alike.
	[InlineData("let $x = `1`, $y = $x in $y")]
	public void IsConstant_WithoutReadingTheDocument_ShouldBeTrue(string expression)
		=> Assert.True(Analyze(expression).IsConstant);

	[Theory]
	[InlineData("a")]
	[InlineData("@")]
	[InlineData("$")]
	[InlineData("a[0]")]
	[InlineData("[0]")]
	[InlineData("*")]
	[InlineData("[*]")]
	[InlineData("[]")]
	[InlineData("a[?b]")]
	[InlineData("sort_by(a, &b)")]
	[InlineData("length(@)")]
	[InlineData("[`1`, a]")]
	[InlineData("{a: `1`, b: b}")]
	[InlineData("a.['x']")] // A multiselect after a step is null when the step before it gave null.
	[InlineData("a | `1`")] // The first stage reads the document.
	[InlineData("`1` | $")]
	[InlineData("`[1]`[?$.a]")]
	[InlineData("`[1]`[*].[$]")]
	[InlineData("map(&$.a, `[1]`)")]
	[InlineData("map(&@, a)")]
	[InlineData("`true` && a")]
	[InlineData("`false` || a")]
	[InlineData("`1` + a")]
	[InlineData("a == `1`")]
	[InlineData("!a")]
	[InlineData("-a")]
	[InlineData("+a")]
	[InlineData("let $x = a in $x")]
	[InlineData("let $x = `1` in a")]
	[InlineData("let $x = a in `1`")]
	[InlineData("let $x = a in map(&$x, `[1]`)")]
	// The inner $y reads the outer $x, not the one bound beside it.
	[InlineData("let $x = a in let $x = `1`, $y = $x in $y")]
	[InlineData("custom()")]
	[InlineData("custom(`1`)")]
	[InlineData("custom(&`1`)")]
	[InlineData("abs(custom(`1`))")]
	public void IsConstant_WhenTheDocumentIsRead_ShouldBeFalse(string expression)
		=> Assert.False(Analyze(expression).IsConstant);

	[Theory]
	[InlineData("a.b", new string[0])]
	[InlineData("max(a)", new[] { "max" })]
	[InlineData("sort_by(a, &abs(b))", new[] { "abs", "sort_by" })]
	[InlineData("[to_string(a), abs(a), abs(b)]", new[] { "abs", "to_string" })]
	[InlineData("custom(length(a))", new[] { "custom", "length" })]
	[InlineData("let $x = abs(a) in {k: ceil($x)}", new[] { "abs", "ceil" })]
	[InlineData("a[?contains(@, 'x')].keys(@) | type(@)", new[] { "contains", "keys", "type" })]
	[InlineData("!max(a) || -min(a) > avg(a) && sum(a) + floor(b) == +reverse(c)", new[] { "avg", "floor", "max", "min", "reverse", "sum" })]
	public void Functions_ShouldListEachCalledNameOnceInOrdinalOrder(string expression, string[] functions)
		=> Assert.Equal(functions, Analyze(expression).Functions);

	[Theory]
	[InlineData("a", 1)]
	[InlineData("@", 1)]
	[InlineData("$", 1)]
	[InlineData("'x'", 1)]
	[InlineData("`[1,2]`", 1)]
	[InlineData("(a)", 1)]
	[InlineData("!a", 2)]
	[InlineData("-a", 2)]
	[InlineData("abs(`-1`)", 2)] // call, literal
	[InlineData("{a: b}", 2)] // hash, b
	[InlineData("a.b", 3)] // path, a, b
	[InlineData("a.b.c", 4)] // one path of three steps
	[InlineData("a[0]", 3)] // path, a, index
	[InlineData("[0]", 3)] // path, @, index
	[InlineData("a | b", 3)]
	[InlineData("a == b", 3)]
	[InlineData("[`1`, `2`]", 3)]
	[InlineData("a || b || c", 4)]
	[InlineData("a && b && c", 4)]
	[InlineData("a + b * c", 5)] // sum, a, product, b, c
	[InlineData("*", 4)] // path, @, projection, @
	[InlineData("[*]", 4)]
	[InlineData("a[]", 4)] // path, a, projection, @
	[InlineData("a.*", 4)]
	[InlineData("a[1:2]", 4)]
	[InlineData("a[?b]", 5)] // path, a, projection, condition, @
	[InlineData("a[*].b", 6)] // path, a, projection, path, @, b
	[InlineData("a[*][0]", 6)] // path, a, projection, path, @, index
	[InlineData("map(&abs(@), `[1,-2]`)", 5)] // call, reference, call, @, literal
	[InlineData("sort_by(a, &abs(b))", 5)] // call, a, reference, call, b
	[InlineData("let $x = `1` in [$x, $x]", 5)] // let, literal, list, $x, $x
	public void NodeCount_ShouldCountEveryNodeOfTheTree(string expression, int count)
		=> Assert.Equal(count, Analyze(expression).NodeCount);

	[Fact]
	public void Analysis_ReadTwice_ShouldReturnTheSameInstance()
	{
		JmesPathExpression expression = Engine.Parse("a.b");

		Assert.Same(expression.Analysis, expression.Analysis);
	}

	[Fact]
	public void Analysis_ShouldNotCallAFunction()
	{
		int calls = 0;
		JmesPathEngine engine = new([new EngineTests.TestFunction("count", _ => JsonValue.Create(++calls))]);

		JmesPathAnalysis analysis = engine.Parse("[count(), map(&count(@), `[1]`), abs(count(`1`))]").Analysis;

		Assert.Equal(0, calls);
		Assert.Equal(["abs", "count", "map"], analysis.Functions);
		Assert.False(analysis.IsConstant);
	}

	[Fact]
	public void Analysis_ReadFromManyThreads_ShouldBeOneInstance()
	{
		const int THREADS = 32;
		JmesPathExpression expression = new JmesPathEngine().Parse("sort_by(a, &abs(b))");
		JmesPathAnalysis[] analyses = new JmesPathAnalysis[THREADS];
		using Barrier start = new(THREADS);

		Thread[] threads = [.. Enumerable.Range(0, THREADS).Select(number => new Thread(() =>
		{
			start.SignalAndWait();
			analyses[number] = expression.Analysis;
		}))];
		foreach (Thread thread in threads)
		{
			thread.Start();
		}

		foreach (Thread thread in threads)
		{
			thread.Join();
		}

		Assert.All(analyses, analysis => Assert.Same(expression.Analysis, analysis));
	}

	// A parsed expression is shared, so a failure of one caller's thread must not stay with it. The expression is nested far
	// deeper than a small stack can follow, and is parsed and analyzed again on threads with plenty of stack.
	[Fact]
	public void Analysis_AfterFailingForLackOfStack_ShouldBeComputedByALaterRead()
	{
		const int DEPTH = 8_000;
		const int LARGE_STACK = 64 * 1024 * 1024;
		const int SMALL_STACK = 256 * 1024;
		JmesPathEngine engine = new(options: new() { MaxDepth = DEPTH + 1 });
		JmesPathExpression? expression = null;
		JmesPathAnalysis? analysis = null;

		Assert.Null(RunOnThread(LARGE_STACK, () => expression = engine.Parse(new string('!', DEPTH) + "a")));
		Exception? failure = RunOnThread(SMALL_STACK, () => _ = expression!.Analysis);
		Assert.Null(RunOnThread(LARGE_STACK, () => analysis = expression!.Analysis));

		Assert.Equal(JmesPathErrorType.LimitExceeded, Assert.IsType<JmesPathException>(failure).ErrorType);
		Assert.Equal(DEPTH + 1, analysis!.NodeCount);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever the thread throws is returned to the test.")]
	private static Exception? RunOnThread(int stackSize, Action action)
	{
		Exception? thrown = null;
		Thread thread = new(
			() =>
			{
				try
				{
					action();
				}
				catch (Exception exception)
				{
					thrown = exception;
				}
			},
			stackSize);
		thread.Start();
		thread.Join();
		return thrown;
	}

	// The expression is shared by everyone who parses the same text, so nobody may change what it reports.
	[Fact]
	public void Functions_ShouldNotExposeAMutableList()
	{
		IReadOnlyList<string> functions = Analyze("abs(a)").Functions;

		Assert.IsNotType<string[]>(functions);
		Assert.True(functions is not IList<string> list || list.IsReadOnly);
	}

	public static TheoryData<string> BuiltInNames => [.. FunctionSignature.BuiltIns.Keys];

	// The names come from the table the parser uses, so a function added later is covered too. A function that takes an
	// &expression gets one; the parser checks only how many arguments there are.
	[Theory]
	[MemberData(nameof(BuiltInNames))]
	public void Functions_ShouldSpellEveryBuiltInNameAsTheTableDoes(string name)
	{
		int count = FunctionSignature.BuiltIns[name].MinArguments;
		string arguments = name switch
		{
			"map" => "&a, `[]`",
			"sort_by" or "max_by" or "min_by" or "group_by" => "`[]`, &a",
			_ => string.Join(", ", Enumerable.Repeat("`1`", count)),
		};

		JmesPathAnalysis analysis = new JmesPathEngine().Parse($"{name}({arguments})").Analysis;

		Assert.Equal([name], analysis.Functions);
		Assert.True(analysis.IsConstant);
	}

	// A constant expression has one outcome, whatever the document. The seed is fixed, so a failure happens again.
	[Fact]
	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A repeatable sequence of test input, not a secret.")]
	public void IsConstant_OfGeneratedExpressions_ShouldNeverHoldForOneThatDependsOnTheDocument()
	{
		const string FIRST = """{"a":1,"b":[1,2],"c":{"d":"x"}}""";
		const string SECOND = """{"a":-7,"b":[],"c":null,"e":true}""";
		JmesPathEngine engine = new();
		Random random = new(18);
		int constant = 0;

		for (int number = 0; number < 200; number++)
		{
			string text = Generate(random, 3);
			JmesPathExpression expression = engine.Parse(text);
			if (!expression.Analysis.IsConstant)
			{
				continue;
			}

			constant++;
			Assert.True(Outcome(expression, FIRST) == Outcome(expression, SECOND), text);
		}

		// Without enough constant expressions the check says nothing.
		Assert.InRange(constant, 20, 180);
	}

	private static string Outcome(JmesPathExpression expression, string document)
	{
		try
		{
			return expression.EvaluateJson(document);
		}
		catch (JmesPathException exception)
		{
			return exception.ErrorType.ToString();
		}
	}

	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A repeatable sequence of test input, not a secret.")]
	private static string Generate(Random random, int depth)
	{
		string[] leaves = ["`1`", "`[1,2]`", "`{\"d\":2}`", "'x'", "a", "b", "@", "$", "c.d", "b[0]"];
		if (depth == 0 || random.Next(3) == 0)
		{
			// Literals are picked more often, so that enough expressions are constant.
			return leaves[random.Next(random.Next(2) == 0 ? 4 : leaves.Length)];
		}

		string one = Generate(random, depth - 1);
		string two = Generate(random, depth - 1);
		return random.Next(12) switch
		{
			0 => $"[{one}, {two}]",
			1 => $"{{k: {one}}}",
			2 => $"({one}) | {two}",
			3 => $"({one}).[{two}]",
			4 => $"({one})[*].[{two}]",
			5 => $"({one})[?{two}]",
			6 => $"({one}) || ({two})",
			7 => $"({one}) == ({two})",
			8 => $"not_null({one}, {two})",
			9 => $"map(&{one}, to_array({two}))",
			10 => $"let $v = {one} in [$v, {two}]",
			_ => $"({one})[0]",
		};
	}
}
