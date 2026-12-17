// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.NetTiller.Core;

public sealed partial class TemplateEngineRegistrationTests
{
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
}
