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
public sealed class TemplateEngineRegistrationTests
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

	/// <summary>
	/// Verifies that a platform that two engines of one credential domain list is reported once, as information with fixed text on the template-engine seam with the platform as the key, under the owner of the core, whichever
	/// engine is registered second, that platforms are compared ignoring case, that the key is the spelling of the engine that registered second, and that it is information and never a problem.
	/// </summary>
	/// <param name="alphaFirst">Whether the engine that lists <c>Other_OS</c> is registered before the one that lists <c>other_os</c>.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AddTo_WhenAnotherEngineListsTheSamePlatform_ReportsInformationForEachSharedPlatform_WhicheverIsRegisteredSecond(bool alphaFirst)
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		TemplateEngineRegistration alpha = EngineOf("alpha-format", ["alpha_os", "shared_os", "Other_OS"], new NamedParser("alpha"));
		TemplateEngineRegistration beta = EngineOf("beta-format", ["SHARED_OS", "beta_os", "other_os"], new NamedParser("beta"));

		// Act
		(alphaFirst ? alpha : beta).AddTo(BuilderOf(services, null, alphaFirst ? "alpha-format" : "beta-format"), []);
		(alphaFirst ? beta : alpha).AddTo(BuilderOf(services, null, alphaFirst ? "beta-format" : "alpha-format"), []);
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		string[] keys = alphaFirst ? ["SHARED_OS", "other_os"] : ["Other_OS", "shared_os"];
		Assert.Equal(
			[.. keys.Select(static key => new FeatureFinding("template-engine", key, null, FeatureSeverity.Information, CLAIMED_TWICE, "GoldBull.NetTiller.Core"))],
			catalog.Findings.OrderBy(static finding => finding.Key, StringComparer.Ordinal));
		Assert.Empty(catalog.OpenProblems);
	}

	/// <summary>
	/// Verifies that a platform that a registration lists twice, in two spellings, is reported once, and that a platform that is blank or missing is not reported.
	/// </summary>
	[Fact]
	public void AddTo_WithRepeatedBlankAndMissingPlatforms_ReportsEachSharedPlatformOnce()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		EngineOf("alpha-format", ["shared_os", "", " ", null!], new NamedParser("alpha")).AddTo(BuilderOf(services, null, "alpha-format"), []);

		// Act
		EngineOf("beta-format", ["shared_os", "SHARED_OS", "", " ", null!], new NamedParser("beta")).AddTo(BuilderOf(services, null, "beta-format"), []);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal("shared_os", Assert.Single(provider.GetRequiredService<FeatureCatalog>().Findings).Key);
	}

	/// <summary>
	/// Verifies that an engine that registers itself again is not another engine: the same format and the same owner report nothing, whatever the spelling of the format, while the same format of another owner and the same
	/// owner with another format are other engines.
	/// </summary>
	/// <param name="format">The format of the second registration.</param>
	/// <param name="owner">The owner of the second registration.</param>
	/// <param name="reported">Whether the second registration is another engine, so that the shared platform is reported.</param>
	[Theory]
	[InlineData("alpha-format", OWNER, false)]
	[InlineData("ALPHA-FORMAT", OWNER, false)]
	[InlineData("alpha-format", "Contoso.Other", true)]
	[InlineData("beta-format", OWNER, true)]
	public void AddTo_WhenTheSecondRegistrationIsTheSameEngine_ReportsNothing(string format, string owner, bool reported)
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		EngineOf("alpha-format", ["shared_os"], new NamedParser("alpha")).AddTo(BuilderOf(services, null, "alpha-format"), []);

		// Act
		new TemplateEngineRegistration(format, ["shared_os"], owner, static _ => new NamedParser("second")).AddTo(BuilderOf(services, null, format), []);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(reported ? 1 : 0, provider.GetRequiredService<FeatureCatalog>().Findings.Count(static finding => finding.Text == CLAIMED_TWICE));
	}

	/// <summary>
	/// Verifies that the engines of a keyed credential domain are compared with the engines of that domain only: an engine of the default domain and an engine of a keyed domain that list one platform are not reported, because the keyed
	/// domain answers its own platforms on purpose, while two engines of the same keyed domain are, and the finding carries the domain.
	/// </summary>
	[Fact]
	public void AddTo_ForAKeyedDomain_ComparesWithTheEnginesOfThatDomainOnly()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		EngineOf("alpha-format", ["shared_os"], new NamedParser("alpha")).AddTo(BuilderOf(services, null, "alpha-format"), []);
		EngineOf("beta-format", ["shared_os"], new NamedParser("beta")).AddTo(BuilderOf(services, LAB, "beta-format"), []);
		EngineOf("delta-format", ["shared_os"], new NamedParser("delta")).AddTo(BuilderOf(services, "other", "delta-format"), []);

		// Act
		int beforeTheSecondEngineOfTheKeyedDomain = services.BuildServiceProvider().GetRequiredService<FeatureCatalog>().Findings.Count;
		EngineOf("gamma-format", ["shared_os"], new NamedParser("gamma")).AddTo(BuilderOf(services, LAB, "gamma-format"), []);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(0, beforeTheSecondEngineOfTheKeyedDomain);
		Assert.Equal(new FeatureFinding("template-engine", "shared_os", LAB, FeatureSeverity.Information, CLAIMED_TWICE, "GoldBull.NetTiller.Core"), Assert.Single(provider.GetRequiredService<FeatureCatalog>().Findings));
	}

	/// <summary>
	/// Verifies that the key of the information follows the name grammar, as the keys of every finding do: characters outside it become underscores and a key is cut to 64 characters, so that an engine can list any platform text.
	/// </summary>
	[Fact]
	public void AddTo_WithPlatformsOutsideTheNameGrammar_ReportsWithAValidKey()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		string[] platforms = ["acme os", new string('p', 70)];
		EngineOf("alpha-format", platforms, new NamedParser("alpha")).AddTo(BuilderOf(services, null, "alpha-format"), []);

		// Act
		EngineOf("beta-format", platforms, new NamedParser("beta")).AddTo(BuilderOf(services, null, "beta-format"), []);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["acme_os", new string('p', 64)], provider.GetRequiredService<FeatureCatalog>().Findings.Select(static finding => finding.Key).Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that a registration that is refused because of a pack reports nothing about its platforms: the checks come before anything is recorded.
	/// </summary>
	[Fact]
	public void AddTo_WithAPackThatIsRefused_ReportsNoSharedPlatform()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		EngineOf("alpha-format", ["shared_os"], new NamedParser("alpha")).AddTo(BuilderOf(services, null, "alpha-format"), []);

		// Act
		Action refused = () => EngineOf("beta-format", ["shared_os"], new NamedParser("beta")).AddTo(BuilderOf(services, null, "beta-format"), [null!]);
		_ = Assert.Throws<ArgumentNullException>(refused);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().Findings);
	}

	/// <summary>
	/// Verifies that a missing builder, pack list or pack is refused with the name of the parameter.
	/// </summary>
	/// <param name="parameter">The parameter that is missing.</param>
	[Theory]
	[InlineData("builder")]
	[InlineData("packs")]
	[InlineData("pack")]
	public void AddTo_WithAMissingArgument_IsRefusedByTheNameOfTheParameter(string parameter)
	{
		// Arrange
		ServiceCollection services = [];
		TemplateEngineRegistration engine = EngineOf("alpha-format", ["alpha_os"], new NamedParser("alpha"));
		TestTemplatesBuilder builder = BuilderOf(services, null, "alpha-format");
		Action call = parameter switch
		{
			"builder" => () => engine.AddTo(null!, []),
			"packs" => () => engine.AddTo(builder, null!),
			_ => () => engine.AddTo(builder, [null!]),
		};

		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(call);

		// Assert
		Assert.Equal(parameter, failure.ParamName);
	}

	/// <summary>
	/// Verifies that a keyed engine that is registered after a package registered the keyed parser of the domain with a factory of its own (a template provider verb does) is a problem with fixed text, recorded for the credential domain
	/// under the owner of the core, with the domain as the key, because the parser of the engine would never be asked; and that the parser of the package stays.
	/// </summary>
	[Fact]
	public void AddTo_ForAKeyedDomain_WhenAPackageRegisteredTheKeyedParserFirst_RecordsAProblemThatNamesTheDomain()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		services.TryAddKeyedSingleton<ICliOutputParser>(LAB, static (_, _) => new HostParser());

		// Act
		EngineOf("beta-format", ["beta_os"], new NamedParser("beta")).AddTo(BuilderOf(services, LAB, "beta-format"), []);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(new FeatureFinding("template-engine", LAB, LAB, FeatureSeverity.Problem, PARSER_TAKEN, "GoldBull.NetTiller.Core"), Assert.Single(provider.GetRequiredService<FeatureCatalog>().OpenProblems));
		_ = Assert.IsType<HostParser>(provider.GetRequiredKeyedService<ICliOutputParser>(LAB));
	}

	/// <summary>
	/// Verifies that a keyed parser that the host chose with <c>UseOutputParser</c>, which registers it by type, is not a conflict: the keyed engine that is registered afterwards records no problem, and the parser of the host stays.
	/// </summary>
	[Fact]
	public void AddTo_ForAKeyedDomain_WhenTheHostChoseTheKeyedParserFirst_RecordsNoProblem()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller(serviceKey: LAB).UseOutputParser<HostParser>();

		// Act
		EngineOf("beta-format", ["beta_os"], new NamedParser("beta")).AddTo(BuilderOf(services, LAB, "beta-format"), []);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().Findings);
		_ = Assert.IsType<HostParser>(provider.GetRequiredKeyedService<ICliOutputParser>(LAB));
	}

	/// <summary>Verifies that the key of the problem is the name of the credential domain held to the name grammar and cut to 64 characters, so that a domain whose name the grammar does not allow can still be reported.</summary>
	[Fact]
	public void AddTo_ForAKeyedDomainWhoseNameIsOutsideTheNameGrammar_RecordsTheProblemWithAValidKey()
	{
		// Arrange
		string domain = "lab domain!" + new string('d', 70);
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		services.TryAddKeyedSingleton<ICliOutputParser>(domain, static (_, _) => new HostParser());

		// Act
		EngineOf("beta-format", ["beta_os"], new NamedParser("beta")).AddTo(BuilderOf(services, domain, "beta-format"), []);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureFinding problem = Assert.Single(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
		Assert.Equal(("lab_domain_" + new string('d', 53), domain), (problem.Key, problem.Domain));
	}

	/// <summary>Verifies that the problem of a domain whose name is outside the name grammar is settled too: the problem is keyed by the name held to the grammar, and so is the settling.</summary>
	[Fact]
	public void UseOutputParser_KeyedBuilder_SettlesTheConflictOfADomainWhoseNameIsOutsideTheNameGrammar()
	{
		// Arrange
		const string DOMAIN = "lab domain!";
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		services.TryAddKeyedSingleton<ICliOutputParser>(DOMAIN, static (_, _) => new HostParser());
		EngineOf("beta-format", ["beta_os"], new NamedParser("beta")).AddTo(BuilderOf(services, DOMAIN, "beta-format"), []);
		int openBefore = services.BuildServiceProvider().GetRequiredService<FeatureCatalog>().OpenProblems.Count;

		// Act
		_ = services.AddNetTiller(serviceKey: DOMAIN).UseOutputParser<HostParser>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(1, openBefore);
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().OpenProblems);
	}

	/// <summary>Verifies that the engine reports a shared platform in a service collection that holds nothing of NetTiller yet: the first finding creates the feature log, so there is nothing to compare it with, and it is written.</summary>
	[Fact]
	public void AddTo_OnACollectionThatHoldsNoFeatureLogYet_ReportsTheSharedPlatform()
	{
		// Arrange
		ServiceCollection services = [];
		EngineOf("alpha-format", ["shared_os"], new NamedParser("alpha")).AddTo(BuilderOf(services, null, "alpha-format"), []);

		// Act
		EngineOf("beta-format", ["shared_os"], new NamedParser("beta")).AddTo(BuilderOf(services, null, "beta-format"), []);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal("shared_os", Assert.Single(provider.GetRequiredService<FeatureCatalog>().Findings).Key);
	}

	/// <summary>Verifies that the router of the engine itself is not a conflict: two engines of one keyed domain, and the same engine registered again, record no problem.</summary>
	[Fact]
	public void AddTo_ForAKeyedDomain_WhenTheKeyedParserIsTheRouterOfAnEngine_RecordsNoProblem()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		TemplateEngineRegistration beta = EngineOf("beta-format", ["beta_os"], new NamedParser("beta"));
		beta.AddTo(BuilderOf(services, LAB, "beta-format"), []);

		// Act
		EngineOf("gamma-format", ["gamma_os"], new NamedParser("gamma")).AddTo(BuilderOf(services, LAB, "gamma-format"), []);
		beta.AddTo(BuilderOf(services, LAB, "beta-format"), []);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().Findings);
		_ = Assert.IsType<TemplateEngineRouter>(provider.GetRequiredKeyedService<ICliOutputParser>(LAB));
	}

	/// <summary>
	/// Verifies that registering the same engine again, or the same conflict again, does not write the same finding twice: a platform that is shared is reported once, and the problem of a domain is recorded once.
	/// </summary>
	[Fact]
	public void AddTo_CalledAgainForTheSameEngine_DoesNotReportTheSamePlatformOrTheSameProblemTwice()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		services.TryAddKeyedSingleton<ICliOutputParser>(LAB, static (_, _) => new HostParser());
		EngineOf("alpha-format", ["shared_os"], new NamedParser("alpha")).AddTo(BuilderOf(services, null, "alpha-format"), []);
		TemplateEngineRegistration beta = EngineOf("beta-format", ["shared_os"], new NamedParser("beta"));
		TemplateEngineRegistration gamma = EngineOf("gamma-format", ["gamma_os"], new NamedParser("gamma"));

		// Act
		beta.AddTo(BuilderOf(services, null, "beta-format"), []);
		beta.AddTo(BuilderOf(services, null, "beta-format"), []);
		gamma.AddTo(BuilderOf(services, LAB, "gamma-format"), []);
		gamma.AddTo(BuilderOf(services, LAB, "gamma-format"), []);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		Assert.Equal("shared_os", Assert.Single(catalog.Findings, static finding => finding.Severity == FeatureSeverity.Information).Key);
		_ = Assert.Single(catalog.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
	}

	/// <summary>Verifies that an owner is compared exactly: two engines of one format whose owners differ only in case are two engines, and the platform they share is reported.</summary>
	[Fact]
	public void AddTo_WhenTheOtherEngineHasTheSameFormatAndAnOwnerThatDiffersOnlyInCase_ItIsAnotherEngine()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		new TemplateEngineRegistration("alpha-format", ["shared_os"], "Contoso.Engine", _ => new NamedParser("first")).AddTo(BuilderOf(services, null, "alpha-format"), []);

		// Act
		new TemplateEngineRegistration("alpha-format", ["shared_os"], "contoso.engine", _ => new NamedParser("second")).AddTo(BuilderOf(services, null, "alpha-format"), []);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal("shared_os", Assert.Single(provider.GetRequiredService<FeatureCatalog>().Findings).Key);
	}

	/// <summary>
	/// Verifies that the name of the credential domain is compared exactly when the problem is looked for: a keyed parser that was registered by factory for <c>Lab</c> is not the parser of <c>lab</c>, and a keyed engine of <c>Lab</c> is not an engine
	/// of <c>lab</c>, so a parser of <c>lab</c> that a package registered by factory beside the engine of <c>Lab</c> is a conflict, and the engine of <c>lab</c> after the parser of <c>Lab</c> is none.
	/// </summary>
	[Fact]
	public void AddTo_ForAKeyedDomain_ComparesTheNameOfTheDomainExactly()
	{
		// Arrange
		ServiceCollection otherParser = [];
		_ = otherParser.AddNetTiller();
		otherParser.TryAddKeyedSingleton<ICliOutputParser>("Lab", static (_, _) => new HostParser());
		ServiceCollection otherEngine = [];
		_ = otherEngine.AddNetTiller();
		EngineOf("alpha-format", ["alpha_os"], new NamedParser("alpha")).AddTo(BuilderOf(otherEngine, "Lab", "alpha-format"), []);
		otherEngine.TryAddKeyedSingleton<ICliOutputParser>(LAB, static (_, _) => new HostParser());

		// Act
		EngineOf("beta-format", ["beta_os"], new NamedParser("beta")).AddTo(BuilderOf(otherParser, LAB, "beta-format"), []);
		EngineOf("beta-format", ["beta_os"], new NamedParser("beta")).AddTo(BuilderOf(otherEngine, LAB, "beta-format"), []);
		using ServiceProvider noConflict = otherParser.BuildServiceProvider();
		using ServiceProvider conflict = otherEngine.BuildServiceProvider();

		// Assert
		Assert.Empty(noConflict.GetRequiredService<FeatureCatalog>().Findings);
		Assert.Equal(LAB, Assert.Single(conflict.GetRequiredService<FeatureCatalog>().OpenProblems).Domain);
	}

	/// <summary>Verifies that the keyed parser that is in force is the last one registered: a parser that the host registered by type after a parser of a package is the parser of the domain, so the engine that follows is no conflict.</summary>
	[Fact]
	public void AddTo_ForAKeyedDomain_JudgesTheLastRegisteredKeyedParser()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		services.TryAddKeyedSingleton<ICliOutputParser>(LAB, static (_, _) => new HostParser());
		services.AddKeyedSingleton<ICliOutputParser, HostParser>(LAB);

		// Act
		EngineOf("beta-format", ["beta_os"], new NamedParser("beta")).AddTo(BuilderOf(services, LAB, "beta-format"), []);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().Findings);
	}

	/// <summary>
	/// Verifies that <c>UseOutputParser</c> on the builder of a domain settles the problem of the conflict of that domain after the fact, whatever package wrote it, and nothing else: a problem of another domain with the same text, and a problem of the
	/// same domain and seam with another text, stay open, and the settled finding stays in the log.
	/// </summary>
	[Fact]
	public void UseOutputParser_KeyedBuilder_SettlesTheConflictOfItsDomainOnly()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		INetTillerBuilder lab = services.AddNetTiller(serviceKey: LAB);
		services.TryAddKeyedSingleton<ICliOutputParser>(LAB, static (_, _) => new HostParser());
		services.TryAddKeyedSingleton<ICliOutputParser>("other", static (_, _) => new HostParser());
		EngineOf("beta-format", ["beta_os"], new NamedParser("beta")).AddTo(BuilderOf(services, LAB, "beta-format"), []);
		EngineOf("gamma-format", ["gamma_os"], new NamedParser("gamma")).AddTo(BuilderOf(services, "other", "gamma-format"), []);
		_ = lab.RecordFinding("template-engine", LAB, FeatureSeverity.Problem, "Another problem of the same domain on the same seam.", OWNER);

		// Act
		_ = lab.UseOutputParser<HostParser>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		Assert.Equal([(LAB, "Another problem of the same domain on the same seam."), ("other", PARSER_TAKEN)], catalog.OpenProblems.OrderBy(static finding => finding.Domain, StringComparer.Ordinal).Select(static finding => (finding.Domain!, finding.Text)));
		Assert.Equal(3, catalog.Findings.Count);
	}

	/// <summary>
	/// Verifies that <c>UseOutputParser</c> on the builder of <c>lab</c> settles the problem of <c>lab</c> and leaves open the problem of the domain <c>Lab</c>, whose name differs only in case and whose key in the log is therefore the same
	/// when the log compares keys ignoring case: a service key is compared exactly.
	/// </summary>
	[Fact]
	public void UseOutputParser_KeyedBuilder_LeavesOpenTheConflictOfADomainWhoseNameDiffersOnlyInCase()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		INetTillerBuilder lab = services.AddNetTiller(serviceKey: LAB);
		services.TryAddKeyedSingleton<ICliOutputParser>(LAB, static (_, _) => new HostParser());
		services.TryAddKeyedSingleton<ICliOutputParser>("Lab", static (_, _) => new HostParser());
		EngineOf("beta-format", ["beta_os"], new NamedParser("beta")).AddTo(BuilderOf(services, LAB, "beta-format"), []);
		EngineOf("gamma-format", ["gamma_os"], new NamedParser("gamma")).AddTo(BuilderOf(services, "Lab", "gamma-format"), []);

		// Act
		_ = lab.UseOutputParser<HostParser>();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		FeatureFinding open = Assert.Single(catalog.OpenProblems);
		Assert.Equal(("Lab", PARSER_TAKEN), (open.Domain, open.Text));
		Assert.Equal(2, catalog.Findings.Count);
	}

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "Created by the dependency injection container.")]
	private sealed class HostParser : ICliOutputParser
	{
		public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default) =>
			new(ParseStatus.TemplateNotFound, []);
	}
}
