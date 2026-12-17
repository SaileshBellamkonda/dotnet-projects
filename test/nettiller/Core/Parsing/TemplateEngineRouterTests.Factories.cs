// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

public sealed partial class TemplateEngineRouterTests
{
	/// <summary>
	/// Verifies that a failed creation of a parser is not remembered: a factory that throws makes that call throw, and the next call tries again; once the factory succeeds the parser is kept, so it is created once for the calls that follow.
	/// </summary>
	[Fact]
	public void TryParse_WhenTheFactoryThrows_RetriesOnTheNextCall_AndKeepsTheParserOnceItIsCreated()
	{
		// Arrange
		int calls = 0;
		NamedParser alpha = new("alpha");
		TemplateEngineRegistration engine = new("alpha-format", ["alpha_os"], OWNER, _ =>
		{
			calls++;
			return calls == 1 ? throw new InvalidOperationException("the first creation failed") : alpha;
		});
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
		TemplateEngineRouter router = new([engine], provider);

		// Act
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => router.TryParse("alpha_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken));
		ParseOutcome second = router.TryParse("alpha_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome third = router.TryParse("alpha_os", "show version", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("the first creation failed", failure.Message);
		Assert.Equal("alpha", EngineAnswer(second));
		Assert.Equal("alpha", EngineAnswer(third));
		Assert.Equal(2, calls);
	}

	/// <summary>
	/// Verifies that a factory that asks the router for the parser it is creating (it parses a platform of its own engine) is refused with fixed text and not with an endless recursion, and that nothing is remembered: the next call
	/// asks the factory again and gets a parser.
	/// </summary>
	[Fact]
	public void TryParse_WhenTheFactoryAsksForTheParserItIsCreating_IsRefusedWithFixedText_AndTheNextCallCreatesTheParser()
	{
		// Arrange
		int calls = 0;
		TemplateEngineRouter? router = null;
		NamedParser alpha = new("alpha");
		TemplateEngineRegistration engine = new("alpha-format", ["alpha_os"], OWNER, container =>
		{
			calls++;
			if (calls == 1)
			{
				_ = router!.TryParse("alpha_os", "show clock", "asked from inside the factory");
			}

			return alpha;
		});
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
		router = new TemplateEngineRouter([engine], provider);

		// Act
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => router.TryParse("alpha_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken));
		ParseOutcome next = router.TryParse("alpha_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("The factory of a template engine asked for the parser that it was creating.", failure.Message);
		Assert.Equal("alpha", EngineAnswer(next));
		Assert.Equal(2, calls);
	}

	/// <summary>
	/// Verifies that the factory of one engine may parse a platform of another engine of the same router: the second parser is created, nothing is refused, the first creation completes and the first engine parses. The refusal is
	/// for an engine that asks for its own parser, not for any parser while one is being created.
	/// </summary>
	[Fact]
	public void TryParse_WhenTheFactoryOfOneEngineParsesAPlatformOfAnother_CreatesBothParsersWithoutRefusal()
	{
		// Arrange
		int alphaCalls = 0;
		int betaCalls = 0;
		TemplateEngineRouter? router = null;
		ParseOutcome? seenByAlpha = null;
		NamedParser alpha = new("alpha");
		NamedParser beta = new("beta");
		TemplateEngineRegistration alphaEngine = new("alpha-format", ["alpha_os"], OWNER, container =>
		{
			alphaCalls++;
			seenByAlpha = router!.TryParse("beta_os", "show clock", "asked from the alpha factory");
			return alpha;
		});
		TemplateEngineRegistration betaEngine = new("beta-format", ["beta_os"], OWNER, container =>
		{
			betaCalls++;
			return beta;
		});
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
		router = new TemplateEngineRouter([alphaEngine, betaEngine], provider);

		// Act
		ParseOutcome outcome = router.TryParse("alpha_os", "show version", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("alpha", EngineAnswer(outcome));
		Assert.Equal("beta", EngineAnswer(Assert.IsType<ParseOutcome>(seenByAlpha)));
		Assert.Equal([1, 1], [alphaCalls, betaCalls]);
		Assert.Equal("asked from the alpha factory", Assert.Single(beta.Calls).RawOutput);
		Assert.Equal("out", Assert.Single(alpha.Calls).RawOutput);
	}

	/// <summary>
	/// Verifies a cycle between two engines: the factory of the first asks for a platform of the second, whose factory asks for a platform of the first. The call is refused with the fixed text, nothing is remembered for either
	/// engine, and once the factories no longer ask each other the same calls succeed.
	/// </summary>
	[Fact]
	public void TryParse_WhenTwoFactoriesAskForEachOthersParsers_IsRefusedWithFixedText_AndNothingIsRemembered()
	{
		// Arrange
		bool cyclic = true;
		TemplateEngineRouter? router = null;
		NamedParser alpha = new("alpha");
		NamedParser beta = new("beta");
		TemplateEngineRegistration alphaEngine = new("alpha-format", ["alpha_os"], OWNER, container =>
		{
			if (cyclic)
			{
				_ = router!.TryParse("beta_os", "show clock", "asked from the alpha factory");
			}

			return alpha;
		});
		TemplateEngineRegistration betaEngine = new("beta-format", ["beta_os"], OWNER, container =>
		{
			if (cyclic)
			{
				_ = router!.TryParse("alpha_os", "show clock", "asked from the beta factory");
			}

			return beta;
		});
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
		router = new TemplateEngineRouter([alphaEngine, betaEngine], provider);

		// Act
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => router.TryParse("alpha_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken));
		cyclic = false;
		ParseOutcome first = router.TryParse("alpha_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome second = router.TryParse("beta_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("The factory of a template engine asked for the parser that it was creating.", failure.Message);
		Assert.Equal("alpha", EngineAnswer(first));
		Assert.Equal("beta", EngineAnswer(second));
	}

	/// <summary>
	/// Verifies that a factory that created no parser is not remembered either: the call that got no parser throws, and the next call asks the factory again.
	/// </summary>
	[Fact]
	public void TryParse_WhenTheFactoryReturnsNullOnTheFirstCall_AsksTheFactoryAgainOnTheNextCall()
	{
		// Arrange
		int calls = 0;
		NamedParser alpha = new("alpha");
		TemplateEngineRegistration engine = new("alpha-format", ["alpha_os"], OWNER, _ =>
		{
			calls++;
			return calls == 1 ? null! : alpha;
		});
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
		TemplateEngineRouter router = new([engine], provider);

		// Act
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => router.TryParse("alpha_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken));
		ParseOutcome second = router.TryParse("alpha_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("A template engine was registered with a factory that created no parser.", failure.Message);
		Assert.Equal("alpha", EngineAnswer(second));
		Assert.Equal(2, calls);
	}
}
