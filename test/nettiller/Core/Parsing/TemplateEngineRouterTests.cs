// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the router that is the one <see cref="ICliOutputParser"/> of a container with template engines: it routes by platform, asks no engine for a platform that no engine serves, and creates the parser of an engine
/// lazily and once, from the provider of the container.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class TemplateEngineRouterTests
{
	private const string OWNER = "Contoso.Engine";

	private static TemplateEngineRegistration EngineOf(string format, string[] platforms, ICliOutputParser parser) => new(format, platforms, OWNER, _ => parser);

	private static string EngineAnswer(ParseOutcome outcome) => Assert.Single(outcome.Records).Values["engine"];

	/// <summary>
	/// Verifies that two engines each parse the platforms they serve and only those: every platform, written as the engine listed it, reaches the parser of that engine and no other.
	/// </summary>
	[Fact]
	public void TryParse_WithTwoEngines_AsksEachEngineOnlyForItsOwnPlatforms()
	{
		// Arrange
		NamedParser alpha = new("alpha");
		NamedParser beta = new("beta");
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
		TemplateEngineRouter router = new([EngineOf("alpha-format", ["alpha_os", "alpha_os_legacy"], alpha), EngineOf("beta-format", ["beta_os"], beta)], provider);

		// Act
		ParseOutcome first = router.TryParse("alpha_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome second = router.TryParse("beta_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome third = router.TryParse("alpha_os_legacy", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("alpha", EngineAnswer(first));
		Assert.Equal("beta", EngineAnswer(second));
		Assert.Equal("alpha", EngineAnswer(third));
		Assert.Equal(["alpha_os", "alpha_os_legacy"], alpha.Calls.Select(static call => call.Platform));
		Assert.Equal(["beta_os"], beta.Calls.Select(static call => call.Platform));
	}

	/// <summary>
	/// Verifies that with two engines a platform that neither serves is a missing template, the outcome that the invoker gives when it has no platform to ask, with no text of its own, and that no engine is asked.
	/// </summary>
	[Fact]
	public void TryParse_ForAPlatformNoEngineServes_WithTwoEngines_IsATemplateNotFoundWithoutText()
	{
		// Arrange
		NamedParser alpha = new("alpha");
		NamedParser beta = new("beta");
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
		TemplateEngineRouter router = new([EngineOf("alpha-format", ["alpha_os"], alpha), EngineOf("beta-format", ["beta_os"], beta)], provider);

		// Act
		ParseOutcome outcome = router.TryParse("gamma_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Empty(outcome.Records);
		Assert.Null(outcome.Error);
		Assert.Empty(alpha.Calls);
		Assert.Empty(beta.Calls);
	}

	/// <summary>
	/// Verifies that the router of the default domain with exactly one engine sends a platform that the engine does not list to that engine, with the arguments of the call as they are and a template name included, and returns the
	/// outcome of the engine itself: a host with one engine is served as it was before platforms were claimed.
	/// </summary>
	[Fact]
	public void TryParse_ForAPlatformNoEngineServes_WithOneEngine_AsksThatEngineAndReturnsItsOutcome()
	{
		// Arrange
		ParseOutcome expected = new(ParseStatus.Failed, [], "engine said so");
		FixedOutcomeParser alpha = new(expected);
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
		TemplateEngineRouter router = new([EngineOf("alpha-format", ["alpha_os"], alpha)], provider);

		// Act
		ParseOutcome listed = router.TryParse("alpha_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome unlisted = router.TryParse("gamma_os", "show version", "the output", "router1", "named-template", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Same(expected, listed);
		Assert.Same(expected, unlisted);
		Assert.Equal(
			[("alpha_os", "show clock", "out", null, null), ("gamma_os", "show version", "the output", "router1", "named-template")],
			alpha.Calls);
	}

	/// <summary>
	/// Verifies that one engine whose registration lists no platform at all is still the engine that every platform reaches, and that its parser is created only when a platform is asked.
	/// </summary>
	[Fact]
	public void TryParse_WithOneEngineThatListsNoPlatform_AsksThatEngineForEveryPlatform()
	{
		// Arrange
		int created = 0;
		NamedParser alpha = new("alpha");
		TemplateEngineRegistration registration = new("alpha-format", [], OWNER, _ =>
		{
			created++;
			return alpha;
		});
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
		TemplateEngineRouter router = new([registration], provider);

		// Act
		int before = created;
		ParseOutcome outcome = router.TryParse("gamma_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(0, before);
		Assert.Equal("alpha", EngineAnswer(outcome));
		Assert.Equal(1, created);
	}

	/// <summary>
	/// Verifies that the router of a keyed domain never sends an unlisted platform to its only engine: with no fallback it is a missing template without text, and no engine is asked.
	/// </summary>
	[Fact]
	public void TryParse_OfAKeyedRouterWithOneEngine_ForAPlatformNoEngineServes_IsATemplateNotFoundWithoutText()
	{
		// Arrange
		NamedParser alpha = new("alpha");
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
		TemplateEngineRouter router = new([EngineOf("alpha-format", ["alpha_os"], alpha)], provider, keyed: true);

		// Act
		ParseOutcome outcome = router.TryParse("gamma_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
		Assert.Null(outcome.Error);
		Assert.Empty(alpha.Calls);
	}

	/// <summary>
	/// Verifies that a router without any engine answers a missing template for every platform.
	/// </summary>
	[Fact]
	public void TryParse_WithoutEngines_IsATemplateNotFound()
	{
		// Arrange
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
		TemplateEngineRouter router = new([], provider);

		// Act
		ParseOutcome outcome = router.TryParse("alpha_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(ParseStatus.TemplateNotFound, outcome.Status);
	}

	/// <summary>
	/// Verifies that the engine gets the arguments of the call as they are given, the platform spelling included, and that the router returns the outcome of the engine itself.
	/// </summary>
	[Fact]
	public void TryParse_PassesTheArgumentsToTheEngineAndReturnsItsOutcome()
	{
		// Arrange
		ParseOutcome expected = new(ParseStatus.Failed, [], "engine said so");
		FixedOutcomeParser engine = new(expected);
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
		TemplateEngineRouter router = new([EngineOf("alpha-format", ["alpha_os"], engine)], provider);

		// Act
		ParseOutcome outcome = router.TryParse("ALPHA_OS", "show clock", "the output", "router1", "named-template", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Same(expected, outcome);
		Assert.Equal(("ALPHA_OS", "show clock", "the output", "router1", "named-template"), Assert.Single(engine.Calls));
	}

	/// <summary>
	/// Verifies that a platform is matched ignoring case, as the fallbacks of the adapter are.
	/// </summary>
	[Fact]
	public void TryParse_MatchesThePlatformIgnoringCase()
	{
		// Arrange
		NamedParser alpha = new("alpha");
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
		TemplateEngineRouter router = new([EngineOf("alpha-format", ["alpha_os"], alpha)], provider);

		// Act
		ParseOutcome outcome = router.TryParse("Alpha_OS", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("alpha", EngineAnswer(outcome));
	}

	/// <summary>
	/// Verifies that an engine creates its parser when the first of its platforms is parsed and not before, only once however many calls follow, and never for an engine whose platforms are not asked; and that
	/// the factory receives the very provider that the router was given.
	/// </summary>
	[Fact]
	public void TryParse_CreatesTheParserOfAnEngineLazilyAndOnce_FromTheProviderOfTheRouter()
	{
		// Arrange
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
		List<IServiceProvider> alphaProviders = [];
		List<IServiceProvider> betaProviders = [];
		NamedParser alpha = new("alpha");
		NamedParser beta = new("beta");
		TemplateEngineRegistration alphaEngine = new("alpha-format", ["alpha_os"], OWNER, services =>
		{
			alphaProviders.Add(services);
			return alpha;
		});
		TemplateEngineRegistration betaEngine = new("beta-format", ["beta_os"], OWNER, services =>
		{
			betaProviders.Add(services);
			return beta;
		});

		// Act
		TemplateEngineRouter router = new([alphaEngine, betaEngine], provider);
		int createdAtStart = alphaProviders.Count + betaProviders.Count;
		_ = router.TryParse("alpha_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken);
		_ = router.TryParse("alpha_os", "show version", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(0, createdAtStart);
		Assert.Same(provider, Assert.Single(alphaProviders));
		Assert.Empty(betaProviders);
	}

	/// <summary>
	/// Verifies that a factory that creates no parser is refused at the first call that needs it, with fixed text, and not with a null reference.
	/// </summary>
	[Fact]
	public void TryParse_WhenTheFactoryCreatesNoParser_IsRefusedWithFixedText()
	{
		// Arrange
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
		TemplateEngineRouter router = new([new TemplateEngineRegistration("alpha-format", ["alpha_os"], OWNER, static _ => null!)], provider);

		// Act
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => router.TryParse("alpha_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal("A template engine was registered with a factory that created no parser.", failure.Message);
	}

	/// <summary>
	/// Verifies that when two engines list one platform and neither holds a pack for it, the engine that was registered later answers it, and the earlier one is never asked.
	/// </summary>
	[Fact]
	public void TryParse_WhenTwoEnginesListOnePlatformAndNeitherClaimsItWithAPack_TheLaterRegistrationAnswers()
	{
		// Arrange
		NamedParser earlier = new("earlier");
		NamedParser later = new("later");
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
		TemplateEngineRouter router = new([EngineOf("alpha-format", ["shared_os"], earlier), EngineOf("beta-format", ["shared_os"], later)], provider);

		// Act
		ParseOutcome outcome = router.TryParse("shared_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("later", EngineAnswer(outcome));
		Assert.Empty(earlier.Calls);
	}

	/// <summary>
	/// Verifies, for both orders, that an engine that claims the platform with a pack answers it before an engine that only lists it, and that of two engines that claim it with a pack the later one answers.
	/// </summary>
	/// <param name="explicitFirst">Whether the engine that claims the platform with a pack is registered first.</param>
	/// <param name="bothExplicit">Whether the other engine claims the platform with a pack too.</param>
	/// <param name="answer">The engine that answers.</param>
	[Theory]
	[InlineData(true, false, "explicit")]
	[InlineData(false, false, "explicit")]
	[InlineData(true, true, "other")]
	[InlineData(false, true, "explicit")]
	public void TryParse_WhenAnEngineClaimsThePlatformWithAPack_ItAnswersBeforeAnEngineThatOnlyListsIt(bool explicitFirst, bool bothExplicit, string answer)
	{
		// Arrange
		TemplateEngineRegistration claiming = EngineOf("alpha-format", ["shared_os"], new NamedParser("explicit"));
		TemplateEngineRegistration other = EngineOf("beta-format", ["shared_os"], new NamedParser("other"));
		TemplateEngineRegistration[] registrations = explicitFirst ? [claiming, other] : [other, claiming];
		TemplateEngineRegistration.Claims claims = new();
		claims.Add(claiming, ["shared_os"]);
		if (bothExplicit)
		{
			claims.Add(other, ["SHARED_OS"]);
		}

		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
		TemplateEngineRouter router = new(registrations, provider, claims: claims);

		// Act
		ParseOutcome outcome = router.TryParse("shared_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(answer, EngineAnswer(outcome));
	}

	/// <summary>
	/// Verifies that the claims belong to the registration they were made for, by reference: the claims of a registration that is equal in value to one of the registrations, but is not that instance, are not the claims of that one.
	/// </summary>
	[Fact]
	public void TryParse_MatchesTheClaimsToTheirRegistrationByReference()
	{
		// Arrange
		TemplateEngineRegistration earlier = EngineOf("alpha-format", ["shared_os"], new NamedParser("earlier"));
		TemplateEngineRegistration copy = earlier with { };
		TemplateEngineRegistration later = EngineOf("beta-format", ["shared_os"], new NamedParser("later"));
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
		TemplateEngineRegistration.Claims claims = new();
		claims.Add(copy, ["shared_os"]);
		TemplateEngineRouter router = new([earlier, later], provider, claims: claims);

		// Act
		ParseOutcome outcome = router.TryParse("shared_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(copy, earlier);
		Assert.NotSame(copy, earlier);
		Assert.Equal("later", EngineAnswer(outcome));
	}

	/// <summary>
	/// Verifies that a platform no engine of the router serves goes to the fallback with the arguments of the call as they are, and that the router returns the outcome of the fallback itself; the fallback is not asked for a platform
	/// that an engine serves.
	/// </summary>
	[Fact]
	public void TryParse_ForAPlatformNoEngineServes_AsksTheFallbackWithTheSameArgumentsAndReturnsItsOutcome()
	{
		// Arrange
		NamedParser alpha = new("alpha");
		ParseOutcome expected = new(ParseStatus.Failed, [], "fallback said so");
		FixedOutcomeParser fallback = new(expected);
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
		TemplateEngineRouter router = new([EngineOf("alpha-format", ["alpha_os"], alpha)], provider, fallback, keyed: true);

		// Act
		ParseOutcome served = router.TryParse("alpha_os", "show clock", "out", cancellationToken: TestContext.Current.CancellationToken);
		ParseOutcome unserved = router.TryParse("gamma_os", "show version", "the output", "router1", "named-template", cancellationToken: TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("alpha", EngineAnswer(served));
		Assert.Same(expected, unserved);
		Assert.Equal(("gamma_os", "show version", "the output", "router1", "named-template"), Assert.Single(fallback.Calls));
	}

	/// <summary>
	/// Verifies that the router refuses a missing argument with the name of the parameter, whichever of its constructor and its method it is passed to.
	/// </summary>
	/// <param name="parameter">The parameter that is missing.</param>
	[Theory]
	[InlineData("registrations")]
	[InlineData("provider")]
	[InlineData("platform")]
	[InlineData("command")]
	[InlineData("rawOutput")]
	public void RouterAndTryParse_RefuseAMissingArgument_ByTheNameOfTheParameter(string parameter)
	{
		// Arrange
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
		TemplateEngineRouter router = new([], provider);
		Action call = parameter switch
		{
			"registrations" => () => _ = new TemplateEngineRouter(null!, provider),
			"provider" => () => _ = new TemplateEngineRouter([], null!),
			"platform" => () => _ = router.TryParse(null!, "show clock", "out"),
			"command" => () => _ = router.TryParse("alpha_os", null!, "out"),
			_ => () => _ = router.TryParse("alpha_os", "show clock", null!),
		};

		// Act
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(call);

		// Assert
		Assert.Equal(parameter, failure.ParamName);
	}

	/// <summary>
	/// Verifies that the token of the call reaches the parser that answers it: the engine of a listed platform, the engine of a router with one engine for a platform it does not list, and the fallback of a keyed router.
	/// </summary>
	/// <param name="platform">The platform of the call.</param>
	/// <param name="viaFallback">Whether the router is a keyed one with no engine, which asks its fallback.</param>
	[Theory]
	[InlineData("alpha_os", false)]
	[InlineData("other_os", false)]
	[InlineData("alpha_os", true)]
	public void TryParse_HandsTheTokenToTheParserThatAnswers(string platform, bool viaFallback)
	{
		// Arrange
		using CancellationTokenSource caller = new();
		FixedOutcomeParser parser = new(new ParseOutcome(ParseStatus.TemplateNotFound, []));
		using ServiceProvider provider = new ServiceCollection().BuildServiceProvider();
		TemplateEngineRouter router = viaFallback
			? new([], provider, fallback: parser, keyed: true)
			: new([EngineOf("alpha-format", ["alpha_os"], parser)], provider);

		// Act
		_ = router.TryParse(platform, "show clock", "out", cancellationToken: caller.Token);

		// Assert
		Assert.Equal(caller.Token, Assert.Single(parser.Tokens));
	}

	private sealed class FixedOutcomeParser(ParseOutcome outcome) : ICliOutputParser
	{
		public List<(string Platform, string Command, string RawOutput, string? Hostname, string? TemplateName)> Calls { get; } = [];

		public List<CancellationToken> Tokens { get; } = [];

		public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default)
		{
			Calls.Add((platform, command, rawOutput, hostname, templateName));
			Tokens.Add(cancellationToken);
			return outcome;
		}
	}
}
