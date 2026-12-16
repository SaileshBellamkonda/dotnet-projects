// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of how a template engine reaches the container: the router exists only where an engine was registered, a parser that the host chose wins over it in either order, and a keyed credential domain has a router of its
/// own that sees the engines of the default domain too.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class TemplateEngineRegistrationTests
{
	private const string LAB = "lab";
	private const string OWNER = "Contoso.Engine";

	// The fixed text of the information about a platform that two engines list, written out here so that a change of the wording is a deliberate change of this test.
	private const string CLAIMED_TWICE = "Two registered template engines claim this platform. An engine that holds a template pack for it answers it before an engine that lists it as content of its own, and of two engines of the same kind the one that was registered later answers it.";

	private static TemplateEngineRegistration EngineOf(string format, string[] platforms, ICliOutputParser parser) => new(format, platforms, OWNER, _ => parser);

	private static string EngineAnswer(ParseOutcome outcome) => Assert.Single(outcome.Records).Values["engine"];

	// The fixed text of the problem of a keyed credential domain whose parser a template provider and a template engine both want to supply, written out here so that a change of the wording is a deliberate change of this test.
	private const string PARSER_TAKEN = "The credential domain has a template provider and a template engine of its own, and only one of them can supply its output parser, so the other one is never asked. Use one of them for the credential domain, or choose its output parser with UseOutputParser.";

	private static TestTemplatesBuilder BuilderOf(IServiceCollection services, string? key, string format) => new(services, key, format);

	/// <summary>
	/// Verifies that a container with no engine registration is untouched: no parser is resolved for the default domain or for a keyed one, no registration is held, and a parser that a host registered the way a
	/// package registers its own parser still resolves as it did.
	/// </summary>
	[Fact]
	public void WithoutAnEngineRegistration_TheResolutionOfTheParserIsAsItWas()
	{
		// Arrange
		ServiceCollection bare = [];
		_ = bare.AddNetTiller();
		NamedParser host = new("host");
		ServiceCollection withHost = [];
		_ = withHost.AddNetTiller();
		withHost.TryAddSingleton<ICliOutputParser>(host);
		using ServiceProvider bareProvider = bare.BuildServiceProvider();
		using ServiceProvider hostProvider = withHost.BuildServiceProvider();

		// Act & Assert
		Assert.Null(bareProvider.GetService<ICliOutputParser>());
		Assert.Null(bareProvider.GetKeyedService<ICliOutputParser>(LAB));
		Assert.Empty(bareProvider.GetServices<TemplateEngineRegistration>());
		Assert.Same(host, hostProvider.GetRequiredService<ICliOutputParser>());
	}

	/// <summary>
	/// Verifies that registering an engine holds its registration and makes the router the parser of the default domain, and that the router creates the parser of the engine from the provider of the container.
	/// </summary>
	[Fact]
	public void AddTo_ForTheDefaultDomain_RegistersTheEngineAndARouterThatCreatesItsParserFromTheContainer()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		_ = services.AddSingleton(new ContainerMarker("from-the-container"));
		TemplateEngineRegistration engine = new("alpha-format", ["alpha_os"], OWNER, static provider => new NamedParser(provider.GetRequiredService<ContainerMarker>().Text));
		engine.AddTo(BuilderOf(services, null, "alpha-format"), []);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();
		ParseOutcome outcome = parser.TryParse("alpha_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		_ = Assert.IsType<TemplateEngineRouter>(parser);
		Assert.Same(engine, Assert.Single(provider.GetServices<TemplateEngineRegistration>()));
		Assert.Equal("from-the-container", EngineAnswer(outcome));
	}

	/// <summary>
	/// Verifies that two engines registered one after the other share one router, which serves the platforms of both, and that the registration leaves a single parser of the default domain.
	/// </summary>
	[Fact]
	public void AddTo_ForTwoEngines_RegistersOneRouterThatServesBoth()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		EngineOf("alpha-format", ["alpha_os"], new NamedParser("alpha")).AddTo(BuilderOf(services, null, "alpha-format"), []);
		EngineOf("beta-format", ["beta_os"], new NamedParser("beta")).AddTo(BuilderOf(services, null, "beta-format"), []);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ICliOutputParser parser = provider.GetRequiredService<ICliOutputParser>();

		// Assert
		_ = Assert.Single(services, static descriptor => descriptor.ServiceType == typeof(ICliOutputParser) && !descriptor.IsKeyedService);
		Assert.Equal("alpha", EngineAnswer(parser.TryParse("alpha_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken)));
		Assert.Equal("beta", EngineAnswer(parser.TryParse("beta_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken)));
	}

	/// <summary>
	/// Verifies that a parser that the host chose with <c>UseOutputParser</c> wins over the router, for the default domain and for a keyed one, whether the host chose it before the engine was registered or after.
	/// </summary>
	/// <param name="keyed">Whether the domain is a keyed one.</param>
	/// <param name="hostFirst">Whether the host chose its parser before the engine was registered.</param>
	[Theory]
	[InlineData(false, true)]
	[InlineData(false, false)]
	[InlineData(true, true)]
	[InlineData(true, false)]
	public void UseOutputParser_AndAnEngineRegistration_TheHostParserWins_InEitherOrder(bool keyed, bool hostFirst)
	{
		// Arrange
		string? key = keyed ? LAB : null;
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTiller(serviceKey: key);
		TemplateEngineRegistration engine = EngineOf("alpha-format", ["alpha_os"], new NamedParser("alpha"));
		if (hostFirst)
		{
			_ = builder.UseOutputParser<HostParser>();
		}

		engine.AddTo(BuilderOf(services, key, "alpha-format"), []);
		if (!hostFirst)
		{
			_ = builder.UseOutputParser<HostParser>();
		}

		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ICliOutputParser resolved = keyed ? provider.GetRequiredKeyedService<ICliOutputParser>(LAB) : provider.GetRequiredService<ICliOutputParser>();

		// Assert
		_ = Assert.IsType<HostParser>(resolved);
		Assert.Same(engine, Assert.Single(keyed ? provider.GetKeyedServices<TemplateEngineRegistration>(LAB) : provider.GetServices<TemplateEngineRegistration>()));
	}

	/// <summary>
	/// Verifies that a parser that the host chose for the default domain is not replaced by the router of a keyed domain, whichever came first: the keyed domain resolves the host parser, as the credential domains of a
	/// package that registers its own parser do.
	/// </summary>
	/// <param name="hostFirst">Whether the host chose its parser before the engine of the keyed domain was registered.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void UseOutputParser_OfTheDefaultDomain_IsNotReplacedByTheRouterOfAKeyedDomain(bool hostFirst)
	{
		// Arrange
		ServiceCollection services = [];
		INetTillerBuilder builder = services.AddNetTiller();
		TemplateEngineRegistration engine = EngineOf("alpha-format", ["alpha_os"], new NamedParser("alpha"));
		if (hostFirst)
		{
			_ = builder.UseOutputParser<HostParser>();
		}

		engine.AddTo(BuilderOf(services, LAB, "alpha-format"), []);
		if (!hostFirst)
		{
			_ = builder.UseOutputParser<HostParser>();
		}

		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ICliOutputParser keyedParser = provider.GetRequiredKeyedService<ICliOutputParser>(LAB);

		// Assert
		_ = Assert.IsType<HostParser>(keyedParser);
		_ = Assert.IsType<HostParser>(provider.GetRequiredService<ICliOutputParser>());
	}

	/// <summary>
	/// Verifies that the router of a keyed domain serves the platforms of its own engines and those of the default domain, that the default domain does not serve the platforms of a keyed engine (its only engine answers a platform that it does not list), and that
	/// registering an engine for a keyed domain gives the default domain no parser of its own.
	/// </summary>
	[Fact]
	public void AddTo_ForAKeyedDomain_GivesItARouterOverItsOwnEnginesAndThoseOfTheDefaultDomain()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		EngineOf("beta-format", ["beta_os"], new NamedParser("beta")).AddTo(BuilderOf(services, null, "beta-format"), []);
		EngineOf("alpha-format", ["alpha_os"], new NamedParser("alpha")).AddTo(BuilderOf(services, LAB, "alpha-format"), []);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ICliOutputParser keyed = provider.GetRequiredKeyedService<ICliOutputParser>(LAB);
		ICliOutputParser shared = provider.GetRequiredService<ICliOutputParser>();

		// Assert
		Assert.Equal("alpha", EngineAnswer(keyed.TryParse("alpha_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken)));
		Assert.Equal("beta", EngineAnswer(keyed.TryParse("beta_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken)));
		Assert.Equal("beta", EngineAnswer(shared.TryParse("beta_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken)));
		Assert.Equal("beta", EngineAnswer(shared.TryParse("alpha_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken)));
	}

	/// <summary>
	/// Verifies that the parser of an engine of the default domain is created once, however many routers answer for it: the default domain and every keyed domain reach it, and none creates it again.
	/// </summary>
	[Fact]
	public void AddTo_ForKeyedDomains_CreatesTheParserOfADefaultDomainEngineOnce()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		int created = 0;
		TemplateEngineRegistration beta = new("beta-format", ["beta_os"], OWNER, _ =>
		{
			created++;
			return new NamedParser("beta");
		});
		beta.AddTo(BuilderOf(services, null, "beta-format"), []);
		EngineOf("alpha-format", ["alpha_os"], new NamedParser("alpha")).AddTo(BuilderOf(services, LAB, "alpha-format"), []);
		EngineOf("gamma-format", ["gamma_os"], new NamedParser("gamma")).AddTo(BuilderOf(services, "other", "gamma-format"), []);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		string[] answers =
		[
			EngineAnswer(provider.GetRequiredService<ICliOutputParser>().TryParse("beta_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken)),
			EngineAnswer(provider.GetRequiredKeyedService<ICliOutputParser>(LAB).TryParse("beta_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken)),
			EngineAnswer(provider.GetRequiredKeyedService<ICliOutputParser>("other").TryParse("beta_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken)),
			EngineAnswer(provider.GetRequiredKeyedService<ICliOutputParser>("other").TryParse("gamma_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken)),
		];

		// Assert
		Assert.Equal(["beta", "beta", "beta", "gamma"], answers);
		Assert.Equal(1, created);
	}

	/// <summary>
	/// Verifies that a keyed domain with no default domain parser at all resolves its router: a platform of the keyed engine is parsed, a platform no engine serves is a missing template, and the default domain has no parser.
	/// </summary>
	[Fact]
	public void AddTo_ForAKeyedDomainOnly_ResolvesTheKeyedRouterWithoutAParserOfTheDefaultDomain()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		EngineOf("alpha-format", ["alpha_os"], new NamedParser("alpha")).AddTo(BuilderOf(services, LAB, "alpha-format"), []);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		ICliOutputParser keyed = provider.GetRequiredKeyedService<ICliOutputParser>(LAB);

		// Assert
		_ = Assert.IsType<TemplateEngineRouter>(keyed);
		Assert.Equal("alpha", EngineAnswer(keyed.TryParse("alpha_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken)));
		Assert.Equal(ParseStatus.TemplateNotFound, keyed.TryParse("gamma_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken).Status);
		Assert.Null(provider.GetService<ICliOutputParser>());
	}

	/// <summary>
	/// Verifies that the router of the default domain is a singleton of the container: resolving the parser twice from the root and once from each of two scopes gives the same router every time, and the parser of its engine is
	/// created once however many calls go through any of the resolutions. A transient or scoped registration would give one router for each resolution or for each scope.
	/// </summary>
	[Fact]
	public void AddTo_ForTheDefaultDomain_RegistersTheRouterAsASingleton()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		int created = 0;
		new TemplateEngineRegistration("alpha-format", ["alpha_os"], OWNER, _ =>
		{
			created++;
			return new NamedParser("alpha");
		}).AddTo(BuilderOf(services, null, "alpha-format"), []);
		using ServiceProvider provider = services.BuildServiceProvider();
		using IServiceScope scopeA = provider.CreateScope();
		using IServiceScope scopeB = provider.CreateScope();

		// Act
		ICliOutputParser first = provider.GetRequiredService<ICliOutputParser>();
		ICliOutputParser second = provider.GetRequiredService<ICliOutputParser>();
		ICliOutputParser inScopeA = scopeA.ServiceProvider.GetRequiredService<ICliOutputParser>();
		ICliOutputParser inScopeB = scopeB.ServiceProvider.GetRequiredService<ICliOutputParser>();
		ICliOutputParser[] resolved = [first, second, inScopeA, inScopeB];
		foreach (ICliOutputParser parser in resolved)
		{
			_ = parser.TryParse("alpha_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken);
		}

		// Assert
		Assert.Same(first, second);
		Assert.Same(first, inScopeA);
		Assert.Same(first, inScopeB);
		Assert.Equal(1, created);
	}

	/// <summary>
	/// Verifies that the router of a keyed domain is a singleton of the container: resolving the keyed parser twice from the root and once from each of two scopes gives the same router every time, and the parser of its engine is created
	/// once however many calls go through any of the resolutions. A transient or scoped registration would give one router for each resolution or for each scope.
	/// </summary>
	[Fact]
	public void AddTo_ForAKeyedDomain_RegistersTheKeyedRouterAsASingleton()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		int created = 0;
		new TemplateEngineRegistration("alpha-format", ["alpha_os"], OWNER, _ =>
		{
			created++;
			return new NamedParser("alpha");
		}).AddTo(BuilderOf(services, LAB, "alpha-format"), []);
		using ServiceProvider provider = services.BuildServiceProvider();
		using IServiceScope scopeA = provider.CreateScope();
		using IServiceScope scopeB = provider.CreateScope();

		// Act
		ICliOutputParser first = provider.GetRequiredKeyedService<ICliOutputParser>(LAB);
		ICliOutputParser second = provider.GetRequiredKeyedService<ICliOutputParser>(LAB);
		ICliOutputParser inScopeA = scopeA.ServiceProvider.GetRequiredKeyedService<ICliOutputParser>(LAB);
		ICliOutputParser inScopeB = scopeB.ServiceProvider.GetRequiredKeyedService<ICliOutputParser>(LAB);
		ICliOutputParser[] resolved = [first, second, inScopeA, inScopeB];
		foreach (ICliOutputParser parser in resolved)
		{
			_ = parser.TryParse("alpha_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken);
		}

		// Assert
		Assert.Same(first, second);
		Assert.Same(first, inScopeA);
		Assert.Same(first, inScopeB);
		Assert.Equal(1, created);
	}

	/// <summary>
	/// Verifies that an engine registered for a keyed domain only leaves the default domain without a parser, and holds its registration for that domain only.
	/// </summary>
	[Fact]
	public void AddTo_ForAKeyedDomain_LeavesTheDefaultDomainWithoutAParser()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		TemplateEngineRegistration engine = EngineOf("alpha-format", ["alpha_os"], new NamedParser("alpha"));
		engine.AddTo(BuilderOf(services, LAB, "alpha-format"), []);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act & Assert
		Assert.Null(provider.GetService<ICliOutputParser>());
		Assert.Empty(provider.GetServices<TemplateEngineRegistration>());
		Assert.Same(engine, Assert.Single(provider.GetKeyedServices<TemplateEngineRegistration>(LAB)));
	}

	/// <summary>
	/// Verifies the path a session takes with one engine: the structured chain of a container with one engine parses a platform of the engine through the router and the adapter, and sends a platform that the engine does
	/// not list to the engine too, which decides what it has for it.
	/// </summary>
	[Fact]
	public void ParserChain_OfAContainerWithOneEngine_ParsesTheListedAndTheUnlistedPlatformsThroughIt()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		EngineOf("alpha-format", ["alpha_os"], new NamedParser("alpha")).AddTo(BuilderOf(services, null, "alpha-format"), []);
		using ServiceProvider provider = services.BuildServiceProvider();
		StructuredOutputParserChain chain = provider.GetRequiredService<StructuredOutputParserChain>();

		// Act
		StructuredParseOutcome served = chain.TryParse("alpha_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken);
		StructuredParseOutcome unlisted = chain.TryParse("gamma_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(StructuredParseStatus.Parsed, served.Status);
		Assert.Equal("alpha", Assert.IsType<JsonArray>(served.Node)[0]!["engine"]!.GetValue<string>());
		Assert.Equal(StructuredParseStatus.Parsed, unlisted.Status);
		Assert.Equal("alpha", Assert.IsType<JsonArray>(unlisted.Node)[0]!["engine"]!.GetValue<string>());
	}

	/// <summary>
	/// Verifies the path a session takes with two engines: the structured chain parses a platform of each engine through the router and the adapter, and answers that no template was found for a platform that no engine serves.
	/// </summary>
	[Fact]
	public void ParserChain_OfAContainerWithTwoEngines_ParsesThePlatformsOfTheEnginesAndNoOthers()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		EngineOf("alpha-format", ["alpha_os"], new NamedParser("alpha")).AddTo(BuilderOf(services, null, "alpha-format"), []);
		EngineOf("beta-format", ["beta_os"], new NamedParser("beta")).AddTo(BuilderOf(services, null, "beta-format"), []);
		using ServiceProvider provider = services.BuildServiceProvider();
		StructuredOutputParserChain chain = provider.GetRequiredService<StructuredOutputParserChain>();

		// Act
		StructuredParseOutcome first = chain.TryParse("alpha_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken);
		StructuredParseOutcome second = chain.TryParse("beta_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken);
		StructuredParseOutcome unserved = chain.TryParse("gamma_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("alpha", Assert.IsType<JsonArray>(first.Node)[0]!["engine"]!.GetValue<string>());
		Assert.Equal("beta", Assert.IsType<JsonArray>(second.Node)[0]!["engine"]!.GetValue<string>());
		Assert.Equal(StructuredParseStatus.NotFound, unserved.Status);
	}

	/// <summary>
	/// Verifies that a registration that cannot be used is refused, with the name of the member, before anything is registered.
	/// </summary>
	/// <param name="member">The member that is invalid.</param>
	[Theory]
	[InlineData("Format")]
	[InlineData("Owner")]
	[InlineData("Platforms")]
	[InlineData("CreateParser")]
	public void AddTo_WithAnInvalidRegistration_IsRefusedBeforeAnythingIsRegistered(string member)
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		int before = services.Count;
		TemplateEngineRegistration valid = EngineOf("alpha-format", ["alpha_os"], new NamedParser("alpha"));
		TemplateEngineRegistration invalid = member switch
		{
			"Format" => valid with { Format = "not a name" },
			"Owner" => valid with { Owner = "not a name" },
			"Platforms" => valid with { Platforms = null! },
			_ => valid with { CreateParser = null! },
		};

		// Act
		ArgumentException failure = Assert.ThrowsAny<ArgumentException>(() => invalid.AddTo(BuilderOf(services, null, "alpha-format"), []));

		// Assert
		Assert.Equal(member, failure.ParamName);
		Assert.DoesNotContain("not a name", failure.Message, StringComparison.Ordinal);
		Assert.Equal(before, services.Count);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the dependency injection container.")]
	private sealed class HostParser : ICliOutputParser
	{
		public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) =>
			new(ParseStatus.TemplateNotFound, []);
	}
}
