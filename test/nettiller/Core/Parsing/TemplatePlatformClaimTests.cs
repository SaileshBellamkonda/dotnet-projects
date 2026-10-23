// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the rules that settle a platform that two template engines claim: an engine that holds a template pack for the platform claims it explicitly, an engine that only lists the platform claims it as content of its own,
/// an explicit claim answers before a claim of own content in either order and a claim of the same kind that came later answers before an earlier one, and two explicit claims are a problem that fails the start of a host.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplatePlatformClaimTests
{
	private const string OWNER = "Contoso.Engine";

	private const string LAB = "lab";

	private const string SHARED = "shared_os";

	private const string SEAM = "template-engine";

	private const string CORE_OWNER = "GoldBull.NetTiller.Core";

	private const string EXPLICIT = "explicit";

	private const string OWN = "own";

	// The fixed texts of the two findings, written out here so that a change of the wording is a deliberate change of this test.
	private const string INFORMATION_TEXT = "Two registered template engines claim this platform. An engine that holds a template pack for it answers it before an engine that lists it as content of its own, and of two engines of the same kind the one that was registered later answers it.";

	private const string CLASH_TEXT = "Two registered template engines each hold a template pack for this platform, and only one of them can answer it. Remove the pack from one of the engines, or use one engine for the platform.";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static TemplatePack PackOf(string id, string format, params IReadOnlyList<string> platforms) =>
		new(id, platforms, [new TemplateVariant(format, 1, new TestTemplateSource("a.template"))]);

	// An engine called name, which reads the format name-format. "explicit" holds a pack of that format for the platforms; "own" lists the platforms and holds no pack.
	private static void Register(IServiceCollection services, string? domain, string name, string kind, params IReadOnlyList<string> platforms)
	{
		string format = name + "-format";
		TemplatePack[] packs = kind == EXPLICIT ? [PackOf(name + "-pack", format, platforms)] : [];
		new TemplateEngineRegistration(format, platforms, OWNER, _ => new NamedParser(name)).AddTo(new TestTemplatesBuilder(services, domain, format), packs);
	}

	private static string AnswerOf(ServiceProvider provider, string platform) =>
		Assert.Single(provider.GetRequiredService<ICliOutputParser>().TryParse(platform, "show clock", "out").Records).Values["engine"];

	private static FeatureFinding[] ClaimFindings(ServiceProvider provider) =>
		[.. provider.GetRequiredService<FeatureCatalog>().Findings.Where(static finding => finding.Seam == SEAM).OrderBy(static finding => finding.Key, StringComparer.Ordinal)];

	private static ServiceCollection TwoEngines(string alphaKind, string betaKind, bool alphaFirst)
	{
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		string[] order = alphaFirst ? ["alpha", "beta"] : ["beta", "alpha"];
		foreach (string name in order)
		{
			Register(services, null, name, name == "alpha" ? alphaKind : betaKind, SHARED);
		}

		return services;
	}

	/// <summary>
	/// Verifies, for every pair of kinds of claim and for both orders of registration, which engine answers the platform and what is written: two explicit claims are a problem and the one that came later answers all the same, every other
	/// pair is information, an explicit claim answers whichever came first, and of two claims of the same kind the one that came later answers.
	/// </summary>
	/// <param name="alphaKind">The kind of claim of the engine alpha.</param>
	/// <param name="betaKind">The kind of claim of the engine beta.</param>
	/// <param name="alphaFirst">Whether alpha is registered before beta.</param>
	/// <param name="severity">The severity of the one finding that is written for the platform.</param>
	/// <param name="answer">The engine that answers the platform.</param>
	[Theory]
	[InlineData("explicit", "explicit", true, "Problem", "beta")]
	[InlineData("explicit", "explicit", false, "Problem", "alpha")]
	[InlineData("explicit", "own", true, "Information", "alpha")]
	[InlineData("explicit", "own", false, "Information", "alpha")]
	[InlineData("own", "explicit", true, "Information", "beta")]
	[InlineData("own", "explicit", false, "Information", "beta")]
	[InlineData("own", "own", true, "Information", "beta")]
	[InlineData("own", "own", false, "Information", "alpha")]
	public void TwoEnginesThatClaimOnePlatform_AreSettledByTheKindOfClaimAndTheOrder(string alphaKind, string betaKind, bool alphaFirst, string severity, string answer)
	{
		// Arrange
		ServiceCollection services = TwoEngines(alphaKind, betaKind, alphaFirst);

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureSeverity expected = severity == "Problem" ? FeatureSeverity.Problem : FeatureSeverity.Information;
		Assert.Equal(new FeatureFinding(SEAM, SHARED, null, expected, expected == FeatureSeverity.Problem ? CLASH_TEXT : INFORMATION_TEXT, CORE_OWNER), Assert.Single(ClaimFindings(provider)));
		Assert.Equal(answer, AnswerOf(provider, SHARED));
	}

	/// <summary>
	/// Verifies that the claims of engines that serve different platforms are no claims on one platform: each engine answers its own platform, and nothing is written.
	/// </summary>
	[Fact]
	public void TwoEngines_WithTwoExplicitClaimsOnDifferentPlatforms_WriteNothing()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		Register(services, null, "alpha", EXPLICIT, "alpha_os");
		Register(services, null, "beta", EXPLICIT, "beta_os");

		// Act
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Empty(ClaimFindings(provider));
		Assert.Equal("alpha", AnswerOf(provider, "alpha_os"));
		Assert.Equal("beta", AnswerOf(provider, "beta_os"));
	}

	/// <summary>
	/// Verifies the start of a host: the problem of two explicit claims fails the start with the message of the problem, and information (two claims of own content, or an explicit claim and a claim of own content) does not.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task TwoEngines_AProblemFailsTheStartOfTheHost_AndInformationDoesNot()
	{
		// Arrange
		using IHost problem = Host.CreateDefaultBuilder().ConfigureServices(static (_, services) => Apply(services, EXPLICIT, EXPLICIT)).Build();
		using IHost information = Host.CreateDefaultBuilder().ConfigureServices(static (_, services) => Apply(services, EXPLICIT, OWN)).Build();

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(async () => await problem.StartAsync(Ct));
		await information.StartAsync(Ct);
		await information.StopAsync(Ct);

		// Assert
		Assert.Equal(["NetTiller feature problem on the seam 'template-engine' (key 'shared_os'): " + CLASH_TEXT], failure.Failures);
		Assert.Equal(INFORMATION_TEXT, Assert.Single(information.Services.GetRequiredService<FeatureCatalog>().Findings).Text);

		static void Apply(IServiceCollection services, string alphaKind, string betaKind)
		{
			_ = services.AddNetTiller();
			Register(services, null, "alpha", alphaKind, SHARED);
			Register(services, null, "beta", betaKind, SHARED);
		}
	}

	/// <summary>
	/// Verifies that an engine is never in conflict with itself: registering the same engine again, with the same pack, as the same registration or as a new one of the same format and owner (the way a verb that is called twice
	/// does), is no clash, whichever way the first registration is still in the service collection.
	/// </summary>
	/// <param name="sameInstance">Whether the second call registers the same registration instance.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheSameEngine_RegisteredAgainWithAnExplicitClaim_IsNoClash(bool sameInstance)
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		TemplatePack pack = PackOf("alpha-pack", "alpha-format", SHARED);
		TemplateEngineRegistration first = new("alpha-format", [SHARED], OWNER, static _ => new NamedParser("alpha"));
		first.AddTo(new TestTemplatesBuilder(services, null, "alpha-format"), [pack]);

		// Act
		(sameInstance ? first : new TemplateEngineRegistration("alpha-format", [SHARED], OWNER, static _ => new NamedParser("alpha"))).AddTo(new TestTemplatesBuilder(services, null, "alpha-format"), [pack]);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Empty(ClaimFindings(provider));
	}

	/// <summary>
	/// Verifies what makes a claim explicit: only a pack that the engine reads, and only for a platform that the engine lists. The engine alpha lists <c>a_os</c> and <c>c_os</c>, holds a readable pack for <c>a_os</c> and <c>b_os</c> (it does
	/// not list <c>b_os</c>), and a pack of a format it cannot read for <c>c_os</c>, which its own content covers; the engine beta lists the three and holds a readable pack for all of them. The claim on <c>a_os</c> is explicit on both sides
	/// and a problem; the claim on <c>c_os</c> is explicit for beta only (the pack that alpha cannot read is not a claim), so information; <c>b_os</c> is claimed by beta alone.
	/// </summary>
	[Fact]
	public void AnExplicitClaim_NeedsAPackThatTheEngineReads_AndAPlatformThatItLists()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		new TemplateEngineRegistration("alpha-format", ["a_os", "c_os"], OWNER, static _ => new NamedParser("alpha"))
			.AddTo(new TestTemplatesBuilder(services, null, "alpha-format"), [PackOf("alpha-pack", "alpha-format", "a_os", "b_os"), PackOf("foreign-pack", "gamma-format", "c_os")]);

		// Act
		new TemplateEngineRegistration("beta-format", ["a_os", "b_os", "c_os"], OWNER, static _ => new NamedParser("beta"))
			.AddTo(new TestTemplatesBuilder(services, null, "beta-format"), [PackOf("beta-pack", "beta-format", "a_os", "b_os", "c_os")]);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(
			[
				new FeatureFinding(SEAM, "a_os", null, FeatureSeverity.Problem, CLASH_TEXT, CORE_OWNER),
				new FeatureFinding(SEAM, "c_os", null, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER),
			],
			ClaimFindings(provider));
		Assert.Equal(["beta", "beta", "beta"], [AnswerOf(provider, "a_os"), AnswerOf(provider, "b_os"), AnswerOf(provider, "c_os")]);
	}

	/// <summary>
	/// Verifies that platforms are compared ignoring case for the claims too, and that the key of the finding is the spelling of the engine that was registered second.
	/// </summary>
	[Fact]
	public void TwoExplicitClaims_ComparePlatformsIgnoringCase()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		Register(services, null, "alpha", EXPLICIT, "Shared_OS");

		// Act
		Register(services, null, "beta", EXPLICIT, "SHARED_OS");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(new FeatureFinding(SEAM, "SHARED_OS", null, FeatureSeverity.Problem, CLASH_TEXT, CORE_OWNER), Assert.Single(ClaimFindings(provider)));
		Assert.Equal("beta", AnswerOf(provider, "shared_os"));
	}

	/// <summary>
	/// Verifies that an explicit claim answers before the claims of own content of every engine that registers after it, and that the information that results is written once and not once for each engine.
	/// </summary>
	[Fact]
	public void AnExplicitClaim_AnswersBeforeTheLaterClaimsOfOwnContent_AndTheInformationIsWrittenOnce()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();

		// Act
		Register(services, null, "alpha", EXPLICIT, SHARED);
		Register(services, null, "beta", OWN, SHARED);
		Register(services, null, "gamma", OWN, SHARED);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(new FeatureFinding(SEAM, SHARED, null, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER), Assert.Single(ClaimFindings(provider)));
		Assert.Equal("alpha", AnswerOf(provider, SHARED));
	}

	/// <summary>
	/// Verifies that the claims are compared inside one credential domain: an explicit claim of a keyed domain and an explicit claim of the default domain on one platform are no clash, each domain answers with its own engine, and two
	/// explicit claims of one keyed domain are a problem of that domain.
	/// </summary>
	[Fact]
	public void TheClaims_AreComparedInsideOneCredentialDomain()
	{
		// Arrange
		ServiceCollection apartServices = [];
		_ = apartServices.AddNetTiller();
		Register(apartServices, null, "alpha", EXPLICIT, SHARED);
		Register(apartServices, LAB, "beta", EXPLICIT, SHARED);
		ServiceCollection togetherServices = [];
		_ = togetherServices.AddNetTiller();
		Register(togetherServices, LAB, "beta", EXPLICIT, SHARED);

		// Act
		Register(togetherServices, LAB, "gamma", EXPLICIT, SHARED);
		using ServiceProvider apart = apartServices.BuildServiceProvider();
		using ServiceProvider together = togetherServices.BuildServiceProvider();

		// Assert
		Assert.Empty(ClaimFindings(apart));
		Assert.Equal("alpha", AnswerOf(apart, SHARED));
		Assert.Equal("beta", Assert.Single(apart.GetRequiredKeyedService<ICliOutputParser>(LAB).TryParse(SHARED, "show clock", "out", cancellationToken: TestContext.Current.CancellationToken).Records).Values["engine"]);
		Assert.Equal(new FeatureFinding(SEAM, SHARED, LAB, FeatureSeverity.Problem, CLASH_TEXT, CORE_OWNER), Assert.Single(ClaimFindings(together)));
		Assert.Equal("gamma", Assert.Single(together.GetRequiredKeyedService<ICliOutputParser>(LAB).TryParse(SHARED, "show clock", "out", cancellationToken: TestContext.Current.CancellationToken).Records).Values["engine"]);
	}

	/// <summary>
	/// Verifies that the router of a keyed credential domain settles the claims of its own engines by the same rule: an engine of the domain that holds a pack answers before an engine of the domain that only lists the platform, in either order of
	/// registration, and the overlap is information of that domain.
	/// </summary>
	/// <param name="explicitFirst">Whether the engine that holds the pack is registered first.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheKeyedRouter_AnswersAnExplicitClaimBeforeAClaimOfOwnContent_InEitherOrder(bool explicitFirst)
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();

		// Act
		Register(services, LAB, explicitFirst ? "alpha" : "beta", explicitFirst ? EXPLICIT : OWN, SHARED);
		Register(services, LAB, explicitFirst ? "beta" : "alpha", explicitFirst ? OWN : EXPLICIT, SHARED);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(new FeatureFinding(SEAM, SHARED, LAB, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER), Assert.Single(ClaimFindings(provider)));
		Assert.Equal("alpha", Assert.Single(provider.GetRequiredKeyedService<ICliOutputParser>(LAB).TryParse(SHARED, "show clock", "out", cancellationToken: TestContext.Current.CancellationToken).Records).Values["engine"]);
	}

	/// <summary>
	/// Verifies the claims of three engines on one platform, in the three orders that put the explicit claims at different places: a new explicit claim is a problem when ANY of the engines that list the platform holds a pack for it (not only the first, not
	/// only all of them), a new claim of own content is information, and the answer is the explicit claim that came last, or the explicit claim that came first when the last engine only lists the platform. The findings are in the order of the registrations.
	/// </summary>
	/// <param name="alphaKind">The kind of claim of the first engine.</param>
	/// <param name="betaKind">The kind of claim of the second engine.</param>
	/// <param name="gammaKind">The kind of claim of the third engine.</param>
	/// <param name="severities">The severities of the findings written, in order, comma separated.</param>
	/// <param name="answer">The engine that answers the platform.</param>
	[Theory]
	[InlineData("explicit", "own", "explicit", "Information,Problem", "gamma")]
	[InlineData("own", "explicit", "explicit", "Information,Problem", "gamma")]
	[InlineData("explicit", "explicit", "own", "Problem,Information", "beta")]
	public void ThreeEngines_ThatClaimOnePlatform_AreSettledAgainstEveryEngineThatListsIt(string alphaKind, string betaKind, string gammaKind, string severities, string answer)
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();

		// Act
		Register(services, null, "alpha", alphaKind, SHARED);
		Register(services, null, "beta", betaKind, SHARED);
		Register(services, null, "gamma", gammaKind, SHARED);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(severities, string.Join(',', ClaimFindings(provider).Select(static finding => finding.Severity.ToString())));
		Assert.All(ClaimFindings(provider), static finding => Assert.Equal(finding.Severity == FeatureSeverity.Problem ? CLASH_TEXT : INFORMATION_TEXT, finding.Text));
		Assert.Equal(answer, AnswerOf(provider, SHARED));
	}

	/// <summary>
	/// Pins a documented default: one engine that holds two readable packs for one platform is NOT a problem (the packs are served in the order they were added, the first one that has an entry decides), whereas two engines that do are. Nothing is written,
	/// the engine is registered once, and a real host starts.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task OneEngineWithTwoReadablePacksForOnePlatform_IsADocumentedDefault_NotAProblem()
	{
		// Arrange
		using IHost host = Host.CreateDefaultBuilder().ConfigureServices(static (context, services) =>
		{
			_ = services.AddNetTiller();
			new TemplateEngineRegistration("alpha-format", [SHARED], OWNER, static _ => new NamedParser("alpha"))
				.AddTo(new TestTemplatesBuilder(services, null, "alpha-format"), [PackOf("first-pack", "alpha-format", SHARED), PackOf("second-pack", "alpha-format", SHARED)]);
		}).Build();

		// Act
		await host.StartAsync(Ct);
		await host.StopAsync(Ct);

		// Assert
		Assert.Empty(host.Services.GetRequiredService<FeatureCatalog>().Findings);
		_ = Assert.Single(host.Services.GetServices<TemplateEngineRegistration>());
		Assert.Equal("alpha", Assert.Single(host.Services.GetRequiredService<ICliOutputParser>().TryParse(SHARED, "show clock", "out", cancellationToken: TestContext.Current.CancellationToken).Records).Values["engine"]);
	}
}
