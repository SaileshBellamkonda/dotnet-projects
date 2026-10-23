// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the rule that a pack which a group verb added to a templates scope is content of the engine's own and not an explicit claim: a host that applies the group verb to two engines, or to one engine while it asks the other engine for the
/// same pack by name, starts without a problem, the pack that was asked for answers before the pack of a group in either order, and two packs that were asked for by name on one platform are still a problem.
/// </summary>
/// <remarks>
/// <para>
/// Every engine of these tests holds a pack with the same id, as the engines of a host do that receive the pack of one vendor, and the group verb marks the pack on the scope of the engine it was applied to; a mark on one scope never reaches the scope of
/// another engine.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TemplatePackGroupTests
{
	private const string OWNER = "Contoso.Engine";

	private const string PACK_ID = "vendor-pack";

	private const string SHARED = "shared_os";

	private const string LAB = "lab";

	private const string SEAM = "template-engine";

	private const string CORE_OWNER = "GoldBull.NetTiller.Core";

	// The fixed texts of the two findings, written out here so that a change of the wording is a deliberate change of this test.
	private const string INFORMATION_TEXT = "Two registered template engines claim this platform. An engine that holds a template pack for it answers it before an engine that lists it as content of its own, and of two engines of the same kind the one that was registered later answers it.";

	private const string CLASH_TEXT = "Two registered template engines each hold a template pack for this platform, and only one of them can answer it. Remove the pack from one of the engines, or use one engine for the platform.";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static TemplatePack PackOf(string format, params IReadOnlyList<string> platforms) =>
		new(PACK_ID, platforms, [new TemplateVariant(format, 1, new TestTemplateSource("a.template"))]);

	// An engine called name, which reads the format name-format and lists the platforms; its scope holds the pack of the vendor, and the pack is marked as added by a group verb when group is set, the way the verb of an umbrella package marks it.
	private static TestTemplatesBuilder Register(IServiceCollection services, string? domain, string name, bool group, params IReadOnlyList<string> platforms)
	{
		string format = name + "-format";
		TestTemplatesBuilder scope = new(services, domain, format);
		_ = scope.AddPack(OWNER, PackOf(format, platforms));
		if (group)
		{
			_ = TemplatePackGroups.Mark(scope, PACK_ID);
		}

		new TemplateEngineRegistration(format, platforms, OWNER, _ => new NamedParser(name)).AddTo(scope, scope.Packs);
		return scope;
	}

	// An engine called name that lists the platforms and holds no pack: content of its own.
	private static void RegisterOwnContent(IServiceCollection services, string name, params IReadOnlyList<string> platforms)
	{
		string format = name + "-format";
		TestTemplatesBuilder scope = new(services, null, format);
		new TemplateEngineRegistration(format, platforms, OWNER, _ => new NamedParser(name)).AddTo(scope, scope.Packs);
	}

	private static string AnswerOf(ServiceProvider provider, string platform) =>
		Assert.Single(provider.GetRequiredService<ICliOutputParser>().TryParse(platform, "show clock", "out").Records).Values["engine"];

	private static FeatureFinding[] ClaimFindings(ServiceProvider provider) =>
		[.. provider.GetRequiredService<FeatureCatalog>().Findings.Where(static finding => finding.Seam == SEAM).OrderBy(static finding => finding.Key, StringComparer.Ordinal)];

	/// <summary>
	/// Verifies, for every pair of ways that two engines got the pack of one vendor and for both orders of registration, what is written for the platform they share and which engine answers it: a group verb on both engines is information and the
	/// engine that came later answers, a group verb on one engine and the verb of the vendor on the other is information and the engine that asked for the pack answers whichever came first, and the verb of the vendor on both is a problem.
	/// </summary>
	/// <param name="alphaGroup">Whether the pack of the engine alpha was added by a group verb.</param>
	/// <param name="betaGroup">Whether the pack of the engine beta was added by a group verb.</param>
	/// <param name="alphaFirst">Whether alpha is registered before beta.</param>
	/// <param name="severity">The severity of the one finding that is written for the platform.</param>
	/// <param name="answer">The engine that answers the platform.</param>
	[Theory]
	[InlineData(true, true, true, "Information", "beta")]
	[InlineData(true, true, false, "Information", "alpha")]
	[InlineData(true, false, true, "Information", "beta")]
	[InlineData(true, false, false, "Information", "beta")]
	[InlineData(false, true, true, "Information", "alpha")]
	[InlineData(false, true, false, "Information", "alpha")]
	[InlineData(false, false, true, "Problem", "beta")]
	[InlineData(false, false, false, "Problem", "alpha")]
	public void TwoEnginesThatHoldTheSamePack_AreSettledByWhoAskedForIt(bool alphaGroup, bool betaGroup, bool alphaFirst, string severity, string answer)
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		(string Name, bool Group)[] order = alphaFirst ? [("alpha", alphaGroup), ("beta", betaGroup)] : [("beta", betaGroup), ("alpha", alphaGroup)];

		// Act
		foreach ((string name, bool group) in order)
		{
			_ = Register(services, null, name, group, SHARED);
		}

		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureSeverity expected = severity == "Problem" ? FeatureSeverity.Problem : FeatureSeverity.Information;
		Assert.Equal(new FeatureFinding(SEAM, SHARED, null, expected, expected == FeatureSeverity.Problem ? CLASH_TEXT : INFORMATION_TEXT, CORE_OWNER), Assert.Single(ClaimFindings(provider)));
		Assert.Equal(answer, AnswerOf(provider, SHARED));
	}

	/// <summary>
	/// Verifies that the mark belongs to the scope it was made on: of three engines that hold the pack of one vendor, the first got it from a group verb and the other two asked for it by name, so the second engine is no clash with the first
	/// (information) and the third is a clash with the second (a problem), and the engine that came last answers.
	/// </summary>
	[Fact]
	public void AMarkOnOneScope_DoesNotMakeThePackOfAnotherScopeAGroupPack()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();

		// Act
		_ = Register(services, null, "alpha", group: true, SHARED);
		_ = Register(services, null, "beta", group: false, SHARED);
		_ = Register(services, null, "gamma", group: false, SHARED);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(
			[
				new FeatureFinding(SEAM, SHARED, null, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER),
				new FeatureFinding(SEAM, SHARED, null, FeatureSeverity.Problem, CLASH_TEXT, CORE_OWNER),
			],
			provider.GetRequiredService<FeatureCatalog>().Findings.Where(static finding => finding.Seam == SEAM));
		Assert.Equal("gamma", AnswerOf(provider, SHARED));
	}

	/// <summary>
	/// Verifies three engines on one platform, with the pack that was asked for by name at the first, the second and the last place: whichever place it has, no pair of group packs and no pair of a group pack and a pack that was asked for is
	/// a problem, one information is written (the same finding is not written twice), and the engine that asked for the pack answers.
	/// </summary>
	/// <param name="explicitAt">The place (0, 1 or 2) of the engine that asked for the pack by name; the other two got it from a group verb.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	public void ThreeEngines_OneThatAskedForThePackAndTwoThatGotItFromAGroup_AreInformationAndTheEngineThatAskedAnswers(int explicitAt)
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		string[] names = ["alpha", "beta", "gamma"];

		// Act
		for (int index = 0; index < names.Length; index++)
		{
			_ = Register(services, null, names[index], group: index != explicitAt, SHARED);
		}

		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(new FeatureFinding(SEAM, SHARED, null, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER), Assert.Single(ClaimFindings(provider)));
		Assert.Equal(names[explicitAt], AnswerOf(provider, SHARED));
	}

	/// <summary>
	/// Verifies the start of a host: a group verb applied to two engines, and a group verb applied to one engine beside the pack that the other engine asked for, start; two engines that both asked for the pack fail the start with the problem.
	/// </summary>
	/// <returns>A task that completes when the check is done.</returns>
	[Fact]
	public async Task TwoEngines_AGroupOnBothAndAGroupBesideAnExplicitPackStart_TwoExplicitPacksDoNot()
	{
		// Arrange
		using IHost bothGroup = Host.CreateDefaultBuilder().ConfigureServices(static (_, services) => Apply(services, alphaGroup: true, betaGroup: true)).Build();
		using IHost groupAndExplicit = Host.CreateDefaultBuilder().ConfigureServices(static (_, services) => Apply(services, alphaGroup: true, betaGroup: false)).Build();
		using IHost bothExplicit = Host.CreateDefaultBuilder().ConfigureServices(static (_, services) => Apply(services, alphaGroup: false, betaGroup: false)).Build();

		// Act
		await bothGroup.StartAsync(Ct);
		await bothGroup.StopAsync(Ct);
		await groupAndExplicit.StartAsync(Ct);
		await groupAndExplicit.StopAsync(Ct);
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(async () => await bothExplicit.StartAsync(Ct));

		// Assert
		Assert.Equal(INFORMATION_TEXT, Assert.Single(bothGroup.Services.GetRequiredService<FeatureCatalog>().Findings).Text);
		Assert.Equal(INFORMATION_TEXT, Assert.Single(groupAndExplicit.Services.GetRequiredService<FeatureCatalog>().Findings).Text);
		Assert.Equal(["NetTiller feature problem on the seam 'template-engine' (key 'shared_os'): " + CLASH_TEXT], failure.Failures);

		static void Apply(IServiceCollection services, bool alphaGroup, bool betaGroup)
		{
			_ = services.AddNetTiller();
			_ = Register(services, null, "alpha", alphaGroup, SHARED);
			_ = Register(services, null, "beta", betaGroup, SHARED);
		}
	}

	/// <summary>
	/// Verifies that the rule holds inside a keyed credential domain too: of two engines of the domain, the one that asked for the pack answers before the one that got it from a group verb, in either order, and the overlap is information of that domain.
	/// </summary>
	/// <param name="explicitFirst">Whether the engine that asked for the pack is registered first.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void TheKeyedDomain_AGroupPackAndAPackThatWasAskedFor_AreInformationAndTheEngineThatAskedAnswers(bool explicitFirst)
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();

		// Act
		_ = Register(services, LAB, explicitFirst ? "alpha" : "beta", group: !explicitFirst, SHARED);
		_ = Register(services, LAB, explicitFirst ? "beta" : "alpha", group: explicitFirst, SHARED);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(new FeatureFinding(SEAM, SHARED, LAB, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER), Assert.Single(ClaimFindings(provider)));
		Assert.Equal("alpha", Assert.Single(provider.GetRequiredKeyedService<ICliOutputParser>(LAB).TryParse(SHARED, "show clock", "out", cancellationToken: TestContext.Current.CancellationToken).Records).Values["engine"]);
	}

	/// <summary>
	/// Verifies that a pack of a group is still checked for being readable: a marked pack that the engine cannot read, on a platform the engine does not list, is the problem of an unreadable pack, with the key that names the pack, the engine and the platform.
	/// </summary>
	[Fact]
	public void AGroupPack_ThatTheEngineCannotRead_IsStillAnUnreadablePackProblem()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		TestTemplatesBuilder scope = new(services, null, "alpha-format");
		_ = scope.AddPack(OWNER, PackOf("beta-format", "beta_os"));
		_ = TemplatePackGroups.Mark(scope, PACK_ID);

		// Act
		new TemplateEngineRegistration("alpha-format", ["alpha_os"], OWNER, static _ => new NamedParser("alpha")).AddTo(scope, scope.Packs);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		FeatureFinding problem = Assert.Single(provider.GetRequiredService<FeatureCatalog>().Findings, static finding => finding.Seam == "template-pack");
		Assert.Equal("vendor-pack.alpha-format.beta_os", problem.Key);
		Assert.Equal(FeatureSeverity.Problem, problem.Severity);
	}

	/// <summary>
	/// Verifies that a mark counts only for the pack id it was made for: a mark for another id changes nothing, so two engines that each asked for the pack by name are still a problem.
	/// </summary>
	[Fact]
	public void AMark_ForAnotherPackId_LeavesTheClaimExplicit()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		TestTemplatesBuilder other = new(services, null, "alpha-format");
		_ = other.AddPack(OWNER, PackOf("alpha-format", SHARED));
		_ = TemplatePackGroups.Mark(other, "another-pack");
		new TemplateEngineRegistration("alpha-format", [SHARED], OWNER, static _ => new NamedParser("alpha")).AddTo(other, other.Packs);

		// Act
		_ = Register(services, null, "beta", group: false, SHARED);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(new FeatureFinding(SEAM, SHARED, null, FeatureSeverity.Problem, CLASH_TEXT, CORE_OWNER), Assert.Single(ClaimFindings(provider)));
		Assert.Equal("beta", AnswerOf(provider, SHARED));
	}

	/// <summary>
	/// Verifies that the marks are read once, when the engine registers: a mark made after the registration does not turn the claim that the registration recorded into a group claim. This row pins the design (the registration records its claims at
	/// the call), so it fails only if the claims are worked out again at a later time.
	/// </summary>
	[Fact]
	public void AMark_MadeAfterTheRegistration_DoesNotTurnTheRecordedClaimIntoAGroupClaim()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		_ = Register(services, null, "alpha", group: false, SHARED);
		TestTemplatesBuilder late = Register(services, null, "beta", group: false, SHARED);

		// Act
		_ = TemplatePackGroups.Mark(late, PACK_ID);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(new FeatureFinding(SEAM, SHARED, null, FeatureSeverity.Problem, CLASH_TEXT, CORE_OWNER), Assert.Single(ClaimFindings(provider)));
		Assert.Equal("beta", AnswerOf(provider, SHARED));
	}

	/// <summary>
	/// Verifies that pack ids are compared ordinally, as the pack ids of a templates scope are: a mark for an id that differs only in case does not mark the pack, so two engines that asked for the pack are still a problem, and two marks that differ only in
	/// case are two marks.
	/// </summary>
	[Fact]
	public void AMark_ThatDiffersFromThePackIdOnlyInCase_DoesNotMarkThePack()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		_ = Register(services, null, "alpha", group: false, SHARED);
		TestTemplatesBuilder beta = new(services, null, "beta-format");
		_ = beta.AddPack(OWNER, PackOf("beta-format", SHARED));
		_ = TemplatePackGroups.Mark(beta, PACK_ID.ToUpperInvariant());
		new TemplateEngineRegistration("beta-format", [SHARED], OWNER, static _ => new NamedParser("beta")).AddTo(beta, beta.Packs);
		TestTemplatesBuilder other = new(new ServiceCollection(), null, "gamma-format");

		// Act
		_ = TemplatePackGroups.Mark(TemplatePackGroups.Mark(other, "PACK"), "pack");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(new FeatureFinding(SEAM, SHARED, null, FeatureSeverity.Problem, CLASH_TEXT, CORE_OWNER), Assert.Single(ClaimFindings(provider)));
		Assert.Equal("beta", AnswerOf(provider, SHARED));
		Assert.Equal(["PACK", "pack"], TemplatePackGroups.MarkedOn(other).Order(StringComparer.Ordinal).ToArray());
	}

	/// <summary>
	/// Verifies that a pack of a group beside the own content of another engine (it lists the platform and holds no pack) is information, and that the engine that came later answers, in either order: a group pack is own content too, so the rule
	/// between two claims of the same kind applies.
	/// </summary>
	/// <param name="groupFirst">Whether the engine that holds the group pack is registered first.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void AGroupPackAndTheOwnContentOfAnotherEngine_AreInformationAndTheLaterEngineAnswers(bool groupFirst)
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();

		// Act
		if (groupFirst)
		{
			_ = Register(services, null, "alpha", group: true, SHARED);
			RegisterOwnContent(services, "beta", SHARED);
		}
		else
		{
			RegisterOwnContent(services, "beta", SHARED);
			_ = Register(services, null, "alpha", group: true, SHARED);
		}

		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(new FeatureFinding(SEAM, SHARED, null, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER), Assert.Single(ClaimFindings(provider)));
		Assert.Equal(groupFirst ? "beta" : "alpha", AnswerOf(provider, SHARED));
	}

	/// <summary>
	/// Names the first known limit so that a later ruling can flip it: a mark stays after the pack is removed from the scope, so a host that removes a group pack and then asks for the pack by name on the same scope has that pack counted with the
	/// group, and two engines that each hold the pack are information (the engine that asked for the pack in the other scope answers) and not a problem. The direction is the safe one: a start that should have failed is reported, never the reverse.
	/// </summary>
	[Fact]
	public void ARemovedGroupPackThatTheHostAddsAgainByName_IsStillCountedWithTheGroup_AKnownLimit()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		TestTemplatesBuilder alpha = new(services, null, "alpha-format");
		_ = alpha.AddPack(OWNER, PackOf("alpha-format", SHARED));
		_ = TemplatePackGroups.Mark(alpha, PACK_ID);
		_ = alpha.RemovePack(OWNER, PACK_ID);
		_ = alpha.AddPack(OWNER, PackOf("alpha-format", SHARED));

		// Act
		new TemplateEngineRegistration("alpha-format", [SHARED], OWNER, static _ => new NamedParser("alpha")).AddTo(alpha, alpha.Packs);
		_ = Register(services, null, "beta", group: false, SHARED);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(new FeatureFinding(SEAM, SHARED, null, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER), Assert.Single(ClaimFindings(provider)));
		Assert.Equal("beta", AnswerOf(provider, SHARED));
	}

	/// <summary>
	/// Names the second known limit so that a later ruling can flip it: the mark does not know which pack it was made for, so a different pack that is added under the id of a group pack (an engine that replaces a pack by its id) is counted with
	/// the group too, and two engines that each hold a pack of that id are information and not a problem. The direction is the safe one.
	/// </summary>
	[Fact]
	public void ADifferentPackUnderTheIdOfAGroupPack_IsCountedWithTheGroup_AKnownLimit()
	{
		// Arrange
		ServiceCollection services = [];
		_ = services.AddNetTiller();
		TestTemplatesBuilder alpha = new(services, null, "alpha-format");
		_ = alpha.AddPack(OWNER, PackOf("alpha-format", SHARED));
		_ = TemplatePackGroups.Mark(alpha, PACK_ID);
		_ = alpha.RemovePack(OWNER, PACK_ID);
		_ = alpha.AddPack(OWNER, new TemplatePack(PACK_ID, [SHARED], [new TemplateVariant("alpha-format", 1, new TestTemplateSource("another.template"))]));

		// Act
		new TemplateEngineRegistration("alpha-format", [SHARED], OWNER, static _ => new NamedParser("alpha")).AddTo(alpha, alpha.Packs);
		_ = Register(services, null, "beta", group: false, SHARED);
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(new FeatureFinding(SEAM, SHARED, null, FeatureSeverity.Information, INFORMATION_TEXT, CORE_OWNER), Assert.Single(ClaimFindings(provider)));
		Assert.Equal("beta", AnswerOf(provider, SHARED));
	}

	/// <summary>
	/// Verifies that marking returns the scope it was called on, that marking a pack twice is no error, and that the marks of a scope are a copy that a later mark does not change.
	/// </summary>
	[Fact]
	public void Mark_OnAScope_ReturnsTheScopeAndKeepsACopyOfTheMarks()
	{
		// Arrange
		TestTemplatesBuilder scope = new(new ServiceCollection(), null, "alpha-format");

		// Act
		ITemplatesBuilder returned = TemplatePackGroups.Mark(TemplatePackGroups.Mark(scope, "first-pack"), "first-pack");
		HashSet<string> before = TemplatePackGroups.MarkedOn(scope);
		_ = TemplatePackGroups.Mark(scope, "second-pack");

		// Assert
		Assert.Same(scope, returned);
		Assert.Equal(["first-pack"], before.ToArray());
		Assert.Equal(["first-pack", "second-pack"], TemplatePackGroups.MarkedOn(scope).Order(StringComparer.Ordinal).ToArray());
		Assert.Empty(TemplatePackGroups.MarkedOn(new TestTemplatesBuilder(new ServiceCollection(), null, "alpha-format")));
	}

	/// <summary>
	/// Verifies that marking checks its arguments first and names them.
	/// </summary>
	[Fact]
	public void Mark_WithoutAScopeOrAPackId_ThrowsAndNamesTheArgument()
	{
		// Arrange
		TestTemplatesBuilder scope = new(new ServiceCollection(), null, "alpha-format");

		// Act
		ArgumentNullException noScope = Assert.Throws<ArgumentNullException>(static () => TemplatePackGroups.Mark(null!, "pack"));
		ArgumentNullException noId = Assert.Throws<ArgumentNullException>(() => TemplatePackGroups.Mark(scope, null!));
		ArgumentException blankId = Assert.Throws<ArgumentException>(() => TemplatePackGroups.Mark(scope, "  "));

		// Assert
		Assert.Equal("templates", noScope.ParamName);
		Assert.Equal("packId", noId.ParamName);
		Assert.Equal("packId", blankId.ParamName);
		Assert.Empty(TemplatePackGroups.MarkedOn(scope));
	}
}
