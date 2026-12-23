// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Json.Logic;

/// <summary>
/// Tests <see cref="JsonLogicServiceCollectionExtensions"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DependencyInjectionTests
{
	private static JsonNode? Json(string json)
		=> JsonNode.Parse(json);

	private static TestOperator Constant(string name, int value)
		=> new(name, _ => value);

	private static string Apply(IServiceProvider provider, string rule)
		=> provider.GetRequiredService<IJsonLogicEngine>().Apply(Json(rule))?.ToJsonString() ?? "null";

	[Fact]
	public void AddJsonLogic_ShouldRegisterOneEngine()
	{
		using ServiceProvider provider = new ServiceCollection().AddJsonLogic().BuildServiceProvider();

		Assert.Same(provider.GetRequiredService<IJsonLogicEngine>(), provider.GetRequiredService<IJsonLogicEngine>());
		Assert.Equal("3", Apply(provider, """{ "+": [1, 2] }"""));
	}

	[Fact]
	public void AddJsonLogic_WithExtensionsOn_ShouldRegisterAnEngineThatKnowsThem()
	{
		using ServiceProvider provider = new ServiceCollection().AddJsonLogic(new JsonLogicEngineOptions { EnableExtensions = true }).BuildServiceProvider();

		Assert.True(provider.GetRequiredService<IJsonLogicEngine>().IsOperator("val"));
		Assert.Equal("true", Apply(provider, """{ "exists": [] }"""));
	}

	[Fact]
	public void AddJsonLogic_WithoutOptions_ShouldRegisterAnEngineWithoutExtensions()
	{
		using ServiceProvider provider = new ServiceCollection().AddJsonLogic().BuildServiceProvider();

		Assert.False(provider.GetRequiredService<IJsonLogicEngine>().IsOperator("val"));
	}

	[Fact]
	public void AddJsonLogic_ShouldReturnTheCollection()
	{
		ServiceCollection services = new();

		Assert.Same(services, services.AddJsonLogic());
		Assert.Same(services, services.AddJsonLogicOperator<GreetingOperator>());
		Assert.Same(services, services.AddJsonLogicOperator(Constant("one", 1)));
	}

	[Fact]
	public void Registration_WithANullArgument_ShouldThrow()
	{
		IServiceCollection services = null!;

		Assert.Throws<ArgumentNullException>("services", () => services.AddJsonLogic());
		Assert.Throws<ArgumentNullException>("services", () => services.AddJsonLogicOperator<GreetingOperator>());
		Assert.Throws<ArgumentNullException>("services", () => services.AddJsonLogicOperator(Constant("one", 1)));
		Assert.Throws<ArgumentNullException>("instance", () => new ServiceCollection().AddJsonLogicOperator(null!));
	}

	[Fact]
	public void AddJsonLogic_CalledTwice_ShouldRegisterOneEngine()
	{
		IServiceCollection services = new ServiceCollection().AddJsonLogic().AddJsonLogic();

		Assert.Single(services, descriptor => descriptor.ServiceType == typeof(IJsonLogicEngine));
	}

	[Fact]
	public void AddJsonLogic_ShouldKeepAnEngineRegisteredBefore()
	{
		CountingEngine engine = new(JsonLogicEngine.Default);
		using ServiceProvider provider = new ServiceCollection().AddSingleton<IJsonLogicEngine>(engine).AddJsonLogic().BuildServiceProvider();

		Assert.Same(engine, provider.GetRequiredService<IJsonLogicEngine>());
	}

	[Fact]
	public void Engine_ShouldBeOpenToDecoration()
	{
		ServiceCollection services = new();
		services.AddJsonLogicOperator(Constant("one", 1));
		services.AddSingleton<IJsonLogicEngine>(provider => new CountingEngine(new JsonLogicEngine(provider.GetServices<IJsonLogicOperator>())));
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Equal("1", Apply(provider, """{ "one": [] }"""));
		Assert.Equal(1, Assert.IsType<CountingEngine>(provider.GetRequiredService<IJsonLogicEngine>()).Applied);
	}

	[Fact]
	public void AddJsonLogic_WithOptions_ShouldApplyThem()
	{
		List<JsonNode?> written = [];
		using ServiceProvider provider = new ServiceCollection().AddJsonLogic(new() { Log = written.Add }).BuildServiceProvider();

		Apply(provider, """{ "log": 1 }""");

		Assert.Single(written);
	}

	[Fact]
	public void AddJsonLogic_WithOptionsAfterAnOperator_ShouldStillApplyThem()
	{
		List<JsonNode?> written = [];
		using ServiceProvider provider = new ServiceCollection()
			.AddJsonLogicOperator(Constant("one", 1))
			.AddJsonLogic(new() { Log = written.Add })
			.BuildServiceProvider();

		Apply(provider, """{ "log": { "one": [] } }""");

		Assert.Single(written);
	}

	[Fact]
	public void AddJsonLogicOperator_ShouldRegisterTheEngineAndInjectTheOperatorsDependencies()
	{
		using ServiceProvider provider = new ServiceCollection()
			.AddSingleton(new Greeting("hello"))
			.AddJsonLogicOperator<GreetingOperator>()
			.BuildServiceProvider();

		Assert.Equal("\"hello\"", Apply(provider, """{ "greet": [] }"""));
	}

	[Fact]
	public void AddJsonLogicOperator_OfTheSameTypeTwice_ShouldRegisterItOnce()
	{
		using ServiceProvider provider = new ServiceCollection()
			.AddSingleton(new Greeting("hello"))
			.AddJsonLogicOperator<GreetingOperator>()
			.AddJsonLogicOperator<GreetingOperator>()
			.BuildServiceProvider();

		Assert.Equal("\"hello\"", Apply(provider, """{ "greet": [] }"""));
	}

	[Fact]
	public void AddJsonLogicOperator_WithInstances_ShouldRegisterEachOne()
	{
		using ServiceProvider provider = new ServiceCollection()
			.AddJsonLogicOperator(Constant("one", 1))
			.AddJsonLogicOperator(Constant("two", 2))
			.BuildServiceProvider();

		Assert.Equal("3", Apply(provider, """{ "+": [{ "one": [] }, { "two": [] }] }"""));
	}

	[Fact]
	public void AddJsonLogicOperator_AfterAddJsonLogic_ShouldStillBeUsed()
	{
		using ServiceProvider provider = new ServiceCollection()
			.AddJsonLogic()
			.AddJsonLogicOperator(Constant("one", 1))
			.BuildServiceProvider();

		Assert.Equal("1", Apply(provider, """{ "one": [] }"""));
	}

	[Fact]
	public void Engine_WithANameRegisteredTwice_ShouldThrowWhenItIsBuilt()
	{
		using ServiceProvider provider = new ServiceCollection()
			.AddJsonLogicOperator(Constant("one", 1))
			.AddJsonLogicOperator(Constant("one", 2))
			.BuildServiceProvider();

		Assert.Throws<ArgumentException>(() => provider.GetRequiredService<IJsonLogicEngine>());
	}

	[Fact]
	public void Registration_ShouldNotChangeTheDefaultEngine()
	{
		using ServiceProvider provider = new ServiceCollection().AddJsonLogicOperator(Constant("one", 1)).BuildServiceProvider();

		Assert.True(provider.GetRequiredService<IJsonLogicEngine>().IsOperator("one"));
		Assert.False(JsonLogicEngine.Default.IsOperator("one"));
	}

	private sealed record Greeting(string Text);

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container creates it.")]
	private sealed class GreetingOperator(Greeting greeting) : IJsonLogicOperator
	{
		public string Name => "greet";

		public JsonNode? Evaluate(JsonLogicArguments arguments)
			=> greeting.Text;
	}

	private sealed class CountingEngine(IJsonLogicEngine inner) : IJsonLogicEngine
	{
		public int Applied { get; private set; }

		public bool IsOperator(string name)
			=> inner.IsOperator(name);

		public JsonLogicRule Parse(string json)
			=> inner.Parse(json);

		public JsonLogicRule Parse(JsonNode? rule)
			=> inner.Parse(rule);

		public bool TryParse(JsonNode? rule, [NotNullWhen(true)] out JsonLogicRule? result, [NotNullWhen(false)] out JsonLogicException? error)
			=> inner.TryParse(rule, out result, out error);

		public JsonNode? Apply(JsonNode? rule, JsonNode? data = null)
		{
			Applied++;
			return inner.Apply(rule, data);
		}
	}
}
