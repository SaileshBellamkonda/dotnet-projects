// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.JmesPath;

/// <summary>
/// Tests that an engine reuses the expressions it has parsed, and keeps no more than it is allowed to.
/// </summary>
/// <remarks>
/// <para>
/// The behaviour is a decision of this repository. Every test builds its own engine, because the cache of
/// <see cref="JmesPathEngine.Default"/> is shared with the tests that run at the same time.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ExpressionCacheTests
{
	private static JmesPathEngine Engine(int capacity = 16, int maxExpressionLength = 8_192)
		=> new(options: new() { MaxCachedExpressions = capacity, MaxExpressionLength = maxExpressionLength });

	[Fact]
	public void Options_ByDefault_ShouldCache256Expressions()
		=> Assert.Equal(256, new JmesPathOptions().MaxCachedExpressions);

	[Fact]
	public void Parse_WithTheSameTextTwice_ShouldReturnTheSameExpression()
	{
		JmesPathEngine engine = Engine();

		JmesPathExpression first = engine.Parse("a.b");
		JmesPathExpression second = engine.Parse(new string("a.b".AsSpan()));

		Assert.Same(first, second);
		Assert.Equal(1, engine.Cache.Count);
		Assert.Equal(1, engine.Cache.Hits);
		Assert.Equal("1", second.EvaluateJson("""{"a":{"b":1}}"""));
	}

	[Fact]
	public void TryParse_AndParse_ShouldShareTheCache()
	{
		JmesPathEngine engine = Engine();

		Assert.True(engine.TryParse("a", out JmesPathExpression? first, out _));
		JmesPathExpression second = engine.Parse("a");
		Assert.True(engine.TryParse("a", out JmesPathExpression? third, out _));

		Assert.Same(first, second);
		Assert.Same(first, third);
		Assert.Equal(2, engine.Cache.Hits);
	}

	// The key is the text as written: two spellings of one expression are two entries.
	[Fact]
	public void Parse_WithDifferentTexts_ShouldKeepThemApart()
	{
		JmesPathEngine engine = Engine();

		Assert.NotSame(engine.Parse("a.b"), engine.Parse("a . b"));
		Assert.Equal(2, engine.Cache.Count);
	}

	[Fact]
	public void Parse_OnTwoEngines_ShouldNotShareExpressions()
	{
		JmesPathEngine first = Engine();
		JmesPathEngine second = Engine();

		Assert.NotSame(first.Parse("a"), second.Parse("a"));
		Assert.Equal(1, first.Cache.Count);
		Assert.Equal(1, second.Cache.Count);
	}

	[Fact]
	public void Parse_OnEnginesWithDifferentFunctions_ShouldUseEachEnginesOwn()
	{
		JmesPathEngine one = new([new EngineTests.TestFunction("which", _ => JsonValue.Create(1))]);
		JmesPathEngine two = new([new EngineTests.TestFunction("which", _ => JsonValue.Create(2))]);

		JmesPathExpression first = one.Parse("which()");
		JmesPathExpression second = two.Parse("which()");

		Assert.NotSame(first, second);
		Assert.Equal("1", first.EvaluateJson("null"));
		Assert.Equal("2", second.EvaluateJson("null"));
		Assert.Same(first, one.Parse("which()"));
		Assert.Same(second, two.Parse("which()"));
	}

	[Fact]
	public void Parse_BeyondTheCapacity_ShouldEvictTheLeastRecentlyUsed()
	{
		JmesPathEngine engine = Engine(capacity: 2);

		JmesPathExpression a = engine.Parse("a");
		JmesPathExpression b = engine.Parse("b");
		Assert.Same(a, engine.Parse("a"));
		JmesPathExpression c = engine.Parse("c");

		Assert.Equal(2, engine.Cache.Count);
		Assert.Same(a, engine.Parse("a"));
		Assert.Same(c, engine.Parse("c"));
		Assert.NotSame(b, engine.Parse("b"));
		Assert.Equal(2, engine.Cache.Count);
	}

	[Theory]
	[InlineData("a[", JmesPathErrorType.Syntax)]
	[InlineData("no_such_function(@)", JmesPathErrorType.UnknownFunction)]
	[InlineData("abs()", JmesPathErrorType.InvalidArity)]
	[InlineData("abcdefghijklmnopqrstu", JmesPathErrorType.LimitExceeded)]
	public void Parse_WhenItFails_ShouldNotCacheAndFailTheSameWayAgain(string text, JmesPathErrorType errorType)
	{
		JmesPathEngine engine = Engine(maxExpressionLength: 20);
		engine.Parse("a");

		JmesPathException first = Assert.Throws<JmesPathException>(() => engine.Parse(text));
		Assert.False(engine.TryParse(text, out _, out JmesPathException? second));

		Assert.Equal(errorType, first.ErrorType);
		Assert.Equal(errorType, second.ErrorType);
		Assert.Equal(first.Message, second.Message);
		Assert.Equal(1, engine.Cache.Count);
		Assert.Equal(0, engine.Cache.Hits);
	}

	[Fact]
	public void Parse_WithAHugeText_ShouldRefuseItWithoutCachingIt()
	{
		JmesPathEngine engine = Engine();
		engine.Parse("a");
		string text = new('a', 10_000_000);

		JmesPathException error = Assert.Throws<JmesPathException>(() => engine.Parse(text));

		Assert.Equal(JmesPathErrorType.LimitExceeded, error.ErrorType);
		Assert.Equal(1, engine.Cache.Count);
	}

	[Fact]
	public void Parse_WithNull_ShouldThrowAndCacheNothing()
	{
		JmesPathEngine engine = Engine();

		Assert.Throws<ArgumentNullException>(() => engine.Parse(null!));
		Assert.Equal(0, engine.Cache.Count);
	}

	// Many different long texts must not pile up.
	[Fact]
	public void Parse_WithManyDistinctLongExpressions_ShouldKeepOnlyTheLatest()
	{
		const int EXPRESSIONS = 10_000;
		const int CAPACITY = 100;
		JmesPathEngine engine = Engine(CAPACITY);
		string padding = new('a', 1_000);
		List<JmesPathExpression> parsed = [];

		for (int number = 0; number < EXPRESSIONS; number++)
		{
			parsed.Add(engine.Parse(padding + number.ToString(CultureInfo.InvariantCulture)));
		}

		Assert.Equal(CAPACITY, engine.Cache.Count);
		Assert.Equal(0, engine.Cache.Hits);
		for (int number = EXPRESSIONS - CAPACITY; number < EXPRESSIONS; number++)
		{
			Assert.Same(parsed[number], engine.Parse(padding + number.ToString(CultureInfo.InvariantCulture)));
		}

		Assert.NotSame(parsed[0], engine.Parse(padding + "0"));
		Assert.Equal(CAPACITY, engine.Cache.Count);
	}

	// 20 texts of which every thread parses all, with room for fewer and for more than 20.
	[Theory]
	[InlineData(8)]
	[InlineData(64)]
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever a thread throws is reported by the test.")]
	public void Parse_FromManyThreads_ShouldStayCorrectAndBounded(int capacity)
	{
		const int THREADS = 64;
		const int ROUNDS = 1_000;
		JmesPathEngine engine = Engine(capacity);
		string[] texts = [.. Enumerable.Range(0, 20).Select(number => $"`{number}`")];
		ConcurrentBag<Exception> failures = [];
		ConcurrentBag<string> wrong = [];

		Thread[] threads = [.. Enumerable.Range(0, THREADS).Select(thread => new Thread(() =>
		{
			try
			{
				for (int round = 0; round < ROUNDS; round++)
				{
					int number = (thread + round) % texts.Length;
					string result = engine.Parse(texts[number]).EvaluateJson("null");
					if (result != number.ToString(CultureInfo.InvariantCulture))
					{
						wrong.Add(result);
					}
				}
			}
			catch (Exception exception)
			{
				failures.Add(exception);
			}
		}))];

		foreach (Thread thread in threads)
		{
			thread.Start();
		}

		foreach (Thread thread in threads)
		{
			thread.Join();
		}

		Assert.Empty(failures);
		Assert.Empty(wrong);
		Assert.InRange(engine.Cache.Count, 1, capacity);
		if (capacity >= texts.Length)
		{
			Assert.Equal(texts.Length, engine.Cache.Count);
			Assert.All(texts, text => Assert.Same(engine.Parse(text), engine.Parse(text)));
		}
	}
}
