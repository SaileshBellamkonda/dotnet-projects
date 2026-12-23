// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Json.JmesPath;

/// <summary>
/// Tests <see cref="JmesPathServiceCollectionExtensions"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DependencyInjectionTests
{
	private static EngineTests.TestFunction Constant(string name, int value)
		=> new(name, _ => value);

	private static string Run(IServiceProvider provider, string expression)
		=> provider.GetRequiredService<IJmesPathEngine>().Parse(expression).EvaluateJson("""{"a":1}""");

	[Fact]
	public void AddJmesPath_ShouldRegisterOneEngine()
	{
		using ServiceProvider provider = new ServiceCollection().AddJmesPath().BuildServiceProvider();

		Assert.Same(provider.GetRequiredService<IJmesPathEngine>(), provider.GetRequiredService<IJmesPathEngine>());
		Assert.Equal("1", Run(provider, "a"));
	}

	[Fact]
	public void Registration_ShouldReturnTheCollection()
	{
		ServiceCollection services = new();

		Assert.Same(services, services.AddJmesPath());
		Assert.Same(services, services.AddJmesPathFunction<GreetingFunction>());
		Assert.Same(services, services.AddJmesPathFunction(Constant("one", 1)));
	}

	[Fact]
	public void Registration_WithANullArgument_ShouldThrow()
	{
		IServiceCollection services = null!;

		Assert.Throws<ArgumentNullException>("services", () => services.AddJmesPath());
		Assert.Throws<ArgumentNullException>("services", () => services.AddJmesPathFunction<GreetingFunction>());
		Assert.Throws<ArgumentNullException>("services", () => services.AddJmesPathFunction(Constant("one", 1)));
		Assert.Throws<ArgumentNullException>("instance", () => new ServiceCollection().AddJmesPathFunction(null!));
	}

	[Fact]
	public void AddJmesPath_CalledTwice_ShouldRegisterOneEngine()
	{
		IServiceCollection services = new ServiceCollection().AddJmesPath().AddJmesPath();

		Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IJmesPathEngine));
	}

	[Fact]
	public void AddJmesPath_ShouldKeepAnEngineRegisteredBefore()
	{
		CountingEngine engine = new(JmesPathEngine.Default);
		using ServiceProvider provider = new ServiceCollection().AddSingleton<IJmesPathEngine>(engine).AddJmesPath().BuildServiceProvider();

		Assert.Same(engine, provider.GetRequiredService<IJmesPathEngine>());
	}

	[Fact]
	public void Engine_ShouldBeOpenToDecoration()
	{
		ServiceCollection services = new();
		services.AddJmesPathFunction(Constant("one", 1));
		services.AddSingleton<IJmesPathEngine>(provider => new CountingEngine(new JmesPathEngine(provider.GetServices<IJmesPathFunction>())));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal("1", Run(provider, "one()"));
		Assert.Equal(1, Assert.IsType<CountingEngine>(provider.GetRequiredService<IJmesPathEngine>()).Parsed);
	}

	[Fact]
	public void AddJmesPath_WithOptions_ShouldApplyThem()
	{
		using ServiceProvider provider = new ServiceCollection().AddJmesPath(new() { MaxExpressionLength = 3 }).BuildServiceProvider();

		Assert.Equal(JmesPathErrorType.LimitExceeded, Assert.Throws<JmesPathException>(() => Run(provider, "a.bc")).ErrorType);
	}

	[Fact]
	public void AddJmesPath_WithOptionsTwice_ShouldKeepTheFirst()
	{
		using ServiceProvider provider = new ServiceCollection()
			.AddJmesPath(new() { MaxExpressionLength = 3 })
			.AddJmesPath(new() { MaxExpressionLength = 100 })
			.BuildServiceProvider();

		Assert.Throws<JmesPathException>(() => Run(provider, "a.bc"));
	}

	[Fact]
	public void AddJmesPath_WithOptionsAfterAFunction_ShouldStillApplyThem()
	{
		using ServiceProvider provider = new ServiceCollection()
			.AddJmesPathFunction(Constant("one", 1))
			.AddJmesPath(new() { MaxExpressionLength = 3 })
			.BuildServiceProvider();

		Assert.Throws<JmesPathException>(() => Run(provider, "one()"));
	}

	[Fact]
	public void AddJmesPath_WithACacheCapacity_ShouldApplyIt()
	{
		using ServiceProvider provider = new ServiceCollection().AddJmesPath(new() { MaxCachedExpressions = 1 }).BuildServiceProvider();
		IJmesPathEngine engine = provider.GetRequiredService<IJmesPathEngine>();

		JmesPathExpression first = engine.Parse("a");

		Assert.Same(first, engine.Parse("a"));
		engine.Parse("b");
		Assert.NotSame(first, engine.Parse("a"));
	}

	[Fact]
	public void AddJmesPath_WithACacheCapacityBelowOne_ShouldThrowWhenTheEngineIsBuilt()
	{
		using ServiceProvider provider = new ServiceCollection().AddJmesPath(new() { MaxCachedExpressions = 0 }).BuildServiceProvider();

		Assert.Throws<ArgumentOutOfRangeException>(() => provider.GetRequiredService<IJmesPathEngine>());
	}

	// The cache of the default engine is shared with the tests that run at the same time, so only results are checked.
	[Fact]
	public void DefaultEngine_WithARepeatedExpression_ShouldGiveTheSameResult()
	{
		for (int round = 0; round < 2; round++)
		{
			Assert.Equal("1", JmesPathExpression.Parse("a").EvaluateJson("""{"a":1}"""));
			Assert.Equal("2", JmesPathEngine.Default.Parse("a").EvaluateJson("""{"a":2}"""));
		}
	}

	[Fact]
	public void AddJmesPathFunction_ShouldRegisterTheEngineAndInjectTheFunctionsDependencies()
	{
		using ServiceProvider provider = new ServiceCollection()
			.AddSingleton(new Greeting("hello"))
			.AddJmesPathFunction<GreetingFunction>()
			.BuildServiceProvider();

		Assert.Equal("\"hello\"", Run(provider, "greet()"));
	}

	[Fact]
	public void AddJmesPathFunction_OfTheSameTypeTwice_ShouldRegisterItOnce()
	{
		using ServiceProvider provider = new ServiceCollection()
			.AddSingleton(new Greeting("hello"))
			.AddJmesPathFunction<GreetingFunction>()
			.AddJmesPathFunction<GreetingFunction>()
			.BuildServiceProvider();

		Assert.Equal("\"hello\"", Run(provider, "greet()"));
	}

	[Fact]
	public void AddJmesPathFunction_WithInstances_ShouldRegisterEachOne()
	{
		using ServiceProvider provider = new ServiceCollection()
			.AddJmesPathFunction(Constant("one", 1))
			.AddJmesPathFunction(Constant("two", 2))
			.BuildServiceProvider();

		Assert.Equal("3", Run(provider, "one() + two()"));
	}

	[Fact]
	public void AddJmesPathFunction_AfterAddJmesPath_ShouldStillBeUsed()
	{
		using ServiceProvider provider = new ServiceCollection()
			.AddJmesPath()
			.AddJmesPathFunction(Constant("one", 1))
			.BuildServiceProvider();

		Assert.Equal("1", Run(provider, "one()"));
	}

	[Theory]
	[InlineData("one", "one")]
	[InlineData("one", "length")]
	public void Engine_WithANameThatCannotBeUsed_ShouldThrowWhenItIsBuilt(string first, string second)
	{
		using ServiceProvider provider = new ServiceCollection()
			.AddJmesPathFunction(Constant(first, 1))
			.AddJmesPathFunction(Constant(second, 2))
			.BuildServiceProvider();

		Assert.Throws<ArgumentException>(() => provider.GetRequiredService<IJmesPathEngine>());
	}

	[Fact]
	public void Registration_ShouldNotChangeTheDefaultEngine()
	{
		using ServiceProvider provider = new ServiceCollection().AddJmesPathFunction(Constant("one", 1)).BuildServiceProvider();

		Assert.Equal("1", Run(provider, "one()"));
		Assert.False(JmesPathEngine.Default.TryParse("one()", out _, out _));
	}

	private sealed record Greeting(string Text);

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container creates it.")]
	private sealed class GreetingFunction(Greeting greeting) : IJmesPathFunction
	{
		public string Name => "greet";

		public int MinArguments => 0;

		public int MaxArguments => 0;

		public JsonNode? Evaluate(JmesPathArguments arguments)
			=> greeting.Text;
	}

	private sealed class CountingEngine(IJmesPathEngine inner) : IJmesPathEngine
	{
		public int Parsed { get; private set; }

		public JmesPathExpression Parse(string expression)
		{
			Parsed++;
			return inner.Parse(expression);
		}

		public bool TryParse(string expression, [NotNullWhen(true)] out JmesPathExpression? result, [NotNullWhen(false)] out JmesPathException? error)
			=> inner.TryParse(expression, out result, out error);
	}
}
